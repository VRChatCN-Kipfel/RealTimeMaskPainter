// ============================================================================
// RealTimeMaskPainter v0.12.0 — HUD 硬件状态采样器（Windows / 纯 C# / 零第三方依赖）
// ============================================================================
// 目标：Unity 2022.3 Editor（.NET Standard 2.1 / C# 9 / Windows x64），也可在普通
//       .NET Framework 4.8 / .NET 6+ 控制台程序中独立运行。
//
// 功能：
//   - 进程 CPU%：Process.TotalProcessorTime 差分 / 墙钟 / 逻辑核心数（0..100，占整机比例）
//   - 系统 CPU%：kernel32!GetSystemTimes 差分（0..100；拿不到为 NaN）
//   - 内存：Process.WorkingSet64 / PrivateMemorySize64（失败时回退 K32GetProcessMemoryInfo）
//   - 托管内存：GC.GetTotalMemory(false) + 可选外部钩子（如 Unity Profiler.GetTotalAllocatedMemoryLong）
//   - GPU：Windows PDH
//       \GPU Engine(*)\Utilization Percentage        （所有 3D + High Priority 3D 实例求和，0..100）
//       \GPU Adapter Memory(*)\Dedicated Usage       （按 adapter 实例去重后求和，字节）
//     详情见 GpuDetail（数据源、引擎名/最忙引擎、适配器/显存、实例数、耗时、错误码）。
//     任何失败（非 Windows / PDH 不可用 / 无计数器 / 超时 / 无数据）都安全降级为 NaN / 0 / N/A，
//     不抛异常、不伪造数值。
//
// 设计要点：
//   - GPU PDH 查询在独立后台线程执行；Sample() 只等待最多 GpuTimeoutMs（默认 25 ms），
//     超时立即返回缓存（若仍新鲜）或 N/A。因此主线程单次 Sample() 有界（正常 ~0.1-6 ms，
//     最坏约 timeout + 少量开销），不会因 perf counter provider 卡顿拖住 Unity 主线程。
//   - 第一次 Sample() 建立所有基线：ProcessCpuPercent=0、SystemCpuPercent=NaN、
//     GPU=N/A（GpuDetail 说明 baseline）；之后（约 1 秒后）返回真实值。
//   - PDH 使用英文计数器（PdhAddEnglishCounterW，中文/其他语言 Windows 自动映射），
//     失败时回退 PdhAddCounterW（可传本地化路径）；通配符计数器 + PdhGetFormattedCounterArrayW
//     动态枚举实例（进程/引擎实例会随进程启停变化，PdhExpandWildCardPath 快照会过期）。
//   - PdhExpandWildCardPathW 仍用于初始化探测/诊断（实例数量、错误信息）。
//   - DXGI 仅用于把 PDH 实例中的 LUID 映射成显卡名（如 "AMD Radeon RX 6900 XT"），
//     失败时回退显示 LUID；不参与数值计算。
//   - 复用 PDH 缓冲区与类型聚合字典；正常路径每次 Sample() 仅 ~0-2 KB 分配（详情字符串缓存）。
//
// 用法（Unity Editor 主程序）：
//   using RealTimeMaskPainter.Hardware;
//   var hw = new HardwareSampler();
//   // 可选：hw.AdditionalManagedBytesProvider = () => UnityEngine.Profiling.Profiler.GetTotalAllocatedMemoryLong();
//   // 每 1 秒（EditorApplication.update / EditorWindow.OnGUI 计时）：
//   HardwareReading r = hw.Sample();
//   string line = HardwareHudFormatter.Format(r);
//   // => "CPU 12% · 内存 1.3 GB · GPU 8% / 显存 1.2 GB"
//   // GPU 不可用 => "CPU 12% · 内存 1.3 GB · GPU — / 显存 —"
//   // 窗口关闭/禁用时：hw.Dispose();
//
// 注意：Editor-only；不要放进 Player/IL2CPP 构建（P/Invoke 仅 Windows 桌面；非 Windows 自动降级）。
// ============================================================================

using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Globalization;
using System.Runtime.InteropServices;
using System.Text;
using System.Threading;

namespace RealTimeMaskPainter.Hardware
{
    /// <summary>
    /// 一次硬件采样的快照。值类型；Sample() 返回按值拷贝，调用方无需释放。
    /// 约定：NaN 表示不可用；GpuDedicatedMemoryBytes 用 0 表示不可用（配合 GpuMemoryAvailable 判断）。
    /// </summary>
    public struct HardwareReading
    {
        /// <summary>进程 CPU 占用（占整机逻辑核心的百分比，0..100；与任务管理器进程 CPU% 同口径）。首位采样为 0。</summary>
        public float ProcessCpuPercent { get; set; }

        /// <summary>系统 CPU 占用（0..100）。首次采样 / 非 Windows / 失败时为 NaN。</summary>
        public float SystemCpuPercent { get; set; }

        /// <summary>进程工作集（Working Set，字节）。失败为 0。</summary>
        public long ProcessWorkingSetBytes { get; set; }

        /// <summary>进程私有字节（Private Bytes，字节）。失败为 0。</summary>
        public long ProcessPrivateBytes { get; set; }

        /// <summary>GC.GetTotalMemory(false)（字节）。</summary>
        public long ManagedBytes { get; set; }

        /// <summary>
        /// 可选外部回调补充的托管/引擎内存（字节），例如 Unity 的 Profiler.GetTotalAllocatedMemoryLong()。
        /// 未设置回调或回调抛异常时为 0。
        /// </summary>
        public long AdditionalManagedBytes { get; set; }

        /// <summary>ManagedBytes + AdditionalManagedBytes（便于 HUD 详情/日志显示）。</summary>
        public long TotalManagedBytes
        {
            get { return ManagedBytes + AdditionalManagedBytes; }
        }

        /// <summary>
        /// GPU 使用率（0..100）：所有适配器上 3D 与 High Priority 3D 引擎实例之和（超 100 截断）。
        /// NaN 表示 N/A。若想看 Task Manager 式“最忙引擎”口径，见 GpuBusiestEnginePercent。
        /// </summary>
        public float GpuUtilizationPercent { get; set; }

        /// <summary>专用显存使用量（所有 adapter 实例求和，字节）；0 表示 N/A（配合 GpuMemoryAvailable）。</summary>
        public long GpuDedicatedMemoryBytes { get; set; }

        /// <summary>GPU 使用率是否可用（GpuUtilizationPercent 是否有效）。</summary>
        public bool GpuAvailable { get; set; }

        /// <summary>显存数据是否可用（GpuDedicatedMemoryBytes 是否有效）。</summary>
        public bool GpuMemoryAvailable { get; set; }

        /// <summary>所有引擎类型中“最忙引擎”的利用率合计（0..100），近似任务管理器总 GPU 口径；不可用为 NaN。</summary>
        public float GpuBusiestEnginePercent { get; set; }

        /// <summary>最忙引擎类型名（如 "3D"、"Video Codec 0"）；不可用为空字符串。</summary>
        public string GpuBusiestEngineName { get; set; }

        /// <summary>GPU 数据在采样时刻的年龄（毫秒）。正常刷新为 0-几十 ms；超时回退缓存时可见其大小；N/A 为 NaN。</summary>
        public double GpuAgeMs { get; set; }

        /// <summary>GPU 采样诊断信息（数据源 / 引擎名 / 适配器 / 错误原因）；永不为 null。</summary>
        public string GpuDetail { get; set; }

        /// <summary>采样时间（UTC）。</summary>
        public DateTime TimestampUtc { get; set; }

        /// <summary>采样时间（本地时间）。</summary>
        public DateTime TimestampLocal
        {
            get { return TimestampUtc.ToLocalTime(); }
        }

        /// <summary>距上一次 Sample() 的实际墙钟间隔（毫秒）；首次采样为 0。</summary>
        public double SampleIntervalMs { get; set; }

        /// <summary>采样时 Environment.ProcessorCount（CPU 百分比归一化分母）。</summary>
        public int LogicalProcessorCount { get; set; }

        public override string ToString()
        {
            return string.Format(
                CultureInfo.InvariantCulture,
                "CPU={0:0.0}% SYS={1:0.0}% WS={2:F1}MB Priv={3:F1}MB Managed={4:F1}MB GPU={5:0.0}% VRAM={6:F2}GiB | {7}",
                ProcessCpuPercent,
                SystemCpuPercent,
                ProcessWorkingSetBytes / 1048576.0,
                ProcessPrivateBytes / 1048576.0,
                ManagedBytes / 1048576.0,
                GpuUtilizationPercent,
                GpuDedicatedMemoryBytes / 1073741824.0,
                GpuDetail ?? "");
        }
    }

    /// <summary>HardwareSampler 选项。默认值适用于绝大多数机器；一般无需修改。</summary>
    public sealed class HardwareSamplerOptions
    {
        /// <summary>默认 GPU 引擎计数器路径（英文 PDH 名，Vista+ / Windows 10+）。</summary>
        public const string DefaultGpuEngineCounterPath = @"\GPU Engine(*)\Utilization Percentage";

        /// <summary>默认 GPU 专用显存计数器路径。</summary>
        public const string DefaultGpuMemoryCounterPath = @"\GPU Adapter Memory(*)\Dedicated Usage";

        /// <summary>是否启用 GPU PDH 采样（默认 true）。关闭后完全不加载 PDH/不建线程，GPU 字段为 N/A。</summary>
        public bool EnableGpu { get; set; } = true;

        /// <summary>GPU 引擎计数器路径；设为空字符串可只采显存。默认 <see cref="DefaultGpuEngineCounterPath"/>。</summary>
        public string GpuEngineCounterPath { get; set; } = DefaultGpuEngineCounterPath;

