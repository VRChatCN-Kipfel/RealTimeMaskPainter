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
                win.minSize = new Vector2(560f, 620f);
                win.maxSize = new Vector2(760f, 1000f);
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
            float oldLabel = EditorGUIUtility.labelWidth;
            EditorGUIUtility.labelWidth = 176f;
            try
            {
                EditorGUILayout.Space(4f);
                using (var sv = new EditorGUILayout.ScrollViewScope(_scroll))
                {
                    _scroll = sv.scrollPosition;

                    BeginSection("保存与自动保存", "默认保存格式、覆盖确认、自动保存与场景保存快捷键锁定。");
                    int saveFormat = MaskPainterSettings.DefaultSaveFormat;
                    int newSaveFormat = EditorGUILayout.Popup(new GUIContent("默认保存格式", "Ctrl+S 在未保存过/未指定格式时使用；每次询问→弹另存为面板。Ctrl+Alt+S / Ctrl+Shift+S 始终另存为。"), saveFormat, SaveFormatNames);
                    if (newSaveFormat != saveFormat) { MaskPainterSettings.DefaultSaveFormat = newSaveFormat; RepaintOwner(); }
                    bool confirm = EditorGUILayout.Toggle(new GUIContent("覆盖已有文件前确认", "保存/导出覆盖已有文件前弹出确认。"), MaskPainterSettings.ConfirmOverwrite);
                    if (confirm != MaskPainterSettings.ConfirmOverwrite) MaskPainterSettings.ConfirmOverwrite = confirm;
                    Hint("Ctrl+S：已保存→覆盖当前文件；未保存→按默认格式保存/询问。PSD 当前文件只写图层/组/底图/显隐/名称；.mpmask 写完整工程。");

                    EditorGUILayout.Space(6f);
                    EditorGUILayout.LabelField("自动保存", EditorStyles.boldLabel);
                    int curAuto = MaskPainterSettings.AutoSaveMinutes;
                    int presetIdx = Array.IndexOf(AutoPresets, curAuto);
                    if (presetIdx < 0) presetIdx = AutoPresets.Length;
                    int newPreset = EditorGUILayout.Popup(new GUIContent("自动保存间隔", "空闲且存在未保存更改时写入；0=关闭（关窗仍会写一次恢复点）。"), presetIdx, AutoPresetNames);
                    if (newPreset != presetIdx)
                    {
                        if (newPreset == AutoPresets.Length)
                            MaskPainterSettings.AutoSaveMinutes = Mathf.Clamp(_customAutoMinutes, 1, 720);
                        else
                        {
                            MaskPainterSettings.AutoSaveMinutes = AutoPresets[newPreset];
                            if (AutoPresets[newPreset] > 0) _customAutoMinutes = AutoPresets[newPreset];
                        }
                    }
                    if (presetIdx == AutoPresets.Length || newPreset == AutoPresets.Length)
                    {
                        int mins = EditorGUILayout.IntField(new GUIContent("自定义分钟数", "1–720 分钟。"), Mathf.Clamp(_customAutoMinutes, 1, 720));
                        mins = Mathf.Clamp(mins, 1, 720);
                        if (mins != _customAutoMinutes)
                        {
                            _customAutoMinutes = mins;
                            MaskPainterSettings.AutoSaveMinutes = mins;
                        }
                    }
                    Hint(MaskPainterSettings.AutoSaveMinutes > 0
                        ? "空闲时写入，不打断笔画/拖动/变换。当前 .mpmask：原子更新并保留 .bak；PSD/未保存：只写恢复点（不改 PSD）。恢复点位于 MaskPainterProjects/Autosave/，打开插件时在保存区提示恢复/忽略。"
                        : "自动保存已关闭；关窗时若有未保存更改仍会写一次恢复点，避免崩溃/误关丢失。");

                    EditorGUILayout.Space(6f);
                    bool lockOn = EditorGUILayout.Toggle(new GUIContent("锁定场景保存", "插件打开期间禁用 Unity File→Save / Save As 快捷键（Ctrl+S / Ctrl+Shift+S）；File 菜单、其他脚本/自动保存不受影响。关闭窗口或关闭此项后恢复。"), MaskPainterSettings.LockSceneSave);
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
                        EditorGUILayout.HelpBox(MaskSceneSaveLock.StatusMessage, MaskSceneSaveLock.LastLockSucceeded || !MaskPainterSettings.LockSceneSave ? MessageType.Info : MessageType.Warning);
                    Hint("提示：插件窗口内的“保存”/Ctrl+S 始终只保存插件当前文件；本项只影响 Unity 场景保存快捷键。");
                    EndSection();

                    BeginSection("导出与导入", "导出弹窗默认格式、导入复制/去重与 PSD 栅格化提示。");
                    int expFmt = Mathf.Clamp(EditorPrefs.GetInt("MaskPainter.v012.DefaultExportFormat", (int)MaskExportFormat.Png), 0, 3);
                    int newExpFmt = EditorGUILayout.Popup(new GUIContent("导出弹窗默认格式", "“导出…”/另存为弹窗初始选中的格式；仍可在弹窗内切换。"), expFmt, ExportFormatNames);
                    if (newExpFmt != expFmt) EditorPrefs.SetInt("MaskPainter.v012.DefaultExportFormat", newExpFmt);
                    bool copyAssets = EditorGUILayout.Toggle(new GUIContent("导入复制到工程目录", "拖入/添加图片、PSD 时复制到 Assets/MaskPainter/ 下并按内容去重。"), MaskPainterSettings.CopyImportedAssets);
                    if (copyAssets != MaskPainterSettings.CopyImportedAssets) MaskPainterSettings.CopyImportedAssets = copyAssets;
                    bool rasterWarn = EditorGUILayout.Toggle(new GUIContent("导入 PSD 前提示强制栅格化", "导入前提示文字/形状/智能对象/效果等需要强制栅格化的图层数量与详情。"), MaskPainterSettings.ShowRasterWarning);
                    if (rasterWarn != MaskPainterSettings.ShowRasterWarning) MaskPainterSettings.ShowRasterWarning = rasterWarn;
                    Hint("默认目录：工程/PSD → MaskPainterProjects/；图片 → Assets/MaskPainter/Images/；PSD 副本 → Assets/MaskPainter/PSD/；PNG/JPEG → Assets/MaskPainter/Exports/；导出到电脑 → 系统“下载”。");
                    EndSection();

                    BeginSection("性能 / 撤销 / 显示", "撤销预算、GPU 合成优先级与画布右下角资源 HUD。");
                    int undoSteps = EditorGUILayout.IntSlider(new GUIContent("撤销步数（目标）", "默认 100 步；实际还受撤销内存上限约束。"), MaskPainterSettings.UndoSteps, 10, 200);
                    if (undoSteps != MaskPainterSettings.UndoSteps) MaskPainterSettings.UndoSteps = undoSteps;
                    int memMb = EditorGUILayout.IntField(new GUIContent("撤销内存上限（MB）", "默认 512 MB（64–8192）。超过上限时从最旧历史淘汰。"), MaskPainterSettings.UndoMemoryMB);
                    memMb = Mathf.Clamp(memMb, 64, 8192);
                    if (memMb != MaskPainterSettings.UndoMemoryMB) MaskPainterSettings.UndoMemoryMB = memMb;
                    Hint("撤销占用 ≥80% 时按钮下方黄色警告、≥95% 红色警告；超预算自动淘汰最旧历史。");
                    int gpu = EditorGUILayout.Popup(new GUIContent("计算加速优先级", "GPU 优先（默认）/自动/CPU 优先。影响图层合成与自由变换重采样；画笔/选区/魔棒/PSD 解析烘焙始终走 CPU 参考实现。"), MaskPainterSettings.GpuPriority, GpuNames);
                    if (gpu != MaskPainterSettings.GpuPriority)
                    {
                        MaskPainterSettings.GpuPriority = gpu;
                        RepaintOwner();
                    }
                    Hint("GPU 优先：画布/实时预览、导出、PSD 合并图与变换重采样走 GPU；不支持的模式或异常自动回退 CPU。自动：按图层数/像素量选择。含剪贴蒙版的合成 v0.12.13 统一走 CPU 参考实现（保证逐像素正确）。");
                    bool hud = EditorGUILayout.Toggle(new GUIContent("显示画布右下角资源 HUD", "显示 CPU / 内存 / GPU / 显存占用（拿不到的指标显示 —）。"), MaskPainterSettings.ShowHud);
                    if (hud != MaskPainterSettings.ShowHud)
                    {
                        MaskPainterSettings.ShowHud = hud;
                        RepaintOwner();
                    }
                    EndSection();

                    BeginSection("视图与变换", "PS 式自由变换、画布外像素与视图导航。");
                    Hint("自由变换（Ctrl+T）：四角/边手柄缩放（Shift 等比）、角外侧旋转（Shift 吸附 15°）、框内移动；Enter 确认 / Esc 取消。");
                    Hint("移动工具（V）：工具选项切换“移动图层”/“移动组”；Shift 拖动约束水平/垂直；Alt+Z 撤销。");
                    Hint("画布外像素像 PS 一样保留（不裁切、不丢失，pasteboard 变暗显示）；导出/实时预览/PSD 合成图按画布裁切，PSD 导出保留层 bounds。");
                    Hint("视图缩放 2%–6400%（滚轮/指针锚点）、空格或中键平移、Ctrl+0 适应、Ctrl+1 100%。");
                    EndSection();

                    EditorGUILayout.Space(8f);
                    if (!string.IsNullOrEmpty(_status)) EditorGUILayout.HelpBox(_status, _statusType);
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
            finally
            {
                EditorGUIUtility.labelWidth = oldLabel;
            }
        }

        private static void BeginSection(string title, string subtitle)
        {
            EditorGUILayout.Space(8f);
            EditorGUILayout.BeginVertical(EditorStyles.helpBox);
            EditorGUILayout.LabelField(title, EditorStyles.boldLabel);
            if (!string.IsNullOrEmpty(subtitle)) EditorGUILayout.LabelField(subtitle, EditorStyles.miniLabel);
            EditorGUILayout.Space(4f);
        }

        private static void EndSection()
        {
            EditorGUILayout.EndVertical();
        }

        private static void Hint(string text)
        {
            EditorGUILayout.LabelField(text, EditorStyles.wordWrappedMiniLabel);
        }

        private static void RepaintOwner()
        {
            if (_owner != null) _owner.Repaint();
            var wins = Resources.FindObjectsOfTypeAll<MaskPainterSettingsWindow>();
            if (wins != null) foreach (var w in wins) if (w != null) w.Repaint();
        }
    }
}
