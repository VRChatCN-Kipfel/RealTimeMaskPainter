using System;
using UnityEditor;
using UnityEngine;

namespace Yuwanovo.MaskPainter
{
    /// <summary>v0.12.0 设置小窗（EditorPrefs 用户级持久化）。</summary>
    public sealed class MaskPainterSettingsWindow : EditorWindow
    {
        private static RealTimeMaskPainterWindow _owner;
        private Vector2 _scroll;
        private string _status = "";
        private MessageType _statusType = MessageType.None;
        private int _customAutoMinutes = MaskPainterSettings.DefaultAutoSaveMinutes;

        private static readonly int[] AutoPresets = { 0, 5, 10, 20, 30, 60 };
        private static readonly string[] AutoPresetNames = { "关闭", "5 分钟", "10 分钟（默认）", "20 分钟", "30 分钟", "60 分钟", "自定义…" };
        private static readonly string[] SaveFormatNames = { "工程 .mpmask（默认）", "PSD", "每次询问" };
        private static readonly string[] GpuNames = { "GPU 优先（默认）", "自动", "CPU 优先" };
        private static readonly string[] ExportFormatNames = { "工程 .mpmask", "PSD", "PNG", "JPEG" };

        public static void Open(RealTimeMaskPainterWindow owner)
        {
            _owner = owner;
            var existing = Resources.FindObjectsOfTypeAll<MaskPainterSettingsWindow>();
            MaskPainterSettingsWindow win = existing != null && existing.Length > 0 ? existing[0] : null;
            if (win == null)
            {
                win = CreateInstance<MaskPainterSettingsWindow>();
                win.titleContent = new GUIContent("蒙版绘制 · 设置");
                win.minSize = new Vector2(480f, 560f);
                win.maxSize = new Vector2(640f, 900f);
                win.ShowUtility();
            }
            win.Focus();
        }

        private void OnEnable()
        {
            _customAutoMinutes = MaskPainterSettings.AutoSaveMinutes > 0 ? MaskPainterSettings.AutoSaveMinutes : MaskPainterSettings.DefaultAutoSaveMinutes;
            int cur = MaskPainterSettings.AutoSaveMinutes;
            if (cur > 0 && Array.IndexOf(AutoPresets, cur) < 0) _customAutoMinutes = cur;
        }