        /// <summary>GPU 显存计数器路径；设为空字符串可只采利用率。默认 <see cref="DefaultGpuMemoryCounterPath"/>。</summary>
        public string GpuMemoryCounterPath { get; set; } = DefaultGpuMemoryCounterPath;

        /// <summary>
        /// true（默认）：优先用 PdhAddEnglishCounterW（英文计数器名在本地化 Windows 上自动映射）；
        /// false：只用 PdhAddCounterW（此时路径必须为系统本地化名称）。
        /// 无论 true/false，英文方式失败时都会再尝试一次 PdhAddCounterW。
        /// </summary>
        public bool GpuUseEnglishCounters { get; set; } = true;

        /// <summary>GPU 刷新等待预算（毫秒，0..1000，默认 25）。Sample() 主线程最多等待这么久；超时用缓存或 N/A。</summary>
        public int GpuTimeoutMs { get; set; } = 25;

        /// <summary>GPU 最小刷新间隔（毫秒，0..60000，默认 250）。高频调用 Sample() 时复用缓存，避免重复 PDH 查询。</summary>
        public int GpuMinRefreshIntervalMs { get; set; } = 250;

        /// <summary>GPU 缓存最大可用年龄（毫秒，0..600000，默认 3000）。超时/陈旧超过该值即降级 N/A。</summary>
        public int GpuMaxCacheAgeMs { get; set; } = 3000;

        // ---- 以下为测试/诊断钩子（internal，仅同程序集测试用；不影响公开 API） ----
        internal int GpuTestDelayMs { get; set; }
        internal bool ForceUnsupportedPlatform { get; set; }
        internal bool SkipDxgiAdapterNames { get; set; }

        internal HardwareSamplerOptions Clone()
        {
            var o = new HardwareSamplerOptions();
            o.EnableGpu = EnableGpu;
            o.GpuEngineCounterPath = (GpuEngineCounterPath ?? "").Trim();
            o.GpuMemoryCounterPath = (GpuMemoryCounterPath ?? "").Trim();
            o.GpuUseEnglishCounters = GpuUseEnglishCounters;
            o.GpuTimeoutMs = ClampInt(GpuTimeoutMs, 0, 1000);
            o.GpuMinRefreshIntervalMs = ClampInt(GpuMinRefreshIntervalMs, 0, 60000);
            o.GpuMaxCacheAgeMs = ClampInt(GpuMaxCacheAgeMs, 0, 600000);
            o.GpuTestDelayMs = ClampInt(GpuTestDelayMs, 0, 5000);
            o.ForceUnsupportedPlatform = ForceUnsupportedPlatform;
            o.SkipDxgiAdapterNames = SkipDxgiAdapterNames;
            return o;
        }

        private static int ClampInt(int v, int min, int max)
        {
            return v < min ? min : (v > max ? max : v);
        }
    }

    /// <summary>
    /// HUD 文本格式化：
    ///   <c>CPU 12% · 内存 1.3 GB · GPU 8% / 显存 1.2 GB</c>
    /// GPU 不可用：<c>CPU 12% · 内存 1.3 GB · GPU — / 显存 —</c>
    /// 显存单独可用：<c>... · GPU — / 显存 5.0 GB</c>；CPU 不可用：<c>CPU — · ...</c>
    /// 字节按 1024 进制换算（GB = 1024^3），数值用 InvariantCulture，避免本地化小数点差异。
    /// </summary>
    public static class HardwareHudFormatter
    {
        /// <summary>不可用占位符（em dash，U+2014）。</summary>
        public const string NotAvailable = "\u2014";

        /// <summary>格式化完整 HUD 行（规范格式：CPU · 内存 · GPU / 显存）。</summary>
        public static string Format(HardwareReading reading)
        {
            return Format(reading, false);
        }

        /// <summary>格式化 HUD 行；includeSystemCpu=true 时在 CPU 后附加系统 CPU（诊断/调试用）。</summary>
        public static string Format(HardwareReading reading, bool includeSystemCpu)
        {
            var sb = new StringBuilder(96);
            sb.Append("CPU ").Append(FormatPercent(reading.ProcessCpuPercent));
            if (includeSystemCpu)
            {
                sb.Append(" (\u7cfb\u7edf ").Append(FormatPercent(reading.SystemCpuPercent)).Append(')');
            }
            sb.Append(" \u00b7 \u5185\u5b58 ").Append(FormatBytes(reading.ProcessWorkingSetBytes));
            sb.Append(" \u00b7 GPU ");
            if (!reading.GpuAvailable || float.IsNaN(reading.GpuUtilizationPercent) || float.IsInfinity(reading.GpuUtilizationPercent))
            {
                sb.Append(NotAvailable);
            }
            else
            {
                sb.Append(FormatPercent(reading.GpuUtilizationPercent));
            }
            sb.Append(" / \u663e\u5b58 ");
            if (!reading.GpuMemoryAvailable || reading.GpuDedicatedMemoryBytes <= 0)
            {
                sb.Append(NotAvailable);
            }
            else
            {
                sb.Append(FormatBytes(reading.GpuDedicatedMemoryBytes));
            }
            return sb.ToString();
        }

        /// <summary>百分比：NaN/Infinity -> "—"；截断到 0..100 后四舍五入为整数 + "%"。</summary>
        public static string FormatPercent(float percent)
        {
            if (float.IsNaN(percent) || float.IsInfinity(percent)) return NotAvailable;
            double v = percent;
            if (v < 0) v = 0;
            if (v > 100) v = 100;
            return ((int)Math.Round(v, MidpointRounding.AwayFromZero)).ToString(CultureInfo.InvariantCulture) + "%";
        }

        /// <summary>
        /// 字节 -> 紧凑文本：>=1 GiB 用 "x.x GB"（1024 进制，如 1.3 GB）；100 MiB 以上用整数 MB；
        /// 1 MiB 以上用 "x.x MB"；其余 KB/B。bytes &lt;= 0 返回 "—"。
        /// </summary>
        public static string FormatBytes(long bytes)
        {
            if (bytes <= 0) return NotAvailable;
            const double GiB = 1073741824.0;
            const double MiB = 1048576.0;
            const double KiB = 1024.0;
            if (bytes >= GiB) return (bytes / GiB).ToString("0.0", CultureInfo.InvariantCulture) + " GB";
            if (bytes >= 100.0 * MiB) return (bytes / MiB).ToString("0", CultureInfo.InvariantCulture) + " MB";
            if (bytes >= MiB) return (bytes / MiB).ToString("0.0", CultureInfo.InvariantCulture) + " MB";
            if (bytes >= KiB) return (bytes / KiB).ToString("0", CultureInfo.InvariantCulture) + " KB";
            return bytes.ToString(CultureInfo.InvariantCulture) + " B";
        }
    }

    /// <summary>
    /// Windows 硬件状态采样器。线程安全（Sample 串行化）；可重复采样；Dispose 关闭 PDH 查询与后台线程。
    /// 首次 Sample() 只建立基线（进程 CPU=0、系统 CPU=NaN、GPU=N/A）；约 1 秒后的后续采样返回真实值。
    /// </summary>
    public sealed class HardwareSampler : IDisposable
    {
        // 采样间隔小于该值时 CPU 差分不可靠（Windows 进程时间粒度约 15.6 ms），返回 0/NaN。
        private const double MinCpuSampleSeconds = 0.002;

        private readonly object _sampleLock = new object();
        private readonly HardwareSamplerOptions _options;
        private readonly int _logicalCores;
        private readonly bool _windowsApis;
        private readonly GpuPdhWorker _gpu;
        private readonly string _gpuUnavailableDetail;

        private Process _process;
        private bool _hasBaseline;
        private long _lastSampleTicks;
        private bool _hasProcBaseline;
        private TimeSpan _lastProcCpu;
        private bool _hasSysBaseline;
        private ulong _lastSysIdle;
        private ulong _lastSysKernel;
        private ulong _lastSysUser;
        private Func<long> _additionalManagedBytesProvider;
        private volatile bool _disposed;

        /// <summary>创建默认配置的采样器（GPU 启用，超时 25 ms，缓存 3 s）。</summary>
        public HardwareSampler() : this(null)
        {
        }

        /// <summary>创建指定配置的采样器；options 会被复制，之后修改不影响采样器。</summary>
        public HardwareSampler(HardwareSamplerOptions options)
        {
            _options = (options ?? new HardwareSamplerOptions()).Clone();
            _logicalCores = Math.Max(1, Environment.ProcessorCount);
            _windowsApis = !_options.ForceUnsupportedPlatform && Environment.OSVersion.Platform == PlatformID.Win32NT;

            try
            {
                _process = Process.GetCurrentProcess();
            }
            catch
            {
                _process = null;
            }

            if (!_options.EnableGpu)
            {
                _gpuUnavailableDetail = "GPU disabled (EnableGpu=false)";
                _gpu = null;
            }
            else if (!_windowsApis)
            {
                _gpuUnavailableDetail = "GPU unavailable: non-Windows platform (PDH requires Windows)";
                _gpu = null;
            }
            else if (_options.GpuEngineCounterPath.Length == 0 && _options.GpuMemoryCounterPath.Length == 0)
            {
                _gpuUnavailableDetail = "GPU disabled: both PDH counter paths are empty";
                _gpu = null;
            }
            else
            {
                _gpu = new GpuPdhWorker(_options);
                _gpuUnavailableDetail = null;
            }
        }

