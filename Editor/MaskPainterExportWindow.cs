using System;
using System.IO;
using UnityEditor;
using UnityEngine;

namespace Yuwanovo.MaskPainter
{
    /// <summary>v0.12.0：导出 / 另存为小弹窗（约 480×600）。</summary>
    public sealed class MaskPainterExportWindow : EditorWindow
    {
        private static RealTimeMaskPainterWindow _owner;
        private bool _saveAs;
        private MaskExportFormat _format = MaskExportFormat.Png;
        private MaskPngContent _pngContent = MaskPngContent.BlackWhiteMask;
        private MaskJpegContent _jpegContent = MaskJpegContent.VisibleComposite;
        private int _jpegQuality = 90;
        private bool _psdEmbedBase = true;
        private bool _psdKeepHidden = true;
        private string _path = "";
        private string _fileName = "";
        private string _message = "";
        private MessageType _messageType = MessageType.None;
        private string _lastExportedPath = "";
        private bool _initialized;
        private Vector2 _scroll;

        private static readonly string[] FormatNames = { "工程 .mpmask", "PSD", "PNG", "JPEG" };
        private static readonly string[] PngNames = { "黑白蒙版（不透明灰度）", "彩色图层（RGBA）", "可见合成（含底图）", "当前图层" };
        private static readonly string[] JpegNames = { "可见合成（含底图，白底）", "彩色图层（白底）", "彩色图层（黑底）", "黑白蒙版" };

        public static void Open(RealTimeMaskPainterWindow owner, bool saveAs)
        {
            _owner = owner;
            var existing = Resources.FindObjectsOfTypeAll<MaskPainterExportWindow>();
            MaskPainterExportWindow win = existing != null && existing.Length > 0 ? existing[0] : null;
            if (win == null)
            {
                win = CreateInstance<MaskPainterExportWindow>();
                win.titleContent = new GUIContent(saveAs ? "另存为" : "导出");
                win.minSize = new Vector2(470f, 600f);
                win.maxSize = new Vector2(560f, 760f);
                win.ShowUtility();
            }
            win.titleContent = new GUIContent(saveAs ? "另存为" : "导出");
            win._saveAs = saveAs;
            win._initialized = false;
            win.InitForMode();
            win.Focus();
        }

        private void OnEnable()
        {
            if (!_initialized) InitForMode();
        }

        private static MaskSaveFormat DefaultSaveFormat()
        {
            int v = MaskPainterSettings.DefaultSaveFormat;
            return v == (int)MaskSaveFormat.Ask ? MaskSaveFormat.Project : (v == (int)MaskSaveFormat.Psd ? MaskSaveFormat.Psd : MaskSaveFormat.Project);
        }

        private void ApplyFormatDefaults(bool updatePath)
        {
            if (_owner == null) return;
            if (updatePath)
            {
                _path = _owner != null ? _owner.ExportDefaultPath(_format) : "";
                _fileName = Path.GetFileName(_path);
            }
        }

        private void InitForMode()
        {
            if (_owner == null) return;
            _initialized = true;
            _message = "";
            _messageType = MessageType.None;
            _lastExportedPath = "";
            _psdEmbedBase = true;
            _psdKeepHidden = true;
            _jpegQuality = 90;
            if (_saveAs)
            {
                MaskSaveFormat sf = DefaultSaveFormat();
                int cur = _owner.CurrentFileFormatForDialog;
                if (cur == 2) sf = MaskSaveFormat.Psd;
                else if (cur == 1) sf = MaskSaveFormat.Project;
                _format = sf == MaskSaveFormat.Psd ? MaskExportFormat.Psd : MaskExportFormat.Project;
            }
            else
            {
                int def = Mathf.Clamp(EditorPrefs.GetInt("MaskPainter.v012.DefaultExportFormat", (int)MaskExportFormat.Png), 0, 3);
                _format = (MaskExportFormat)def;
                if (_format == MaskExportFormat.Project || _format == MaskExportFormat.Psd) _format = MaskExportFormat.Png;
            }
            ApplyFormatDefaults(true);
            string name = MaskPainterSettings.SanitizeFileName(_owner.DocumentDisplayName());
            string ext = ExtensionFor(_format);
            string dir = Path.GetDirectoryName(_path);
            if (string.IsNullOrEmpty(dir) || !Directory.Exists(dir))
            {
                dir = (_format == MaskExportFormat.Project || _format == MaskExportFormat.Psd)
                    ? MaskPainterSettings.ProjectRoot
                    : MaskPainterSettings.ProjectPathToAbsolute(MaskPainterSettings.ExportsDir);
                Directory.CreateDirectory(dir);
            }
            _fileName = name + ext;
            if (!_saveAs && _format == MaskExportFormat.Png && _pngContent != MaskPngContent.BlackWhiteMask)
            {
                // 保持上次内容选择；首次默认黑白蒙版。
            }
            _path = Path.Combine(dir, _fileName);
        }