        private void OnGUI()
        {
            EditorGUILayout.Space(6f);
            using (var sv = new EditorGUILayout.ScrollViewScope(_scroll))
            {
                _scroll = sv.scrollPosition;
                DrawHeader("保存", "默认保存格式、另存/自动保存、锁定场景保存。");

                int saveFormat = MaskPainterSettings.DefaultSaveFormat;
                int newSaveFormat = EditorGUILayout.Popup("默认保存格式", saveFormat, SaveFormatNames);
                if (newSaveFormat != saveFormat) { MaskPainterSettings.DefaultSaveFormat = newSaveFormat; RepaintOwner(); }

                EditorGUILayout.LabelField("Ctrl+S：已保存过→覆盖当前文件；未保存→按默认格式保存（每次询问→弹另存为面板）。", EditorStyles.wordWrappedMiniLabel);
                EditorGUILayout.LabelField("Ctrl+Alt+S / Ctrl+Shift+S：另存为（弹面板选择工程/PSD/PNG/JPEG；选工程/PSD 会成为当前文件）。", EditorStyles.wordWrappedMiniLabel);
                EditorGUILayout.LabelField("PSD 作为当前文件时，Ctrl+S 只写图层/组/底图/显隐/名称，不写选区/当前层等工具状态；.mpmask 写完整工程。", EditorStyles.wordWrappedMiniLabel);

                EditorGUILayout.Space(4f);
                bool confirm = EditorGUILayout.Toggle("覆盖已有文件前确认", MaskPainterSettings.ConfirmOverwrite);
                if (confirm != MaskPainterSettings.ConfirmOverwrite) MaskPainterSettings.ConfirmOverwrite = confirm;

                // 自动保存
                EditorGUILayout.Space(6f);
                EditorGUILayout.LabelField("自动保存", EditorStyles.boldLabel);
                int curAuto = MaskPainterSettings.AutoSaveMinutes;
                int presetIdx = Array.IndexOf(AutoPresets, curAuto);
                if (presetIdx < 0) presetIdx = AutoPresets.Length; // 自定义
                int newPreset = EditorGUILayout.Popup("自动保存间隔", presetIdx, AutoPresetNames);
                if (newPreset != presetIdx)
                {
                    if (newPreset == AutoPresets.Length)
                    {
                        MaskPainterSettings.AutoSaveMinutes = Mathf.Clamp(_customAutoMinutes, 1, 720);
                    }
                    else
                    {
                        MaskPainterSettings.AutoSaveMinutes = AutoPresets[newPreset];
                        if (AutoPresets[newPreset] > 0) _customAutoMinutes = AutoPresets[newPreset];
                    }
                }
                if (presetIdx == AutoPresets.Length || newPreset == AutoPresets.Length)
                {
                    int mins = EditorGUILayout.IntField("自定义分钟数（1–720）", Mathf.Clamp(_customAutoMinutes, 1, 720), GUILayout.Width(120f));
                    mins = Mathf.Clamp(mins, 1, 720);
                    if (mins != _customAutoMinutes)
                    {
                        _customAutoMinutes = mins;
                        MaskPainterSettings.AutoSaveMinutes = mins;
                    }
                }
                EditorGUILayout.LabelField(MaskPainterSettings.AutoSaveMinutes > 0
                    ? "仅在有未保存更改且空闲时触发（不打断笔画/拖动/变换）。\n当前是 .mpmask：原子更新当前工程并保留 .bak；当前是 PSD/未保存：只写恢复点（不自动改 PSD）。\n恢复点位于 MaskPainterProjects/Autosave/；下次打开插件时在保存区顶部内联提示恢复/忽略/删除。"
                    : "自动保存已关闭；关窗时若有未保存更改仍会写一次恢复点，避免崩溃/误关丢失。", EditorStyles.wordWrappedMiniLabel);

                // 锁定场景保存
                EditorGUILayout.Space(6f);
                EditorGUILayout.LabelField("锁定场景保存（默认关）", EditorStyles.boldLabel);
                bool lockOn = EditorGUILayout.Toggle(new GUIContent("锁定场景保存快捷键", "插件打开期间禁用 Unity File→Save / Save As 快捷键（Ctrl+S / Ctrl+Shift+S）；File 菜单点击、其它脚本/自动保存无法阻止。关闭窗口或关闭此项后恢复。"), MaskPainterSettings.LockSceneSave);
                EditorGUILayout.LabelField("开启后插件打开期间禁用 Unity 场景 Ctrl+S / Ctrl+Shift+S；关闭窗口/关闭此项/重载后自动恢复。", EditorStyles.wordWrappedMiniLabel);
                if (lockOn != MaskPainterSettings.LockSceneSave)
                {
                    MaskPainterSettings.LockSceneSave = lockOn;
                    _status = "";
                    if (lockOn)
                    {
                        bool ok = MaskSceneSaveLock.LockNow();
                        _status = MaskSceneSaveLock.StatusMessage;
                        _statusType = ok ? MessageType.Info : MessageType.Warning;
                    }
                    else
                    {
                        MaskSceneSaveLock.UnlockNow();
                        _status = "场景保存快捷键已恢复（File→Save / Save As 可用）。";
                        _statusType = MessageType.Info;
                    }
                    RepaintOwner();
                }
                if (!string.IsNullOrEmpty(MaskSceneSaveLock.StatusMessage))
                {
                    EditorGUILayout.HelpBox(MaskSceneSaveLock.StatusMessage, MaskSceneSaveLock.LastLockSucceeded || !MaskPainterSettings.LockSceneSave ? MessageType.Info : MessageType.Warning);
                }
                EditorGUILayout.LabelField("提示：实体『保存』按钮与插件窗口内的 Ctrl+S 始终只保存插件当前文件；锁定只影响 Unity 场景保存快捷键。", EditorStyles.wordWrappedMiniLabel);

                EditorGUILayout.Space(8f);
                DrawHeader("导出与导入", "默认导出格式、导入复制/去重与 PSD 栅格化提示。");
                int expFmt = Mathf.Clamp(EditorPrefs.GetInt("MaskPainter.v012.DefaultExportFormat", (int)MaskExportFormat.Png), 0, 3);
                int newExpFmt = EditorGUILayout.Popup("导出弹窗默认格式", expFmt, ExportFormatNames);
                if (newExpFmt != expFmt) EditorPrefs.SetInt("MaskPainter.v012.DefaultExportFormat", newExpFmt);
                bool copyAssets = EditorGUILayout.Toggle("拖入图片/PSD 复制到 Assets/MaskPainter/（去重）", MaskPainterSettings.CopyImportedAssets);
                if (copyAssets != MaskPainterSettings.CopyImportedAssets) MaskPainterSettings.CopyImportedAssets = copyAssets;
                bool rasterWarn = EditorGUILayout.Toggle("PSD 导入前提示需要强制栅格化的图层", MaskPainterSettings.ShowRasterWarning);
                if (rasterWarn != MaskPainterSettings.ShowRasterWarning) MaskPainterSettings.ShowRasterWarning = rasterWarn;
                EditorGUILayout.LabelField("默认目录：工程/PSD → MaskPainterProjects/；图片 → Assets/MaskPainter/Images/；PSD 副本 → Assets/MaskPainter/PSD/；PNG/JPEG → Assets/MaskPainter/Exports/；导出到电脑 → 系统“下载”目录。", EditorStyles.wordWrappedMiniLabel);

                EditorGUILayout.Space(8f);
                DrawHeader("性能 / 撤销 / HUD", "100 步目标、内存上限（默认 512MB）、GPU 优先级与画布右下角资源 HUD。");
                int undoSteps = EditorGUILayout.IntSlider("撤销步数（目标）", MaskPainterSettings.UndoSteps, 10, 200);
                if (undoSteps != MaskPainterSettings.UndoSteps) MaskPainterSettings.UndoSteps = undoSteps;
                int memMb = EditorGUILayout.IntField("撤销内存上限（MB，默认 512）", MaskPainterSettings.UndoMemoryMB);
                memMb = Mathf.Clamp(memMb, 64, 8192);
                if (memMb != MaskPainterSettings.UndoMemoryMB) MaskPainterSettings.UndoMemoryMB = memMb;
                EditorGUILayout.LabelField("超过上限会从最旧历史开始自动淘汰；撤销按钮下方会在占用偏高时显示小字警告（≥80% 黄 / ≥95% 红）。", EditorStyles.wordWrappedMiniLabel);
                int gpu = EditorGUILayout.Popup("计算加速优先级", MaskPainterSettings.GpuPriority, GpuNames);
                if (gpu != MaskPainterSettings.GpuPriority)
                {
                    MaskPainterSettings.GpuPriority = gpu;
                    RepaintOwner();
                }
                EditorGUILayout.LabelField("GPU 优先（默认）：图层合成（画布预览/实时预览/导出/PSD 合并图）与自由变换重采样走 GPU；画笔/选区/魔棒/PSD 解析、调整与效果烘焙走 CPU 参考实现；GPU 不可用/不支持的混合模式/异常自动回退 CPU。\n自动：按图层数与输出像素量选择（小图单层走 CPU）；CPU 优先：全部走 CPU。HUD 可看到 GPU 实际占用。", EditorStyles.wordWrappedMiniLabel);
                bool hud = EditorGUILayout.Toggle("显示画布右下角资源 HUD", MaskPainterSettings.ShowHud);
                if (hud != MaskPainterSettings.ShowHud)
                {
                    MaskPainterSettings.ShowHud = hud;
                    RepaintOwner();
                }
                EditorGUILayout.LabelField("HUD 直接显示 `CPU 12% · 内存 1.3 GB · GPU 8% / 显存 1.2 GB`（不点击展开；拿不到的指标显示 —）。", EditorStyles.wordWrappedMiniLabel);

                EditorGUILayout.Space(8f);
                DrawHeader("视图与变换", "PS 式自由变换与画布外像素。");
                EditorGUILayout.LabelField("自由变换（Ctrl+T）：四角/边手柄缩放（Shift 等比）、角外侧旋转（Shift 吸附 15°）、框内移动；Enter 确认 / Esc 取消。", EditorStyles.wordWrappedMiniLabel);
                EditorGUILayout.LabelField("画布外像素：像 PS 一样保留（不裁切、不丢失），pasteboard 上可见（变暗）；导出/实时预览/PSD 合成图按画布裁切，PSD 导出保留层 bounds。", EditorStyles.wordWrappedMiniLabel);
                EditorGUILayout.LabelField("视图缩放 2%–6400%（滚轮/指针锚点）、空格或中键平移、Ctrl+0 适应、Ctrl+1 100%。", EditorStyles.wordWrappedMiniLabel);

                EditorGUILayout.Space(10f);
                if (!string.IsNullOrEmpty(_status))
                {
                    EditorGUILayout.HelpBox(_status, _statusType);
                }
                using (new EditorGUILayout.HorizontalScope())
                {
                    if (GUILayout.Button("恢复默认设置", GUILayout.Height(26f)))
                    {
                        MaskPainterSettings.ResetOtherDefaults();
                        _customAutoMinutes = MaskPainterSettings.DefaultAutoSaveMinutes;
                        _status = "已恢复默认设置（撤销 100 步 / 512MB、自动保存 10 分钟、GPU 优先、HUD 开、默认工程格式、锁定场景保存关）。";
                        _statusType = MessageType.Info;
                        RepaintOwner();
                    }
                    GUILayout.FlexibleSpace();
                    if (GUILayout.Button("关闭", GUILayout.Width(80f), GUILayout.Height(26f))) Close();
                }
                EditorGUILayout.Space(8f);
            }
        }

        private static void DrawHeader(string title, string subtitle)
        {
            EditorGUILayout.LabelField(title, EditorStyles.boldLabel);
            EditorGUILayout.LabelField(subtitle, EditorStyles.wordWrappedMiniLabel);
            EditorGUILayout.Space(2f);
        }

        private static void RepaintOwner()
        {
            if (_owner != null) _owner.Repaint();
            var wins = Resources.FindObjectsOfTypeAll<MaskPainterSettingsWindow>();
            if (wins != null) foreach (var w in wins) if (w != null) w.Repaint();
        }
    }
}