        /// <summary>
        /// 可选：每 1 秒采样的额外托管/引擎内存（字节）。典型用法：
        /// <c>hw.AdditionalManagedBytesProvider = () =&gt; UnityEngine.Profiling.Profiler.GetTotalAllocatedMemoryLong();</c>
        /// 回调抛异常时安全忽略（记为 0），不影响 Sample()。读取结果在 HardwareReading.AdditionalManagedBytes / TotalManagedBytes。
        /// </summary>
        public Func<long> AdditionalManagedBytesProvider
        {
            get { return _additionalManagedBytesProvider; }
            set { _additionalManagedBytesProvider = value; }
        }

        /// <summary>是否已 Dispose。</summary>
        public bool IsDisposed
        {
            get { return _disposed; }
        }

        /// <summary>
        /// 采样一次。可每 1 秒在 Unity 主线程调用；通常耗时 &lt; 6 ms（PDH 后台线程），最坏约 GpuTimeoutMs + 少量开销。
        /// 不抛异常：任何子系统失败都安全降级（NaN / 0 / N/A），原因写入 GpuDetail。Dispose 后调用返回全 N/A 的读数。
        /// </summary>
        public HardwareReading Sample()
        {
            lock (_sampleLock)
            {
                DateTime utcNow = DateTime.UtcNow;
                if (_disposed)
                {
                    return CreateUnavailableReading(utcNow, "disposed");
                }

                try
                {
                    return SampleCore(utcNow);
                }
                catch (Exception ex)
                {
                    // 兜底：任何未预料的异常都不能击穿 HUD/Editor 主循环。
                    return CreateUnavailableReading(utcNow, "sample exception: " + ex.GetType().Name + ": " + ex.Message);
                }
            }
        }

        /// <summary>释放进程句柄并停止/回收 GPU PDH 后台线程（等待最多约 500 ms）。可重复调用。</summary>
        public void Dispose()
        {
            lock (_sampleLock)
            {
                if (_disposed) return;
                _disposed = true;
                try
                {
                    if (_gpu != null) _gpu.Dispose();
                }
                catch
                {
                    // Dispose 不抛异常
                }
                try
                {
                    if (_process != null) _process.Dispose();
                }
                catch
                {
                }
                _process = null;
            }
        }

        private HardwareReading SampleCore(DateTime utcNow)
        {
            long nowTicks = Stopwatch.GetTimestamp();
            bool first = !_hasBaseline;
            double dtSec = first ? 0.0 : (nowTicks - _lastSampleTicks) / (double)Stopwatch.Frequency;

            var r = new HardwareReading();
            r.TimestampUtc = utcNow;
            r.LogicalProcessorCount = _logicalCores;
            r.SampleIntervalMs = first ? 0.0 : Math.Max(0.0, dtSec * 1000.0);
            r.GpuUtilizationPercent = float.NaN;
            r.GpuDedicatedMemoryBytes = 0L;
            r.GpuAvailable = false;
            r.GpuMemoryAvailable = false;
            r.GpuBusiestEnginePercent = float.NaN;
            r.GpuBusiestEngineName = "";
            r.GpuAgeMs = double.NaN;
            r.GpuDetail = "";
            r.ProcessCpuPercent = first ? 0f : float.NaN;
            r.SystemCpuPercent = float.NaN;

            // ---- 托管内存 + 可选外部钩子 ----
            try
            {
                r.ManagedBytes = GC.GetTotalMemory(false);
            }
            catch
            {
                r.ManagedBytes = 0;
            }
            Func<long> extraHook = _additionalManagedBytesProvider;
            if (extraHook != null)
            {
                try
                {
                    long v = extraHook();
                    r.AdditionalManagedBytes = v > 0 ? v : 0;
                }
                catch
                {
                    r.AdditionalManagedBytes = 0;
                }
            }

            // ---- 进程内存 ----
            long ws, priv;
            if (TryGetProcessMemory(out ws, out priv))
            {
                r.ProcessWorkingSetBytes = ws;
                r.ProcessPrivateBytes = priv;
            }
            else
            {
                r.ProcessWorkingSetBytes = 0;
                r.ProcessPrivateBytes = 0;
            }

            // ---- CPU ----
            ComputeCpu(first, dtSec, ref r);

            // ---- GPU ----
            GpuReadResult gpu;
            if (_gpu == null)
            {
                gpu = GpuReadResult.Unavailable(_gpuUnavailableDetail ?? "GPU unavailable");
            }
            else
            {
                try
                {
                    _gpu.Start();
                    gpu = _gpu.Read(_options.GpuTimeoutMs, _options.GpuMinRefreshIntervalMs, _options.GpuMaxCacheAgeMs, first);
                }
                catch (Exception ex)
                {
                    gpu = GpuReadResult.Unavailable("GPU sampler exception: " + ex.GetType().Name + ": " + ex.Message);
                }
            }

            r.GpuAvailable = gpu.UtilAvailable;
            r.GpuMemoryAvailable = gpu.MemoryAvailable;
            r.GpuUtilizationPercent = gpu.UtilAvailable ? gpu.UtilPercent : float.NaN;
            r.GpuDedicatedMemoryBytes = gpu.MemoryAvailable ? gpu.DedicatedBytes : 0L;
            r.GpuBusiestEnginePercent = gpu.BusiestAvailable ? gpu.BusiestPercent : float.NaN;
            r.GpuBusiestEngineName = gpu.BusiestName ?? "";
            r.GpuAgeMs = gpu.AgeMs;
            r.GpuDetail = gpu.Detail ?? "";

            _hasBaseline = true;
            _lastSampleTicks = nowTicks;
            return r;
        }

        private void ComputeCpu(bool first, double dtSec, ref HardwareReading r)
        {
            bool measure = !first && dtSec >= MinCpuSampleSeconds;
            if (first || !measure)
            {
                // 建立/刷新基线；窗口太短时不计算（避免 15.6 ms 粒度导致的假尖峰）。
                TimeSpan procNow;
                bool procOk = TryGetProcessCpuTime(out procNow);
                _hasProcBaseline = procOk;
                _lastProcCpu = procOk ? procNow : TimeSpan.Zero;
                CaptureSystemCpuBaseline();
                r.ProcessCpuPercent = first ? 0f : 0f;
                r.SystemCpuPercent = float.NaN;
                return;
            }

            // 进程 CPU：TotalProcessorTime 差分 / 墙钟 / 逻辑核心数
            TimeSpan procCur;
            bool procCurOk = TryGetProcessCpuTime(out procCur);
            if (procCurOk && _hasProcBaseline)
            {
                double deltaSec = (procCur - _lastProcCpu).TotalSeconds;
                if (deltaSec < 0) deltaSec = 0;
                double pct = deltaSec / dtSec / _logicalCores * 100.0;
                r.ProcessCpuPercent = (float)Clamp(pct, 0.0, 100.0);
            }
            else
            {
                r.ProcessCpuPercent = float.NaN;
            }
            _hasProcBaseline = procCurOk;
            _lastProcCpu = procCurOk ? procCur : TimeSpan.Zero;

            // 系统 CPU：GetSystemTimes 差分（kernel 含 idle；busy = kernel + user - idle）
            ulong idle, kernel, user;
            if (TryGetSystemCpuTimes(out idle, out kernel, out user))
            {
                if (_hasSysBaseline)
                {
                    ulong dIdle = Delta(idle, _lastSysIdle);
                    ulong dKernel = Delta(kernel, _lastSysKernel);
                    ulong dUser = Delta(user, _lastSysUser);
                    ulong total = dKernel + dUser;
                    if (total > 0)
                    {
                        ulong busy = total > dIdle ? total - dIdle : 0;
                        r.SystemCpuPercent = (float)Clamp(busy * 100.0 / total, 0.0, 100.0);
                    }
                    else
                    {
                        r.SystemCpuPercent = float.NaN;
                    }
                }
                else
                {
                    r.SystemCpuPercent = float.NaN;
                }
                _lastSysIdle = idle;
                _lastSysKernel = kernel;
                _lastSysUser = user;
                _hasSysBaseline = true;
            }
            else
            {
                r.SystemCpuPercent = float.NaN;
                _hasSysBaseline = false;
            }
        }

        private void CaptureSystemCpuBaseline()
        {
            ulong idle, kernel, user;
            if (TryGetSystemCpuTimes(out idle, out kernel, out user))
            {
                _lastSysIdle = idle;
                _lastSysKernel = kernel;
                _lastSysUser = user;
                _hasSysBaseline = true;
            }
            else
            {
                _hasSysBaseline = false;
            }
        }

        private bool TryGetProcessCpuTime(out TimeSpan total)
        {
            total = TimeSpan.Zero;
            Process p = _process;
            if (p != null)
            {
                try
                {
                    total = p.TotalProcessorTime;
                    return true;
                }
                catch
                {
                    // 落到 Win32 回退
                }
            }
            if (_windowsApis)
            {
                return TryGetProcessCpuTimeWin32(out total);
            }
            return false;
        }

        private bool TryGetProcessMemory(out long workingSet, out long privateBytes)
        {
            workingSet = 0;
            privateBytes = 0;
            // 注意：.NET Framework 的 Process.WorkingSet64 / PrivateMemorySize64 会缓存进程信息，
            // 直到调用 Process.Refresh() 才更新；而 Refresh() 实测约 1-3.5 ms/次且会产生分配，
            // 不适合 1 Hz 采样。Windows 上直接调用 K32GetProcessMemoryInfo（与 Process 内部同一数据源：
            // WorkingSetSize / PagefileUsage，即 WorkingSet64 / PrivateMemorySize64），实时且零分配；
            // 非 Windows 或 Win32 失败时再回退到 Process.Refresh() + 属性。
            if (_windowsApis)
            {
                if (TryGetProcessMemoryWin32(out workingSet, out privateBytes)) return true;
            }
            Process p = _process;
            if (p != null)
            {
                try
                {
                    p.Refresh();
                    long ws = p.WorkingSet64;
                    long priv = p.PrivateMemorySize64;
                    workingSet = ws > 0 ? ws : 0;
                    privateBytes = priv > 0 ? priv : 0;
                    return workingSet > 0 || privateBytes > 0;
                }
                catch
                {
                    // 返回 false，由调用方置 0
                }
            }
            return false;
        }