        private static string ExtensionFor(MaskExportFormat f)
        {
            switch (f)
            {
                case MaskExportFormat.Project: return ".mpmask";
                case MaskExportFormat.Psd: return ".psd";
                case MaskExportFormat.Jpeg: return ".jpg";
                default: return ".png";
            }
        }

        private void OnGUI()
        {
            if (_owner == null)
            {
                EditorGUILayout.HelpBox("主窗口已关闭，请重新打开『实时蒙版绘制』。", MessageType.Warning);
                if (GUILayout.Button("关闭", GUILayout.Height(26f))) Close();
                return;
            }
            using (var sv = new EditorGUILayout.ScrollViewScope(_scroll))
            {
                _scroll = sv.scrollPosition;
                EditorGUILayout.Space(6f);
                EditorGUILayout.LabelField(_saveAs ? "另存为" : "导出", EditorStyles.boldLabel);
                EditorGUILayout.LabelField(_saveAs
                    ? "选择工程/PSD：保存后成为当前文件；选 PNG/JPEG：视为导出，不改当前文件。保存位置与格式可自选。"
                    : "导出副本，不改当前文件与保存路径。导出到电脑默认使用系统“下载”目录。", EditorStyles.wordWrappedMiniLabel);

                EditorGUILayout.Space(4f);
                int fmt = EditorGUILayout.Popup("格式", (int)_format, FormatNames);
                if (fmt != (int)_format)
                {
                    MaskExportFormat old = _format;
                    _format = (MaskExportFormat)fmt;
                    string dir = Path.GetDirectoryName(_path);
                    if (string.IsNullOrEmpty(dir) || !Directory.Exists(dir))
                    {
                        dir = (_format == MaskExportFormat.Project || _format == MaskExportFormat.Psd)
                            ? MaskPainterSettings.ProjectRoot
                            : MaskPainterSettings.ProjectPathToAbsolute(MaskPainterSettings.ExportsDir);
                    }
                    string oldName = string.IsNullOrEmpty(_fileName) ? MaskPainterSettings.SanitizeFileName(_owner.DocumentDisplayName()) : Path.GetFileNameWithoutExtension(_fileName);
                    if (old == MaskExportFormat.Project || old == MaskExportFormat.Psd)
                    {
                        // 从工程/PSD 换到图片时切到图片目录，避免误写工程根目录。
                        if (_format == MaskExportFormat.Png || _format == MaskExportFormat.Jpeg)
                            dir = MaskPainterSettings.ProjectPathToAbsolute(MaskPainterSettings.ExportsDir);
                    }
                    else if (_format == MaskExportFormat.Project || _format == MaskExportFormat.Psd)
                    {
                        dir = MaskPainterSettings.ProjectRoot;
                    }
                    Directory.CreateDirectory(dir);
                    _fileName = oldName + ExtensionFor(_format);
                    _path = Path.Combine(dir, _fileName);
                    _message = "";
                }

                // 各格式选项
                EditorGUILayout.Space(4f);
                if (_format == MaskExportFormat.Project)
                {
                    EditorGUILayout.LabelField("工程 .mpmask", EditorStyles.boldLabel);
                    EditorGUILayout.LabelField("• 完整状态：图层树/像素/底图（内嵌）/选区/当前层/显示/预览/吸管/关联场景贴图 GUID。\n• 默认路径：MaskPainterProjects/；可另存到任意目录。", EditorStyles.wordWrappedMiniLabel);
                }
                else if (_format == MaskExportFormat.Psd)
                {
                    EditorGUILayout.LabelField("PSD", EditorStyles.boldLabel);
                    _psdEmbedBase = EditorGUILayout.Toggle("包含底图（作为带标记的最底层）", _psdEmbedBase);
                    _psdKeepHidden = EditorGUILayout.Toggle("保留隐藏层与分组", _psdKeepHidden);
                    EditorGUILayout.LabelField("• 8-bit RGB；像素层 + 组 + 名称 + 显隐 + 不透明度 + 混合 + alpha；保留层 bounds（画布外像素）。\n• 只含图层/组/底图/显隐/名称，不含选区/当前层等工具状态。\n• 可被 Photoshop 打开，也可被本工具重新分层读取（底图按标记还原）。", EditorStyles.wordWrappedMiniLabel);
                }
                else if (_format == MaskExportFormat.Png)
                {
                    EditorGUILayout.LabelField("PNG", EditorStyles.boldLabel);
                    _pngContent = (MaskPngContent)EditorGUILayout.Popup("内容", (int)_pngContent, PngNames);
                    if (_pngContent == MaskPngContent.VisibleComposite)
                        EditorGUILayout.LabelField("含底图 + 可见图层 + 混合/不透明度；画布外像素按画布裁切；保留 alpha。", EditorStyles.wordWrappedMiniLabel);
                    else if (_pngContent == MaskPngContent.CurrentLayer)
                        EditorGUILayout.LabelField("当前活动图层（画布裁切）；透明处保留 alpha。", EditorStyles.wordWrappedMiniLabel);
                    else if (_pngContent == MaskPngContent.ColorLayers)
                        EditorGUILayout.LabelField("所有可见图层合成（不含底图），透明处保留 alpha；画布外裁切。", EditorStyles.wordWrappedMiniLabel);
                    else
                        EditorGUILayout.LabelField("所有可见图层叠黑底取亮度，不透明灰度；画布外裁切。", EditorStyles.wordWrappedMiniLabel);
                }
                else
                {
                    EditorGUILayout.LabelField("JPEG", EditorStyles.boldLabel);
                    _jpegContent = (MaskJpegContent)EditorGUILayout.Popup("内容", (int)_jpegContent, JpegNames);
                    _jpegQuality = Mathf.Clamp(EditorGUILayout.IntSlider("质量（1–100）", _jpegQuality, 1, 100), 1, 100);
                    EditorGUILayout.LabelField("JPEG 无 alpha：自动铺白底/黑底；黑白蒙版不透明；画布外裁切。", EditorStyles.wordWrappedMiniLabel);
                }

                EditorGUILayout.Space(8f);
                EditorGUILayout.LabelField("保存位置", EditorStyles.boldLabel);
                using (new EditorGUILayout.HorizontalScope())
                {
                    string newName = EditorGUILayout.TextField("文件名", _fileName);
                    if (newName != _fileName)
                    {
                        _fileName = newName;
                        string dir = Path.GetDirectoryName(_path);
                        _path = Path.Combine(string.IsNullOrEmpty(dir) ? MaskPainterSettings.ProjectRoot : dir, _fileName);
                    }
                }
                using (new EditorGUILayout.HorizontalScope())
                {
                    _path = EditorGUILayout.TextField("路径", _path);
                    if (GUILayout.Button("浏览…", GUILayout.Width(54f)))
                    {
                        string dir = Path.GetDirectoryName(_path);
                        if (string.IsNullOrEmpty(dir) || !Directory.Exists(dir)) dir = MaskPainterSettings.ProjectRoot;
                        Directory.CreateDirectory(dir);
                        string chosen = EditorUtility.SaveFilePanel(_saveAs ? "另存为" : "导出", dir,
                            string.IsNullOrEmpty(_fileName) ? MaskPainterSettings.SanitizeFileName(_owner.DocumentDisplayName()) : _fileName,
                            ExtensionFor(_format).TrimStart('.'));
                        if (!string.IsNullOrEmpty(chosen))
                        {
                            _path = chosen;
                            _fileName = Path.GetFileName(chosen);
                        }
                    }
                }
                EditorGUILayout.LabelField("默认目录：工程/PSD → MaskPainterProjects/；PNG/JPEG → Assets/MaskPainter/Exports/；记住上次目录。", EditorStyles.wordWrappedMiniLabel);

                EditorGUILayout.Space(8f);
                using (new EditorGUILayout.HorizontalScope())
                {
                    if (GUILayout.Button(_saveAs ? "另存为" : "导出", GUILayout.Height(32f)))
                    {
                        DoExport(false);
                    }
                    if (GUILayout.Button(new GUIContent("导出到电脑…", "用系统保存对话框，默认系统“下载”目录，可任选目录"), GUILayout.Height(32f)))
                    {
                        DoExport(true);
                    }
                    if (GUILayout.Button("取消", GUILayout.Width(64f), GUILayout.Height(32f))) Close();
                }
                EditorGUILayout.LabelField("Ctrl+S 直接覆盖当前文件；Ctrl+Alt+S / Ctrl+Shift+S 打开本面板（另存为）。", EditorStyles.wordWrappedMiniLabel);

                if (!string.IsNullOrEmpty(_message))
                {
                    EditorGUILayout.Space(6f);
                    EditorGUILayout.HelpBox(_message, _messageType);
                    if (_messageType == MessageType.Info && !string.IsNullOrEmpty(_lastExportedPath) && File.Exists(_lastExportedPath))
                    {
                        using (new EditorGUILayout.HorizontalScope())
                        {
                            GUILayout.FlexibleSpace();
                            if (GUILayout.Button("打开所在文件夹", GUILayout.Width(120f), GUILayout.Height(24f)))
                                EditorUtility.RevealInFinder(_lastExportedPath);
                        }
                    }
                }
                EditorGUILayout.Space(8f);
            }
        }