        private bool TryGetSystemCpuTimes(out ulong idle, out ulong kernel, out ulong user)
        {
            idle = 0;
            kernel = 0;
            user = 0;
            if (!_windowsApis) return false;
            try
            {
                NativeMethods.FILETIME i, k, u;
                if (!NativeMethods.GetSystemTimes(out i, out k, out u)) return false;
                idle = NativeMethods.ToUInt64(i);
                kernel = NativeMethods.ToUInt64(k);
                user = NativeMethods.ToUInt64(u);
                return true;
            }
            catch
            {
                return false;
            }
        }

        private HardwareReading CreateUnavailableReading(DateTime utcNow, string detail)
        {
            var r = new HardwareReading();
            r.TimestampUtc = utcNow;
            r.LogicalProcessorCount = _logicalCores;
            r.SampleIntervalMs = 0.0;
            r.ProcessCpuPercent = float.NaN;
            r.SystemCpuPercent = float.NaN;
            r.ProcessWorkingSetBytes = 0;
            r.ProcessPrivateBytes = 0;
            r.ManagedBytes = 0;
            r.AdditionalManagedBytes = 0;
            r.GpuUtilizationPercent = float.NaN;
            r.GpuDedicatedMemoryBytes = 0;
            r.GpuAvailable = false;
            r.GpuMemoryAvailable = false;
            r.GpuBusiestEnginePercent = float.NaN;
            r.GpuBusiestEngineName = "";
            r.GpuAgeMs = double.NaN;
            r.GpuDetail = detail ?? "";
            return r;
        }

        // ---- 供测试/诊断直接验证 Win32 回退路径（正常路径优先用 Process 属性） ----

        internal static bool TryGetProcessMemoryWin32(out long workingSet, out long privateBytes)
        {
            workingSet = 0;
            privateBytes = 0;
            if (Environment.OSVersion.Platform != PlatformID.Win32NT) return false;
            try
            {
                NativeMethods.PROCESS_MEMORY_COUNTERS pmc;
                uint size = (uint)Marshal.SizeOf(typeof(NativeMethods.PROCESS_MEMORY_COUNTERS));
                if (!NativeMethods.K32GetProcessMemoryInfo(NativeMethods.GetCurrentProcess(), out pmc, size)) return false;
                workingSet = (long)pmc.WorkingSetSize.ToUInt64();
                privateBytes = (long)pmc.PagefileUsage.ToUInt64();
                return true;
            }
            catch
            {
                return false;
            }
        }

        internal static bool TryGetProcessCpuTimeWin32(out TimeSpan total)
        {
            total = TimeSpan.Zero;
            if (Environment.OSVersion.Platform != PlatformID.Win32NT) return false;
            try
            {
                NativeMethods.FILETIME creation, exit, kernel, user;
                if (!NativeMethods.GetProcessTimes(NativeMethods.GetCurrentProcess(), out creation, out exit, out kernel, out user)) return false;
                ulong k = NativeMethods.ToUInt64(kernel);
                ulong u = NativeMethods.ToUInt64(user);
                total = TimeSpan.FromTicks((long)(k + u));
                return true;
            }
            catch
            {
                return false;
            }
        }

        private static ulong Delta(ulong current, ulong previous)
        {
            return current >= previous ? current - previous : 0; // 计数器回绕/异常 -> 0
        }

        internal static double Clamp(double v, double min, double max)
        {
            return v < min ? min : (v > max ? max : v);
        }
    }

    // ========================================================================
    // GPU PDH 后台采样器
    // ========================================================================

    internal sealed class GpuPdhWorker : IDisposable
    {
        private readonly object _lock = new object();
        private readonly string _enginePath;
        private readonly string _memoryPath;
        private readonly bool _useEnglish;
        private readonly bool _skipDxgi;
        private readonly int _testDelayMs;

        // ---- 由 _lock 保护的线程间状态 ----
        private Thread _thread;
        private bool _started;
        private bool _stop;
        private bool _disposed;
        private bool _baselineDone;
        private bool _initFailed;
        private string _initDetail = "";
        private long _requestSeq;
        private bool _requestPending;
        private long _completedSeq;
        private long _lastRequestTicks;
        private GpuSnapshot _latest;

        // ---- 仅后台线程访问 ----
        private IntPtr _query;
        private IntPtr _engineCounter;
        private IntPtr _memoryCounter;
        private string _engineInitError;
        private string _memoryInitError;
        private readonly PdhArrayBuffer _engineBuffer = new PdhArrayBuffer();
        private readonly PdhArrayBuffer _memoryBuffer = new PdhArrayBuffer();
        private readonly Dictionary<string, double> _typeTotals = new Dictionary<string, double>(StringComparer.OrdinalIgnoreCase);
        private readonly List<AdapterUsage> _adapterUsages = new List<AdapterUsage>();
        private readonly HashSet<string> _memSeen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        private readonly Dictionary<string, GpuAdapterInfo> _dxgiByLuid = new Dictionary<string, GpuAdapterInfo>(StringComparer.OrdinalIgnoreCase);
        private string _dxgiError;

        public GpuPdhWorker(HardwareSamplerOptions options)
        {
            _enginePath = options.GpuEngineCounterPath ?? "";
            _memoryPath = options.GpuMemoryCounterPath ?? "";
            _useEnglish = options.GpuUseEnglishCounters;
            _skipDxgi = options.SkipDxgiAdapterNames;
            _testDelayMs = options.GpuTestDelayMs;
        }

        public void Start()
        {
            lock (_lock)
            {
                if (_started || _disposed) return;
                _started = true;
                var t = new Thread(ThreadMain);
                t.IsBackground = true;
                t.Name = "HardwareSampler.GpuPdh";
                _thread = t;
                t.Start();
            }
        }

        /// <summary>
        /// 读取 GPU 数据。isFirstSample=true 时只启动基线、立即返回 N/A；
        /// 否则最多阻塞 timeoutMs（共享预算：等基线 + 等刷新），超时回退新鲜缓存或 N/A。
        /// </summary>
        public GpuReadResult Read(int timeoutMs, int minRefreshMs, int maxCacheAgeMs, bool isFirstSample)
        {
            if (isFirstSample)
            {
                lock (_lock)
                {
                    if (_disposed) return GpuReadResult.Unavailable("disposed");
                    if (_baselineDone && _initFailed) return GpuReadResult.Unavailable(_initDetail);
                    return GpuReadResult.Unavailable("PDH baseline (first sample)");
                }
            }

            long startTicks = Stopwatch.GetTimestamp();
            long deadlineTicks = startTicks + MsToTicks(timeoutMs);

            // 1) 等待基线完成（共享超时预算）
            lock (_lock)
            {
                if (_disposed) return GpuReadResult.Unavailable("disposed");
                if (!_started) return GpuReadResult.Unavailable("PDH not started");
                if (!_baselineDone && timeoutMs > 0)
                {
                    while (!_baselineDone && !_stop && !_disposed)
                    {
                        int rem = RemainingMs(deadlineTicks);
                        if (rem <= 0) break;
                        Monitor.Wait(_lock, rem);
                    }
                }
                if (!_baselineDone)
                {
                    return GpuReadResult.Unavailable("PDH initializing (baseline pending" + (timeoutMs > 0 ? " >" + timeoutMs + " ms" : "") + ")");
                }
                if (_initFailed)
                {
                    return GpuReadResult.Unavailable(_initDetail);
                }
            }

            // 2) 到期则发起刷新请求
            bool requested = false;
            long req = 0;
            lock (_lock)
            {
                long now = Stopwatch.GetTimestamp();
                bool due = _lastRequestTicks == 0 ||
                           (now - _lastRequestTicks) * 1000.0 / Stopwatch.Frequency >= minRefreshMs;
                if (due)
                {
                    _lastRequestTicks = now;
                    _requestSeq++;
                    req = _requestSeq;
                    _requestPending = true;
                    Monitor.PulseAll(_lock);
                    requested = true;
                }
            }

            // 3) 等待本次刷新完成（共享超时预算）
            bool completed = false;
            if (requested && timeoutMs > 0)
            {
                lock (_lock)
                {
                    while (_completedSeq < req && !_stop && !_disposed)
                    {
                        int rem = RemainingMs(deadlineTicks);
                        if (rem <= 0) break;
                        Monitor.Wait(_lock, rem);
                    }
                    completed = _completedSeq >= req;
                }
            }

            // 4) 决策：新结果 / 缓存回退 / N/A
            lock (_lock)
            {
                GpuSnapshot snap = _latest;
                if (snap == null)
                {
                    if (requested && !completed)
                    {
                        return GpuReadResult.Unavailable(
                            timeoutMs > 0
                                ? "PDH refresh timeout (>" + timeoutMs + " ms); no data yet"
                                : "PDH refresh pending (timeout 0 ms); no data yet");
                    }
                    return GpuReadResult.Unavailable("PDH no data yet");
                }

                double ageMs = AgeMs(snap);
                if (completed || !requested)
                {
                    if (!requested && ageMs > maxCacheAgeMs)
                    {
                        return GpuReadResult.Unavailable("PDH data stale (" + FmtMs(ageMs) + " ms old)");
                    }
                    return GpuReadResult.FromSnapshot(snap, ageMs, null);
                }

                // 已发起但未在预算内完成（超时，或 timeoutMs=0 不等待）
                if (ageMs <= maxCacheAgeMs)
                {
                    string prefix = timeoutMs > 0
                        ? "PDH refresh timeout (>" + timeoutMs + " ms); cached " + FmtMs(ageMs) + " ms old"
                        : "PDH refresh pending; cached " + FmtMs(ageMs) + " ms old";
                    return GpuReadResult.FromSnapshot(snap, ageMs, prefix);
                }
                return GpuReadResult.Unavailable(
                    timeoutMs > 0
                        ? "PDH refresh timeout (>" + timeoutMs + " ms); cached data expired (" + FmtMs(ageMs) + " ms old)"
                        : "PDH refresh pending; cached data expired (" + FmtMs(ageMs) + " ms old)");
            }
        }

        public void Dispose()
        {
            Thread t;
            lock (_lock)
            {
                if (_disposed) return;
                _disposed = true;
                _stop = true;
                Monitor.PulseAll(_lock);
                t = _thread;
            }
            if (t != null && t.IsAlive && t != Thread.CurrentThread)
            {
                try
                {
                    t.Join(500);
                }
                catch
                {
                }
            }
            // 若线程仍未退出（PDH 驱动卡死），查询句柄由后台线程在返回后的 finally 中关闭，避免 use-after-close。
        }

        // -------------------- 后台线程 --------------------

        private void ThreadMain()
        {
            bool initOk = false;
            string initDetail = null;
            try
            {
                initOk = OpenAndBaseline(out initDetail);
            }
            catch (Exception ex)
            {
                initOk = false;
                initDetail = "PDH init exception: " + ex.GetType().Name + ": " + ex.Message;
            }

            lock (_lock)
            {
                _baselineDone = true;
                _initFailed = !initOk;
                _initDetail = initDetail ?? (initOk ? "" : "PDH init failed");
                Monitor.PulseAll(_lock);
            }

            if (!initOk)
            {
                CloseQuery();
                return;
            }

            try
            {
                while (true)
                {
                    long req;
                    lock (_lock)
                    {
                        while (!_stop && !_requestPending) Monitor.Wait(_lock);
                        if (_stop) break;
                        _requestPending = false;
                        req = _requestSeq;
                    }

                    GpuSnapshot snap;
                    try
                    {
                        if (_testDelayMs > 0) Thread.Sleep(_testDelayMs);
                        snap = CollectSnapshot();
                    }
                    catch (Exception ex)
                    {
                        snap = GpuSnapshot.Failure("PDH refresh exception: " + ex.GetType().Name + ": " + ex.Message);
                    }

                    lock (_lock)
                    {
                        _latest = snap;
                        _completedSeq = req;
                        Monitor.PulseAll(_lock);
                    }
                }
            }
            finally
            {
                CloseQuery();
            }
        }

        private bool OpenAndBaseline(out string detail)
        {
            detail = null;
            try
            {
                if (_testDelayMs > 0) Thread.Sleep(_testDelayMs);

                // 1) PdhExpandWildCardPath：探测/诊断用时展开实例（快照会过期，因此只用于诊断；
                //    实际每次采样用通配符计数器 + PdhGetFormattedCounterArray 动态枚举）。
                string expEngErr, expMemErr;
                int expEng = TryExpandCount(_enginePath, out expEngErr);
                int expMem = TryExpandCount(_memoryPath, out expMemErr);

                // 2) DXGI 适配器名（可选，仅用于把 LUID 映射成显卡名；失败不影响数值）
                if (!_skipDxgi)
                {
                    try
                    {
                        string dxgiErr;
                        List<GpuAdapterInfo> adapters = DxgiAdapterEnumerator.TryEnumerate(out dxgiErr);
                        _dxgiError = dxgiErr;
                        if (adapters != null)
                        {
                            for (int i = 0; i < adapters.Count; i++)
                            {
                                GpuAdapterInfo a = adapters[i];
                                if (!string.IsNullOrEmpty(a.LuidKey)) _dxgiByLuid[a.LuidKey] = a;
                            }
                        }
                    }
                    catch (Exception ex)
                    {
                        _dxgiError = ex.GetType().Name + ": " + ex.Message;
                    }
                }

                // 3) 打开查询并添加通配符计数器
                uint st = PdhNative.PdhOpenQueryW(null, IntPtr.Zero, out _query);
                if (st != 0)
                {
                    _query = IntPtr.Zero;
                    detail = "PDH PdhOpenQueryW failed 0x" + Hex8(st);
                    return false;
                }

                if (_enginePath.Length > 0)
                {
                    if (!TryAddCounter(_enginePath, out _engineCounter, out _engineInitError))
                    {
                        _engineCounter = IntPtr.Zero;
                    }
                }
                else
                {
                    _engineInitError = "engine counter path empty";
                }

                if (_memoryPath.Length > 0)
                {
                    if (!TryAddCounter(_memoryPath, out _memoryCounter, out _memoryInitError))
                    {
                        _memoryCounter = IntPtr.Zero;
                    }
                }
                else
                {
                    _memoryInitError = "memory counter path empty";
                }

                if (_engineCounter == IntPtr.Zero && _memoryCounter == IntPtr.Zero)
                {
                    detail = "PDH counters unavailable: engine=" + (_engineInitError ?? "n/a") +
                             "; memory=" + (_memoryInitError ?? "n/a") +
                             "; expand engine=" + FmtExpand(expEng, expEngErr) +
                             ", memory=" + FmtExpand(expMem, expMemErr);
                    CloseQuery();
                    return false;
                }

                // 4) 建立基线（速率计数器需要两次 Collect 才有值）
                uint cs = PdhNative.PdhCollectQueryData(_query);
                if (cs != 0)
                {
                    detail = "PDH baseline PdhCollectQueryData failed 0x" + Hex8(cs) +
                             "; engine=" + (_engineInitError ?? "ok") +
                             "; memory=" + (_memoryInitError ?? "ok");
                    CloseQuery();
                    return false;
                }

                // 5) 预热读取：首次读取速率计数器可能返回 PDH_INVALID_DATA（预期），忽略；
                //    同时预分配并复用 PDH 数组缓冲区，避免每次采样重新分配。
                if (_engineCounter != IntPtr.Zero)
                {
                    uint c;
                    ReadFormattedArray(_engineCounter, PdhNative.PDH_FMT_DOUBLE | PdhNative.PDH_FMT_NOCAP100, _engineBuffer, out c);
                }
                if (_memoryCounter != IntPtr.Zero)
                {
                    uint c;
                    ReadFormattedArray(_memoryCounter, PdhNative.PDH_FMT_LARGE | PdhNative.PDH_FMT_NOSCALE, _memoryBuffer, out c);
                }
                return true;
            }
            catch (Exception ex)
            {
                detail = "PDH init exception: " + ex.GetType().Name + ": " + ex.Message;
                CloseQuery();
                return false;
            }
        }