        private void DoExport(bool toComputer)
        {
            if (_owner == null) return;
            _message = "";
            _messageType = MessageType.None;
            _lastExportedPath = "";
            if (string.IsNullOrEmpty(_path))
            {
                _message = "请填写导出路径。";
                _messageType = MessageType.Warning;
                return;
            }
            string path = _path.Trim();
            if (!Path.IsPathRooted(path))
            {
                // 允许用户输入项目相对路径；默认已在绝对路径。
                path = MaskPainterSettings.ProjectPathToAbsolute(path);
            }
            if (toComputer)
            {
                string ext = ExtensionFor(_format).TrimStart('.');
                string dir = MaskPainterSettings.LastComputerExportDir;
                if (string.IsNullOrEmpty(dir) || !Directory.Exists(dir)) dir = MaskPainterSettings.DownloadsDir;
                Directory.CreateDirectory(dir);
                string baseName = string.IsNullOrEmpty(_fileName) ? MaskPainterSettings.SanitizeFileName(_owner.DocumentDisplayName()) : Path.GetFileNameWithoutExtension(_fileName);
                string chosen = EditorUtility.SaveFilePanel("导出到电脑", dir, baseName, ext);
                if (string.IsNullOrEmpty(chosen)) return;
                path = chosen;
                MaskPainterSettings.LastComputerExportDir = Path.GetDirectoryName(chosen);
            }
            string abs = Path.GetFullPath(path);
            string extWanted = ExtensionFor(_format);
            if (!abs.EndsWith(extWanted, StringComparison.OrdinalIgnoreCase) &&
                !(_format == MaskExportFormat.Jpeg && (abs.EndsWith(".jpeg", StringComparison.OrdinalIgnoreCase) || abs.EndsWith(".jpg", StringComparison.OrdinalIgnoreCase))) &&
                !(_format == MaskExportFormat.Png && abs.EndsWith(".png", StringComparison.OrdinalIgnoreCase)))
            {
                abs += extWanted;
            }
            var req = new MaskExportRequest
            {
                Format = _format,
                PngContent = _pngContent,
                JpegContent = _jpegContent,
                JpegQuality = _jpegQuality,
                IncludeBase = true,
                IncludeHiddenLayers = _psdKeepHidden,
                PngEmbedBase = true,
                PsdEmbedBase = _psdEmbedBase,
                PsdKeepHiddenAndGroups = _psdKeepHidden,
                Path = abs,
                AsSaveAs = _saveAs && (_format == MaskExportFormat.Project || _format == MaskExportFormat.Psd),
                SkipOverwriteConfirm = toComputer
            };
            // 导出到电脑时，如果保存格式为工程/PSD，是否成为当前文件取决于是否另存为模式；否则只导出副本。
            if (toComputer) req.AsSaveAs = _saveAs && (_format == MaskExportFormat.Project || _format == MaskExportFormat.Psd);
            string msg;
            MaskExportResult result = _owner.ExportWithRequest(req, out msg);
            if (result == MaskExportResult.Success)
            {
                _message = "✓ " + msg;
                _messageType = MessageType.Info;
                _lastExportedPath = abs;
                EditorPrefs.SetInt("MaskPainter.v012.DefaultExportFormat", (int)_format);
                if (_format == MaskExportFormat.Project || _format == MaskExportFormat.Psd) MaskPainterSettings.LastProjectDir = Path.GetDirectoryName(abs);
                else MaskPainterSettings.LastExportDir = Path.GetDirectoryName(abs);
                _owner.Repaint();
            }
            else if (result == MaskExportResult.Cancelled)
            {
                _message = "已取消。";
                _messageType = MessageType.Warning;
            }
            else
            {
                _message = string.IsNullOrEmpty(msg) ? "导出失败。" : msg;
                _messageType = MessageType.Error;
            }
        }
    }
}