        private GpuSnapshot CollectSnapshot()
        {
            long t0 = Stopwatch.GetTimestamp();
            uint collectSt = PdhNative.PdhCollectQueryData(_query);
            if (collectSt != 0)
            {
                return GpuSnapshot.Failure("PDH PdhCollectQueryData failed 0x" + Hex8(collectSt));
            }

            // ---- \GPU Engine(*)\Utilization Percentage ----
            bool utilOk = false;
            string engineErr = null;
            int engineInstances = 0;
            int active3d = 0;
            double sum3d = 0.0;
            double sumHp3d = 0.0;
            double busiest = 0.0;
            string busiestName = "";
            _typeTotals.Clear();

            if (_engineCounter != IntPtr.Zero)
            {
                uint count;
                uint rs = ReadFormattedArray(
                    _engineCounter,
                    PdhNative.PDH_FMT_DOUBLE | PdhNative.PDH_FMT_NOCAP100,
                    _engineBuffer,
                    out count);
                if (rs != 0)
                {
                    engineErr = "PdhGetFormattedCounterArrayW 0x" + Hex8(rs);
                }
                else if (count == 0)
                {
                    engineErr = "no GPU Engine instances";
                }
                else
                {
                    int valid = 0;
                    int n = (int)count;
                    IntPtr basePtr = _engineBuffer.Buffer;
                    for (int i = 0; i < n; i++)
                    {
                        IntPtr p = IntPtr.Add(basePtr, i * PdhArrayBuffer.ItemSize);
                        IntPtr namePtr;
                        uint cstatus;
                        double val;
                        long lval;
                        PdhArrayBuffer.ReadItem(p, out namePtr, out cstatus, out val, out lval);
                        if (cstatus != 0 && cstatus != 1) continue;
                        if (double.IsNaN(val) || double.IsInfinity(val)) continue;
                        valid++;
                        if (val <= 0.0) continue; // 0 值实例对合计无贡献；跳过字符串分配
                        string inst = namePtr != IntPtr.Zero ? (Marshal.PtrToStringUni(namePtr) ?? "") : "";
                        string type = ExtractEngType(inst);
                        if (type.Length == 0) type = "Unknown";
                        double t;
                        if (_typeTotals.TryGetValue(type, out t)) _typeTotals[type] = t + val;
                        else _typeTotals[type] = val;
                        if (Is3DType(type))
                        {
                            sum3d += val;
                            active3d++;
                        }
                        if (string.Equals(type, "High Priority 3D", StringComparison.OrdinalIgnoreCase))
                        {
                            sumHp3d += val;
                        }
                    }
                    if (valid == 0)
                    {
                        engineErr = "no valid GPU Engine instances";
                    }
                    else
                    {
                        utilOk = true;
                        engineInstances = n;
                        foreach (KeyValuePair<string, double> kv in _typeTotals)
                        {
                            if (kv.Value > busiest)
                            {
                                busiest = kv.Value;
                                busiestName = kv.Key;
                            }
                        }
                    }
                }
            }
            else
            {
                engineErr = _engineInitError ?? "engine counter unavailable";
            }

            // ---- \GPU Adapter Memory(*)\Dedicated Usage ----
            bool memOk = false;
            string memErr = null;
            long memSum = 0;
            int memAdapters = 0;
            _adapterUsages.Clear();
            _memSeen.Clear();

            if (_memoryCounter != IntPtr.Zero)
            {
                uint count;
                uint rs = ReadFormattedArray(
                    _memoryCounter,
                    PdhNative.PDH_FMT_LARGE | PdhNative.PDH_FMT_NOSCALE,
                    _memoryBuffer,
                    out count);
                if (rs != 0)
                {
                    memErr = "PdhGetFormattedCounterArrayW 0x" + Hex8(rs);
                }
                else if (count == 0)
                {
                    memErr = "no GPU Adapter Memory instances";
                }
                else
                {
                    int n = (int)count;
                    IntPtr basePtr = _memoryBuffer.Buffer;
                    for (int i = 0; i < n; i++)
                    {
                        IntPtr p = IntPtr.Add(basePtr, i * PdhArrayBuffer.ItemSize);
                        IntPtr namePtr;
                        uint cstatus;
                        double dval;
                        long bytes;
                        PdhArrayBuffer.ReadItem(p, out namePtr, out cstatus, out dval, out bytes);
                        if (cstatus != 0 && cstatus != 1) continue;
                        if (bytes < 0) continue;
                        string inst = namePtr != IntPtr.Zero ? (Marshal.PtrToStringUni(namePtr) ?? "") : "";
                        if (inst.Length == 0) continue;
                        // 按完整实例名去重，避免重复实例被重复累加
                        if (!_memSeen.Add(inst)) continue;
                        memSum += bytes;
                        memAdapters++;
                        AdapterUsage au;
                        au.LuidKey = ExtractLuidKey(inst);
                        au.Bytes = bytes;
                        _adapterUsages.Add(au);
                    }
                    if (memAdapters > 0) memOk = true;
                    else memErr = "no valid GPU Adapter Memory instances";
                }
            }
            else
            {
                memErr = _memoryInitError ?? "memory counter unavailable";
            }

            // ---- 组装 GpuDetail ----
            double totalMs = ElapsedMs(t0);
            var sb = new StringBuilder(192);
            sb.Append("PDH");
            if (utilOk)
            {
                double util = HardwareSampler.Clamp(sum3d, 0.0, 100.0);
                sb.Append(" | 3D ").Append(Fmt1(util)).Append('%');
                sb.Append(" (3D+HP3D, active ").Append(active3d).Append(')');
                if (sum3d > 100.05)
                {
                    sb.Append(" [raw sum ").Append(Fmt1(sum3d)).Append("%]");
                }
                if (sumHp3d > 0.005)
                {
                    sb.Append(" [HP3D ").Append(Fmt1(HardwareSampler.Clamp(sumHp3d, 0.0, 100.0))).Append("%]");
                }
                if (busiest > 0.005 && busiestName.Length > 0)
                {
                    sb.Append(" | busiest ").Append(busiestName).Append(' ')
                      .Append(Fmt1(HardwareSampler.Clamp(busiest, 0.0, 100.0))).Append('%');
                }
                sb.Append(" | ").Append(engineInstances).Append(" engine inst");
            }
            else
            {
                sb.Append(" | 3D n/a (").Append(engineErr ?? "unavailable").Append(')');
            }

            sb.Append(" | ");
            if (memOk)
            {
                sb.Append("adapters: ");
                for (int i = 0; i < _adapterUsages.Count; i++)
                {
                    if (i > 0) sb.Append(", ");
                    string luidKey = _adapterUsages[i].LuidKey ?? "";
                    string name;
                    if (!TryGetAdapterDisplayName(luidKey, out name))
                    {
                        name = "LUID " + ShortLuid(luidKey);
                    }
                    sb.Append(name).Append(' ').Append(FormatBytesCompact(_adapterUsages[i].Bytes));
                }
            }
            else
            {
                sb.Append("memory n/a (").Append(memErr ?? "unavailable").Append(')');
            }
            sb.Append(" | ").Append(Fmt1(totalMs)).Append(" ms");

            var snap = new GpuSnapshot();
            snap.MonoTicks = Stopwatch.GetTimestamp();
            snap.UtilAvailable = utilOk;
            snap.Util3DPercent = utilOk ? (float)HardwareSampler.Clamp(sum3d, 0.0, 100.0) : float.NaN;
            snap.BusiestPercent = (utilOk && busiestName.Length > 0) ? (float)HardwareSampler.Clamp(busiest, 0.0, 100.0) : float.NaN;
            snap.BusiestName = busiestName ?? "";
            snap.MemoryAvailable = memOk;
            snap.DedicatedBytes = memOk ? memSum : 0L;
            snap.Detail = sb.ToString();
            return snap;
        }

        // -------------------- 辅助 --------------------

        private bool TryAddCounter(string path, out IntPtr counter, out string error)
        {
            counter = IntPtr.Zero;
            error = null;
            try
            {
                if (_useEnglish)
                {
                    uint st = PdhNative.PdhAddEnglishCounterW(_query, path, IntPtr.Zero, out counter);
                    if (st == 0) return true;
                    IntPtr c2;
                    uint st2 = PdhNative.PdhAddCounterW(_query, path, IntPtr.Zero, out c2);
                    if (st2 == 0)
                    {
                        counter = c2;
                        return true;
                    }
                    error = "PdhAddEnglishCounterW 0x" + Hex8(st) + " / PdhAddCounterW 0x" + Hex8(st2);
                }
                else
                {
                    uint st = PdhNative.PdhAddCounterW(_query, path, IntPtr.Zero, out counter);
                    if (st == 0) return true;
                    error = "PdhAddCounterW 0x" + Hex8(st);
                }
            }
            catch (Exception ex)
            {
                error = ex.GetType().Name + ": " + ex.Message;
            }
            counter = IntPtr.Zero;
            return false;
        }

        private static uint ReadFormattedArray(IntPtr counter, uint format, PdhArrayBuffer buffer, out uint itemCount)
        {
            itemCount = 0;
            uint size = 0;
            uint count = 0;
            uint st = PdhNative.PdhGetFormattedCounterArrayW(counter, format, ref size, ref count, IntPtr.Zero);
            if (st == 0)
            {
                itemCount = count;
                return 0;
            }
            if (st != PdhNative.PDH_MORE_DATA) return st;

            for (int attempt = 0; attempt < 4; attempt++)
            {
                if (size == 0) size = 1;
                buffer.EnsureCapacity(size + 256); // 预留余量，吸收调用间实例数变化
                uint sz = (uint)buffer.Capacity;
                uint c2 = count;
                st = PdhNative.PdhGetFormattedCounterArrayW(counter, format, ref sz, ref c2, buffer.Buffer);
                if (st == 0)
                {
                    itemCount = c2;
                    return 0;
                }
                if (st != PdhNative.PDH_MORE_DATA) return st;
                size = sz;
                count = c2;
            }
            return st;
        }

        private static int TryExpandCount(string path, out string error)
        {
            error = null;
            if (string.IsNullOrEmpty(path))
            {
                error = "empty path";
                return -1;
            }
            try
            {
                uint len = 0;
                uint st = PdhNative.PdhExpandWildCardPathW(null, path, IntPtr.Zero, ref len, 0);
                if (st == 0 && len == 0) return 0;
                if (len == 0)
                {
                    error = "0x" + Hex8(st);
                    return -1;
                }
                IntPtr buf = Marshal.AllocHGlobal((int)((len + 2) * 2));
                try
                {
                    uint l2 = len;
                    st = PdhNative.PdhExpandWildCardPathW(null, path, buf, ref l2, 0);
                    if (st != 0)
                    {
                        error = "0x" + Hex8(st);
                        return -1;
                    }
                    int count = 0;
                    int pos = 0;
                    int limit = (int)l2;
                    while (pos < limit)
                    {
                        string s = Marshal.PtrToStringUni(IntPtr.Add(buf, pos * 2));
                        if (string.IsNullOrEmpty(s)) break;
                        count++;
                        pos += s.Length + 1;
                    }
                    return count;
                }
                finally
                {
                    Marshal.FreeHGlobal(buf);
                }
            }
            catch (Exception ex)
            {
                error = ex.GetType().Name + ": " + ex.Message;
                return -1;
            }
        }

        private void CloseQuery()
        {
            try
            {
                if (_query != IntPtr.Zero) PdhNative.PdhCloseQuery(_query);
            }
            catch
            {
            }
            _query = IntPtr.Zero;
            _engineCounter = IntPtr.Zero;
            _memoryCounter = IntPtr.Zero;
            _engineBuffer.Free();
            _memoryBuffer.Free();
        }

        private bool TryGetAdapterDisplayName(string luidKey, out string name)
        {
            name = null;
            if (string.IsNullOrEmpty(luidKey)) return false;
            GpuAdapterInfo info;
            if (!_dxgiByLuid.TryGetValue(luidKey, out info)) return false;
            string n = info.Name ?? "";
            if (n.Length == 0) return false;
            if ((info.Flags & 2u) != 0) n += " [SW]";
            if ((info.Flags & 1u) != 0) n += " [Remote]";
            name = n;
            return true;
        }

        private static bool Is3DType(string type)
        {
            return string.Equals(type, "3D", StringComparison.OrdinalIgnoreCase) ||
                   string.Equals(type, "High Priority 3D", StringComparison.OrdinalIgnoreCase);
        }

        private static string ExtractEngType(string instanceName)
        {
            if (string.IsNullOrEmpty(instanceName)) return "";
            int i = instanceName.IndexOf("engtype_", StringComparison.OrdinalIgnoreCase);
            if (i < 0) return "";
            string t = instanceName.Substring(i + 8).Trim();
            return t;
        }

        private static string ExtractLuidKey(string instanceName)
        {
            if (string.IsNullOrEmpty(instanceName)) return "";
            int i = instanceName.IndexOf("luid_", StringComparison.OrdinalIgnoreCase);
            int j = instanceName.IndexOf("_phys_", StringComparison.OrdinalIgnoreCase);
            if (i < 0 || j < 0 || j <= i) return "";
            return instanceName.Substring(i + 5, j - (i + 5)).ToLowerInvariant();
        }

        private static string ShortLuid(string luidKey)
        {
            try
            {
                if (string.IsNullOrEmpty(luidKey)) return "?";
                string[] parts = luidKey.Split('_');
                if (parts.Length < 2) return luidKey;
                string hs = parts[0];
                string ls = parts[1];
                if (hs.StartsWith("0x", StringComparison.OrdinalIgnoreCase)) hs = hs.Substring(2);
                if (ls.StartsWith("0x", StringComparison.OrdinalIgnoreCase)) ls = ls.Substring(2);
                uint high = uint.Parse(hs, NumberStyles.HexNumber, CultureInfo.InvariantCulture);
                uint low = uint.Parse(ls, NumberStyles.HexNumber, CultureInfo.InvariantCulture);
                if (high == 0) return "0x" + low.ToString("X", CultureInfo.InvariantCulture);
                return "0x" + high.ToString("X8", CultureInfo.InvariantCulture) + "_" + low.ToString("X8", CultureInfo.InvariantCulture);
            }
            catch
            {
                return luidKey;
            }
        }

        private static string FormatBytesCompact(long bytes)
        {
            if (bytes < 0) bytes = 0;
            const double GiB = 1073741824.0;
            const double MiB = 1048576.0;
            const double KiB = 1024.0;
            if (bytes >= GiB) return (bytes / GiB).ToString("0.00", CultureInfo.InvariantCulture) + " GiB";
            if (bytes >= MiB) return (bytes / MiB).ToString("0.0", CultureInfo.InvariantCulture) + " MiB";
            if (bytes >= KiB) return (bytes / KiB).ToString("0.0", CultureInfo.InvariantCulture) + " KiB";
            return bytes.ToString(CultureInfo.InvariantCulture) + " B";
        }

        private static string FmtExpand(int count, string error)
        {
            if (count >= 0) return count.ToString(CultureInfo.InvariantCulture);
            return "err(" + (error ?? "?") + ")";
        }

        private static string Fmt1(double v)
        {
            return v.ToString("0.0", CultureInfo.InvariantCulture);
        }

        private static string FmtMs(double ms)
        {
            return ms < 10 ? ms.ToString("0.0", CultureInfo.InvariantCulture) : ms.ToString("0", CultureInfo.InvariantCulture);
        }

        private static string Hex8(uint v)
        {
            return "0x" + v.ToString("X8", CultureInfo.InvariantCulture);
        }

        private static double ElapsedMs(long startTicks)
        {
            return (Stopwatch.GetTimestamp() - startTicks) * 1000.0 / Stopwatch.Frequency;
        }

        private static double AgeMs(GpuSnapshot snap)
        {
            double ms = (Stopwatch.GetTimestamp() - snap.MonoTicks) * 1000.0 / Stopwatch.Frequency;
            return ms < 0 ? 0 : ms;
        }

        private static long MsToTicks(int ms)
        {
            return (long)Math.Ceiling(ms * (Stopwatch.Frequency / 1000.0));
        }

        private static int RemainingMs(long deadlineTicks)
        {
            long rem = deadlineTicks - Stopwatch.GetTimestamp();
            if (rem <= 0) return 0;
            double ms = rem * 1000.0 / Stopwatch.Frequency;
            if (ms >= int.MaxValue) return int.MaxValue;
            int r = (int)Math.Ceiling(ms);
            return r < 1 ? 1 : r;
        }
    }

    internal sealed class GpuSnapshot
    {
        public long MonoTicks;
        public bool UtilAvailable;
        public float Util3DPercent;
        public float BusiestPercent;
        public string BusiestName = "";
        public bool MemoryAvailable;
        public long DedicatedBytes;
        public string Detail = "";

        public static GpuSnapshot Failure(string detail)
        {
            var s = new GpuSnapshot();
            s.MonoTicks = Stopwatch.GetTimestamp();
            s.Detail = detail ?? "";
            return s;
        }
    }

    internal struct GpuReadResult
    {
        public bool UtilAvailable;
        public bool MemoryAvailable;
        public float UtilPercent;
        public bool BusiestAvailable;
        public float BusiestPercent;
        public string BusiestName;
        public long DedicatedBytes;
        public double AgeMs;
        public string Detail;

        public static GpuReadResult Unavailable(string detail)
        {
            var r = new GpuReadResult();
            r.UtilAvailable = false;
            r.MemoryAvailable = false;
            r.UtilPercent = float.NaN;
            r.BusiestAvailable = false;
            r.BusiestPercent = float.NaN;
            r.BusiestName = "";
            r.DedicatedBytes = 0L;
            r.AgeMs = double.NaN;
            r.Detail = detail ?? "";
            return r;
        }

        public static GpuReadResult FromSnapshot(GpuSnapshot snap, double ageMs, string prefix)
        {
            var r = new GpuReadResult();
            r.UtilAvailable = snap.UtilAvailable;
            r.MemoryAvailable = snap.MemoryAvailable;
            r.UtilPercent = snap.UtilAvailable ? snap.Util3DPercent : float.NaN;
            r.BusiestAvailable = snap.UtilAvailable && !float.IsNaN(snap.BusiestPercent);
            r.BusiestPercent = r.BusiestAvailable ? snap.BusiestPercent : float.NaN;
            r.BusiestName = snap.BusiestName ?? "";
            r.DedicatedBytes = snap.MemoryAvailable ? snap.DedicatedBytes : 0L;
            r.AgeMs = ageMs;
            string d = snap.Detail ?? "";
            r.Detail = string.IsNullOrEmpty(prefix) ? d : (prefix + " | " + d);
            return r;
        }
    }

    internal struct AdapterUsage
    {
        public string LuidKey;
        public long Bytes;
    }

    // ========================================================================
    // PDH 数组缓冲与条目读取（显式布局按 Windows ABI；启动时自检，失败回退托管结构）
    // ========================================================================

    internal sealed class PdhArrayBuffer
    {
        public IntPtr Buffer;
        public int Capacity;

        public static readonly int ItemSize;
        public static readonly int CStatusOffset;
        public static readonly int ValueOffset;
        public static readonly bool FastLayout;

        static PdhArrayBuffer()
        {
            try
            {
                ItemSize = Marshal.SizeOf(typeof(PdhNative.PDH_FMT_COUNTERVALUE_ITEM_W));
                int fmtOffset = (int)Marshal.OffsetOf(typeof(PdhNative.PDH_FMT_COUNTERVALUE_ITEM_W), "FmtValue");
                CStatusOffset = fmtOffset;
                ValueOffset = fmtOffset + 8;
                FastLayout = ItemSize == 24 && fmtOffset == 8;
            }
            catch
            {
                ItemSize = 24;
                CStatusOffset = 8;
                ValueOffset = 16;
                FastLayout = false;
            }
        }

        public void EnsureCapacity(uint bytes)
        {
            if (bytes == 0) return;
            if (Buffer != IntPtr.Zero && Capacity >= (int)bytes) return;
            int newCap = (int)bytes + 1024;
            IntPtr nb = Marshal.AllocHGlobal(newCap);
            if (Buffer != IntPtr.Zero) Marshal.FreeHGlobal(Buffer);
            Buffer = nb;
            Capacity = newCap;
        }

        public void Free()
        {
            if (Buffer != IntPtr.Zero)
            {
                try { Marshal.FreeHGlobal(Buffer); } catch { }
                Buffer = IntPtr.Zero;
            }
            Capacity = 0;
        }

        public static void ReadItem(IntPtr itemPtr, out IntPtr namePtr, out uint cstatus, out double dval, out long lval)
        {
            if (FastLayout)
            {
                namePtr = Marshal.ReadIntPtr(itemPtr);
                cstatus = (uint)Marshal.ReadInt32(itemPtr, CStatusOffset);
                long bits = Marshal.ReadInt64(itemPtr, ValueOffset);
                lval = bits;
                dval = BitConverter.Int64BitsToDouble(bits);
            }
            else
            {
                var item = (PdhNative.PDH_FMT_COUNTERVALUE_ITEM_W)Marshal.PtrToStructure(itemPtr, typeof(PdhNative.PDH_FMT_COUNTERVALUE_ITEM_W));
                namePtr = item.szName;
                cstatus = item.FmtValue.CStatus;
                dval = item.FmtValue.DoubleValue;
                lval = item.FmtValue.LargeValue;
            }
        }
    }

    // ========================================================================
    // DXGI 适配器枚举（仅取名称/标志，用于 GpuDetail；全部 best-effort）
    // ========================================================================

    internal sealed class GpuAdapterInfo
    {
        public string LuidKey;
        public string Name;
        public uint Flags;
        public ulong DedicatedVideoMemory;
    }

    internal static class DxgiAdapterEnumerator
    {
        [StructLayout(LayoutKind.Sequential)]
        private struct LUID
        {
            public uint LowPart;
            public int HighPart;
        }

        [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode)]
        private struct DXGI_ADAPTER_DESC1
        {
            [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 128)]
            public string Description;
            public uint VendorId;
            public uint DeviceId;
            public uint SubSysId;
            public uint Revision;
            public UIntPtr DedicatedVideoMemory;
            public UIntPtr DedicatedSystemMemory;
            public UIntPtr SharedSystemMemory;
            public LUID AdapterLuid;
            public uint Flags;
        }

        [UnmanagedFunctionPointer(CallingConvention.Winapi)]
        private delegate int EnumAdapters1Delegate(IntPtr factory, uint adapter, out IntPtr ppAdapter);

        [UnmanagedFunctionPointer(CallingConvention.Winapi)]
        private delegate int GetDesc1Delegate(IntPtr adapter, out DXGI_ADAPTER_DESC1 desc);

        [DllImport("dxgi.dll", EntryPoint = "CreateDXGIFactory1", ExactSpelling = true, PreserveSig = true)]
        private static extern int CreateDXGIFactory1(ref Guid riid, out IntPtr ppFactory);

        private static readonly Guid IID_IDXGIFactory1 = new Guid("770aae78-f26f-4dba-a829-253c83d1b387");

        public static List<GpuAdapterInfo> TryEnumerate(out string error)
        {
            error = null;
            var result = new List<GpuAdapterInfo>();
            IntPtr factory = IntPtr.Zero;
            try
            {
                Guid iid = IID_IDXGIFactory1;
                int hr = CreateDXGIFactory1(ref iid, out factory);
                if (hr != 0 || factory == IntPtr.Zero)
                {
                    error = "CreateDXGIFactory1 0x" + ((uint)hr).ToString("X8", CultureInfo.InvariantCulture);
                    return result;
                }
                EnumAdapters1Delegate enumAdapters1 = GetVtable<EnumAdapters1Delegate>(factory, 12);
                if (enumAdapters1 == null)
                {
                    error = "EnumAdapters1 vtable lookup failed";
                    return result;
                }
                for (uint i = 0; i < 32; i++)
                {
                    IntPtr adapter;
                    int hr2 = enumAdapters1(factory, i, out adapter);
                    if (hr2 != 0 || adapter == IntPtr.Zero) break;
                    try
                    {
                        GetDesc1Delegate getDesc1 = GetVtable<GetDesc1Delegate>(adapter, 10);
                        if (getDesc1 == null) continue;
                        DXGI_ADAPTER_DESC1 desc;
                        int hr3 = getDesc1(adapter, out desc);
                        if (hr3 != 0) continue;
                        var info = new GpuAdapterInfo();
                        info.Name = (desc.Description ?? "").Trim();
                        info.Flags = desc.Flags;
                        info.DedicatedVideoMemory = desc.DedicatedVideoMemory.ToUInt64();
                        info.LuidKey = FormatLuidKey(desc.AdapterLuid.HighPart, desc.AdapterLuid.LowPart);
                        result.Add(info);
                    }
                    finally
                    {
                        try { Marshal.Release(adapter); } catch { }
                    }
                }
                return result;
            }
            catch (Exception ex)
            {
                error = ex.GetType().Name + ": " + ex.Message;
                return result;
            }
            finally
            {
                if (factory != IntPtr.Zero)
                {
                    try { Marshal.Release(factory); } catch { }
                }
            }
        }

        private static T GetVtable<T>(IntPtr comObject, int slot) where T : class
        {
            try
            {
                IntPtr vtbl = Marshal.ReadIntPtr(comObject);
                if (vtbl == IntPtr.Zero) return null;
                IntPtr fn = Marshal.ReadIntPtr(vtbl, slot * IntPtr.Size);
                if (fn == IntPtr.Zero) return null;
                return (T)(object)Marshal.GetDelegateForFunctionPointer(fn, typeof(T));
            }
            catch
            {
                return null;
            }
        }

        internal static string FormatLuidKey(int highPart, uint lowPart)
        {
            // 与 PDH 实例名 luid_0x{high}_0x{low} 对齐（小写、8 位十六进制）
            return "0x" + ((uint)highPart).ToString("x8", CultureInfo.InvariantCulture) +
                   "_0x" + lowPart.ToString("x8", CultureInfo.InvariantCulture);
        }
    }

    // ========================================================================
    // P/Invoke 声明
    // ========================================================================

    internal static class PdhNative
    {
        public const uint PDH_FMT_DOUBLE = 0x00000200;
        public const uint PDH_FMT_LARGE = 0x00000400;
        public const uint PDH_FMT_NOSCALE = 0x00001000;
        public const uint PDH_FMT_NOCAP100 = 0x00008000;
        public const uint PDH_MORE_DATA = 0x800007D2;

        [StructLayout(LayoutKind.Explicit)]
        internal struct PDH_FMT_COUNTERVALUE
        {
            [FieldOffset(0)] public uint CStatus;
            [FieldOffset(8)] public double DoubleValue;
            [FieldOffset(8)] public long LargeValue;
        }

        [StructLayout(LayoutKind.Sequential)]
        internal struct PDH_FMT_COUNTERVALUE_ITEM_W
        {
            public IntPtr szName;
            public PDH_FMT_COUNTERVALUE FmtValue;
        }

        [DllImport("pdh.dll", EntryPoint = "PdhOpenQueryW", CharSet = CharSet.Unicode, ExactSpelling = true)]
        public static extern uint PdhOpenQueryW(string szDataSource, IntPtr dwUserData, out IntPtr phQuery);

        [DllImport("pdh.dll", EntryPoint = "PdhAddEnglishCounterW", CharSet = CharSet.Unicode, ExactSpelling = true)]
        public static extern uint PdhAddEnglishCounterW(IntPtr hQuery, string szFullCounterPath, IntPtr dwUserData, out IntPtr phCounter);

        [DllImport("pdh.dll", EntryPoint = "PdhAddCounterW", CharSet = CharSet.Unicode, ExactSpelling = true)]
        public static extern uint PdhAddCounterW(IntPtr hQuery, string szFullCounterPath, IntPtr dwUserData, out IntPtr phCounter);

        [DllImport("pdh.dll", EntryPoint = "PdhCollectQueryData", ExactSpelling = true)]
        public static extern uint PdhCollectQueryData(IntPtr hQuery);

        [DllImport("pdh.dll", EntryPoint = "PdhCloseQuery", ExactSpelling = true)]
        public static extern uint PdhCloseQuery(IntPtr hQuery);

        [DllImport("pdh.dll", EntryPoint = "PdhGetFormattedCounterArrayW", CharSet = CharSet.Unicode, ExactSpelling = true)]
        public static extern uint PdhGetFormattedCounterArrayW(IntPtr hCounter, uint dwFormat, ref uint lpdwBufferSize, ref uint lpdwItemCount, IntPtr lpItemBuffer);

        [DllImport("pdh.dll", EntryPoint = "PdhExpandWildCardPathW", CharSet = CharSet.Unicode, ExactSpelling = true)]
        public static extern uint PdhExpandWildCardPathW(string szDataSource, string szWildCardPath, IntPtr mszExpandedPathList, ref uint pcchPathListLength, uint dwFlags);
    }

    internal static class NativeMethods
    {
        [StructLayout(LayoutKind.Sequential)]
        internal struct FILETIME
        {
            public uint dwLowDateTime;
            public uint dwHighDateTime;
        }

        [StructLayout(LayoutKind.Sequential)]
        internal struct PROCESS_MEMORY_COUNTERS
        {
            public uint cb;
            public uint PageFaultCount;
            public UIntPtr PeakWorkingSetSize;
            public UIntPtr WorkingSetSize;
            public UIntPtr QuotaPeakPagedPoolUsage;
            public UIntPtr QuotaPagedPoolUsage;
            public UIntPtr QuotaPeakNonPagedPoolUsage;
            public UIntPtr QuotaNonPagedPoolUsage;
            public UIntPtr PagefileUsage;
            public UIntPtr PeakPagefileUsage;
        }

        [DllImport("kernel32.dll", EntryPoint = "GetSystemTimes", ExactSpelling = true, SetLastError = true)]
        [return: MarshalAs(UnmanagedType.Bool)]
        public static extern bool GetSystemTimes(out FILETIME idleTime, out FILETIME kernelTime, out FILETIME userTime);

        [DllImport("kernel32.dll", EntryPoint = "GetProcessTimes", ExactSpelling = true, SetLastError = true)]
        [return: MarshalAs(UnmanagedType.Bool)]
        public static extern bool GetProcessTimes(IntPtr hProcess, out FILETIME creationTime, out FILETIME exitTime, out FILETIME kernelTime, out FILETIME userTime);

        [DllImport("kernel32.dll", EntryPoint = "GetCurrentProcess", ExactSpelling = true)]
        public static extern IntPtr GetCurrentProcess();

        [DllImport("kernel32.dll", EntryPoint = "K32GetProcessMemoryInfo", ExactSpelling = true, SetLastError = true)]
        [return: MarshalAs(UnmanagedType.Bool)]
        public static extern bool K32GetProcessMemoryInfo(IntPtr process, out PROCESS_MEMORY_COUNTERS counters, uint cb);

        public static ulong ToUInt64(FILETIME ft)
        {
            return ((ulong)ft.dwHighDateTime << 32) | ft.dwLowDateTime;
        }
    }
}
