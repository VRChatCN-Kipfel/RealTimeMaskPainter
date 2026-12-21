using System;
using System.Collections;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.IO.Compression;
using System.Security.Cryptography;
using System.Text;
using UnityEditor;
using UnityEngine;

namespace Yuwanovo.MaskPainter
{
    // v0.12.0：工程 .mpmask 保存/打开、保存/另存/导出、自动保存/恢复、内联保存反馈。
    public sealed partial class RealTimeMaskPainterWindow
    {
        private const string ProjectMagic = "MPK1";
        private const string AppVersionLabel = "0.12.13";

        [Serializable]
        private sealed class ProjectLayerRec
        {
            public int id;
            public string name = "";
            public bool isGroup;
            public bool visible = true;
            public bool expanded = true;
            public int opacity = 255;
            // v0.12.8：图层填充（0..255）；旧工程无此字段时按 255（满填充）读取
            public int fill = 255;
            public string blend = "norm";
            public int x;
            public int y;
            public int w;
            public int h;
            public int depth;
            public bool pixels;
            // v0.12.3：默认底图层（所选贴图/图片作为图层内容）
            public bool isBaseLayer;
            // v0.12.13：向下剪贴（旧工程缺省 false）
            public bool clipping;
        }

        [Serializable]
        private sealed class ProjectManifest
        {
            public string app = "RealTimeMaskPainter";
            public int format = 1;
            public string appVersion = AppVersionLabel;
            public int canvasW;
            public int canvasH;
            public bool hasBase = true;
            public string baseMode = "embedded";
            public string baseName = "";
            // v0.12.3：底图已作为默认图层内容（不再有独立底图段；旧版本忽略此字段并按 hasBase=false 处理）
            public bool baseIsLayer;
            public string targetGuid = "";
            public string targetPath = "";
            public int activeId;
            public int selectedId;
            public int anchorId;
            public int nextNodeId = 1;
            public int nextLayerNumber = 1;
            public int nextGroupNumber = 1;
            public int nextGradientNumber = 1;
            public bool hasSelection;
            public long selectionCount;
            public int displayMode;
            public float overlayOpacity = 0.5f;
            public bool showUvWireframe = true;
            public bool realtimeEnabled = true;
            public int realtimeMode;
            public int eyedropperSource;
            public int eyedropperSampleIndex;
            public string currentFormat = "";
            public string sourcePath = "";
            public string savedAtUtc = "";
            public bool isAutosave;
            // v0.12.8：图层填充字段版本（>=1 才读取 rec.fill；旧文件默认 0 → 255）
            public int layerFillVersion;
            // v0.12.13：剪贴标记字段版本（>=1 才读取 rec.clipping）
            public int layerClipVersion;
            public string baseNameForRecovery = "";
            public List<ProjectLayerRec> layers = new List<ProjectLayerRec>();
        }

        private sealed class RecoveryInfo
        {
            public string path;
            public string displayName;
            public string sourcePath;
            public string savedAtText;
            public DateTime savedAtLocal;
            public bool isAutosave;
        }

        private string _currentFilePath = "";
        private int _currentFileFormat; // 0=未保存 1=.mpmask 2=.psd
        private double _lastSavedAtTime = -1;
        private string _lastSavedAtText = "";
        private string _saveFeedback = "";
        private MessageType _saveFeedbackType = MessageType.None;
        private string _autoSaveText = "";
        private double _lastAutoSaveTime = -1;
        private double _nextAutoSaveCheck;
        private string _currentRecoveryPath = "";
        private readonly List<RecoveryInfo> _recoveries = new List<RecoveryInfo>();
        private readonly HashSet<string> _ignoredRecoveries = new HashSet<string>();
        private bool _suppressRecoveryOnDisable;
        private bool _isSaving;
        private int _exportFormatDefault = (int)MaskExportFormat.Png;
        private bool _transformActive; // 变换工具在 Transform 分部实现；这里声明供自动保存/工程逻辑判断

        // ------------------------------------------------------------
        // 小工具
        // ------------------------------------------------------------

        private static string NowTimeText()
        {
            return DateTime.Now.ToString("HH:mm:ss", CultureInfo.InvariantCulture);
        }

        private static string NowDateTimeText()
        {
            return DateTime.Now.ToString("yyyy-MM-dd HH:mm", CultureInfo.InvariantCulture);
        }

        private static string ShortHash(string text)
        {
            try
            {
                using (var sha = SHA1.Create())
                {
                    byte[] h = sha.ComputeHash(Encoding.UTF8.GetBytes(text ?? ""));
                    var sb = new StringBuilder();
                    for (int i = 0; i < 6 && i < h.Length; i++) sb.Append(h[i].ToString("x2"));
                    return sb.ToString();
                }
            }
            catch
            {
                return Mathf.Abs((text ?? "").GetHashCode()).ToString("x8");
            }
        }

        private static byte[] Color32ToBytes(Color32[] px)
        {
            if (px == null) return new byte[0];
            var bytes = new byte[px.Length * 4];
            for (int i = 0; i < px.Length; i++)
            {
                int o = i * 4;
                bytes[o] = px[i].r;
                bytes[o + 1] = px[i].g;
                bytes[o + 2] = px[i].b;
                bytes[o + 3] = px[i].a;
            }
            return bytes;
        }

        private static Color32[] BytesToColor32(byte[] bytes, int count)
        {
            var px = new Color32[count];
            if (bytes == null) return px;
            int n = Mathf.Min(count, bytes.Length / 4);
            for (int i = 0; i < n; i++)
            {
                int o = i * 4;
                px[i] = new Color32(bytes[o], bytes[o + 1], bytes[o + 2], bytes[o + 3]);
            }
            return px;
        }

        private static byte[] CompressSegment(byte[] raw)
        {
            if (raw == null || raw.Length == 0) return new byte[0];
            try
            {
                using (var ms = new MemoryStream())
                {
                    using (var ds = new DeflateStream(ms, System.IO.Compression.CompressionLevel.Optimal, true))
                    {
                        ds.Write(raw, 0, raw.Length);
                    }
                    return ms.ToArray();
                }
            }
            catch
            {
                return raw; // 调用方根据长度判断是否压缩成功；压缩失败时上层会写 raw 标记
            }
        }

        private static byte[] DecompressSegment(byte[] data, int rawLength)
        {
            if (data == null || data.Length == 0) return new byte[rawLength];
            using (var ms = new MemoryStream(data))
            using (var ds = new DeflateStream(ms, CompressionMode.Decompress))
            using (var outMs = new MemoryStream(rawLength))
            {
                var buf = new byte[81920];
                int read;
                while ((read = ds.Read(buf, 0, buf.Length)) > 0) outMs.Write(buf, 0, read);
                return outMs.ToArray();
            }
        }

        private static void WriteSeg(Stream s, byte[] raw)
        {
            if (raw == null) raw = new byte[0];
            byte[] comp = CompressSegment(raw);
            bool useComp = comp != null && comp.Length > 0 && comp.Length < raw.Length;
            byte[] payload = useComp ? comp : raw;
            s.WriteByte((byte)(useComp ? 1 : 0));
            WriteInt32(s, raw.Length);
            WriteInt32(s, payload.Length);
            if (payload.Length > 0) s.Write(payload, 0, payload.Length);
        }

        private static byte[] ReadSeg(Stream s)
        {
            int flag = s.ReadByte();
            if (flag < 0) throw new EndOfStreamException("工程文件分段不完整");
            int rawLen = ReadInt32(s);
            int dataLen = ReadInt32(s);
            if (rawLen < 0 || rawLen > 1024 * 1024 * 1024 || dataLen < 0 || dataLen > 1024 * 1024 * 1024) throw new InvalidDataException("工程文件分段长度异常");
            var data = new byte[dataLen];
            int got = 0;
            while (got < dataLen)
            {
                int r = s.Read(data, got, dataLen - got);
                if (r <= 0) throw new EndOfStreamException("工程文件像素数据不完整");
                got += r;
            }
            if (flag == 0) return data;
            return DecompressSegment(data, rawLen);
        }

        private static void WriteInt32(Stream s, int v)
        {
            s.WriteByte((byte)(v & 0xFF));
            s.WriteByte((byte)((v >> 8) & 0xFF));
            s.WriteByte((byte)((v >> 16) & 0xFF));
            s.WriteByte((byte)((v >> 24) & 0xFF));
        }

        private static int ReadInt32(Stream s)
        {
            int b0 = s.ReadByte(); int b1 = s.ReadByte(); int b2 = s.ReadByte(); int b3 = s.ReadByte();
            if (b0 < 0 || b1 < 0 || b2 < 0 || b3 < 0) throw new EndOfStreamException("工程文件不完整");
            return b0 | (b1 << 8) | (b2 << 16) | (b3 << 24);
        }

        private static void AtomicWriteAllBytes(string path, byte[] data)
        {
            string dir = Path.GetDirectoryName(path);
            if (!string.IsNullOrEmpty(dir)) Directory.CreateDirectory(dir);
            string tmp = path + ".tmp_" + Guid.NewGuid().ToString("N").Substring(0, 8);
            File.WriteAllBytes(tmp, data);
            if (File.Exists(path))
            {
                if (File.Exists(path + ".bak")) File.Delete(path + ".bak");
                File.Move(path, path + ".bak");
            }
            File.Move(tmp, path);
            try { if (File.Exists(path + ".bak") && new FileInfo(path + ".bak").Length == 0) File.Delete(path + ".bak"); } catch { }
        }

        private static string GetProjectRelativeOrAbsolute(string path)
        {
            return MaskPainterSettings.ToProjectRelativeIfInside(path);
        }

        private void RefreshAssetDatabaseIfInsideProject(string path)
        {
            string rel = MaskPainterSettings.ToProjectRelativeIfInside(path);
            if (!string.IsNullOrEmpty(rel) && (rel.StartsWith("Assets/", StringComparison.OrdinalIgnoreCase) || rel.StartsWith("Assets\\", StringComparison.OrdinalIgnoreCase)))
            {
                AssetDatabase.Refresh();
            }
        }

        private void SetSaveFeedback(string text, MessageType type)
        {
            _saveFeedback = text ?? "";
            _saveFeedbackType = type;
            if (!string.IsNullOrEmpty(text)) SetStatus(text, type);
            Repaint();
        }

        private bool IsDocDirtyForSave()
        {
            return _dirty;
        }

        private void ResetFileSaveState()
        {
            _currentFilePath = "";
            _currentFileFormat = 0;
            _lastSavedAtTime = -1;
            _lastSavedAtText = "";
            _saveFeedback = "";
            _saveFeedbackType = MessageType.None;
            _autoSaveText = "";
            _lastAutoSaveTime = -1;
            _nextAutoSaveCheck = 0;
            _lastSavedPath = "";
            _currentRecoveryPath = "";
        }

        // ------------------------------------------------------------
        // 保存 / 另存 / 打开（菜单与快捷键入口）
        // ------------------------------------------------------------

        [MenuItem("实时蒙版绘制/打开工程 / 导入 PSD…", false, 20)]
        private static void MenuOpenProject()
        {
            RealTimeMaskPainterWindow w = GetOrOpenWindow();
            if (w != null) w.OpenProjectDialog();
        }

        [MenuItem("实时蒙版绘制/保存工程", false, 21)]
        private static void MenuSaveProject()
        {
            RealTimeMaskPainterWindow w = GetOrOpenWindow();
            if (w != null) w.SaveCurrent();
        }

        [MenuItem("实时蒙版绘制/另存为…", false, 22)]
        private static void MenuSaveAs()
        {
            RealTimeMaskPainterWindow w = GetOrOpenWindow();
            if (w != null) w.OpenSaveAsDialog();
        }

        [MenuItem("实时蒙版绘制/导出…", false, 23)]
        private static void MenuExport()
        {
            RealTimeMaskPainterWindow w = GetOrOpenWindow();
            if (w != null) w.OpenExportDialog(false);
        }

        [MenuItem("实时蒙版绘制/设置…", false, 30)]
        private static void MenuSettings()
        {
            RealTimeMaskPainterWindow w = GetOrOpenWindow();
            if (w != null) w.OpenSettingsDialog();
        }

        [MenuItem("实时蒙版绘制/新建空白文档（1024×1024）", false, 12)]
        private static void MenuNewBlank()
        {
            RealTimeMaskPainterWindow w = GetOrOpenWindow();
            if (w != null) w.NewBlankDocument(1024, 1024);
        }

        private static RealTimeMaskPainterWindow GetOrOpenWindow()
        {
            var existing = Resources.FindObjectsOfTypeAll<RealTimeMaskPainterWindow>();
            for (int i = 0; i < existing.Length; i++) if (existing[i] != null) return existing[i];
            Open();
            existing = Resources.FindObjectsOfTypeAll<RealTimeMaskPainterWindow>();
            return existing.Length > 0 ? existing[0] : null;
        }

        private bool ConfirmSaveBeforeLeave(string action)
        {
            if (!_dirty || !HasValidMaskData()) return true;
            int r = EditorUtility.DisplayDialogComplex(action,
                "「" + DocumentDisplayName() + "」有未保存更改。\n\n保存：写入当前文件（未保存过则弹出保存面板/另存为）；不保存：丢弃本次更改；取消：留在当前文档。",
                "保存", "不保存", "取消");
            if (r == 0) return SaveCurrent();
            if (r == 1) return true;
            return false;
        }

        private void OpenProjectDialog()
        {
            string dir = MaskPainterSettings.LastProjectDir;
            if (string.IsNullOrEmpty(dir) || !Directory.Exists(dir)) dir = MaskPainterSettings.ProjectRoot;
            Directory.CreateDirectory(dir);
            string path = EditorUtility.OpenFilePanelWithFilters("打开工程 / 导入 PSD", dir,
                new[] { "工程 / PSD（.mpmask / .psd / .psb）", "mpmask,psd,psb", "蒙版工程（.mpmask）", "mpmask", "PSD 分层导入（.psd / .psb）", "psd,psb" });
            if (string.IsNullOrEmpty(path)) return;
            MaskPainterSettings.LastProjectDir = Path.GetDirectoryName(path);
            OpenOrImportSelectedFile(path);
        }

        /// <summary>
        /// v0.12.11：“打开…/Ctrl+O”选择的文件按类型分流：
        /// .psd/.psb（扩展名或 8BPS 文件头）→ PSD 分层导入（不依赖预选底图；由 PSD 导入确认窗按当前/新文档准备画布与底图）；
        /// 其它 → .mpmask 工程读取（保存前确认；失败保留具体原因，不再把 PSD 误报为“打开工程失败”）。
        /// </summary>
        private void OpenOrImportSelectedFile(string path)
        {
            if (string.IsNullOrEmpty(path)) return;
            bool isMpmask = MaskImageIo.ExtensionOf(path) == ".mpmask";
            bool isPsd = !isMpmask && MaskImageIo.IsPsdPath(path);
            if (!isMpmask && !isPsd)
            {
                try
                {
                    using (var fs = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.ReadWrite))
                    {
                        byte[] head = new byte[4];
                        if (fs.Read(head, 0, 4) == 4 && head[0] == (byte)'8' && head[1] == (byte)'B' && head[2] == (byte)'P' && head[3] == (byte)'S') isPsd = true;
                    }
                }
                catch { }
            }
            if (isPsd)
            {
                ImportPsdFromFile(path);
                return;
            }
            if (!ConfirmSaveBeforeLeave("打开工程")) return;
            _saveFeedback = "";
            _saveFeedbackType = MessageType.None;
            if (!LoadProjectFile(path, false))
            {
                string detail = _saveFeedback;
                SetSaveFeedback("打开工程失败：" + path + (string.IsNullOrEmpty(detail) ? "" : "（" + detail + "）"), MessageType.Error);
            }
        }

        private void NewBlankDocument(int width, int height)
        {
            if (!ConfirmSaveBeforeLeave("新建空白文档")) return;
            width = Mathf.Clamp(width, 32, MaxMaskSize);
            height = Mathf.Clamp(height, 32, MaxMaskSize);
            _suppressRecoveryOnDisable = true;
            try
            {
                ClearMask();
                _maskW = width;
                _maskH = height;
                _targetTexture = null;
                _baseSource = BaseSourceKind.None;
                _basePixels = new Color32[width * height];
                _docName = "未命名";
                _docKey = "untitled:" + (++_docSerial);
                _currentFilePath = "";
                _currentFileFormat = 0;
                InvalidatePreviewBBox();
                InitializeLayersForNewMask();
                _dirty = true;
                _lastSavedAtTime = -1;
                _lastSavedAtText = "";
                _autoSaveText = "";
                _lastAutoSaveTime = EditorApplication.timeSinceStartup;
                _nextAutoSaveCheck = 0;
                _saveFeedback = "";
                UpdateMaskPreview();
                SetStatus("已新建空白文档 " + width + "×" + height + "（透明底图；可拖入图片/PSD 或直接绘制）。", MessageType.Info);
                Repaint();
            }
            finally
            {
                _suppressRecoveryOnDisable = false;
            }
        }

        /// <summary>Ctrl+S / 实体保存按钮：已有当前文件直接覆盖；否则按默认保存格式弹保存面板或另存为面板。</summary>
        private bool SaveCurrent()
        {
            if (!HasValidMaskData())
            {
                SetSaveFeedback("当前没有可保存的文档。", MessageType.Warning);
                return false;
            }
            if (_isSaving) return false;
            if (!EnsureTransformCommittedForIO()) return false;
            _isSaving = true;
            try
            {
                if (_currentFileFormat == 1 && !string.IsNullOrEmpty(_currentFilePath))
                {
                    return WriteProjectFile(_currentFilePath, true, false);
                }
                if (_currentFileFormat == 2 && !string.IsNullOrEmpty(_currentFilePath))
                {
                    return SavePsdFile(_currentFilePath, true);
                }
                int def = MaskPainterSettings.DefaultSaveFormat;
                if (def == (int)MaskSaveFormat.Ask)
                {
                    OpenSaveAsDialog();
                    return false; // 对话框内完成后自行处理
                }
                MaskSaveFormat fmt = def == (int)MaskSaveFormat.Psd ? MaskSaveFormat.Psd : MaskSaveFormat.Project;
                string defaultPath = MaskPainterSettings.DefaultPathForFormat(fmt, DocumentDisplayName(), _currentFilePath);
                string dir = Path.GetDirectoryName(defaultPath);
                if (string.IsNullOrEmpty(dir)) dir = MaskPainterSettings.ProjectRoot;
                Directory.CreateDirectory(dir);
                string ext = fmt == MaskSaveFormat.Psd ? "psd" : "mpmask";
                string chosen = EditorUtility.SaveFilePanel(fmt == MaskSaveFormat.Psd ? "保存 PSD" : "保存工程 (.mpmask)", dir,
                    MaskPainterSettings.SanitizeFileName(DocumentDisplayName()), ext);
                if (string.IsNullOrEmpty(chosen)) return false;
                if (fmt == MaskSaveFormat.Psd)
                {
                    if (!chosen.EndsWith(".psd", StringComparison.OrdinalIgnoreCase)) chosen += ".psd";
                    MaskPainterSettings.LastProjectDir = Path.GetDirectoryName(chosen);
                    return SavePsdFile(chosen, true);
                }
                if (!chosen.EndsWith(".mpmask", StringComparison.OrdinalIgnoreCase)) chosen += ".mpmask";
                MaskPainterSettings.LastProjectDir = Path.GetDirectoryName(chosen);
                return WriteProjectFile(chosen, true, false);
            }
            finally
            {
                _isSaving = false;
            }
        }

        private void OpenSaveAsDialog()
        {
            if (!HasValidMaskData())
            {
                SetStatus("当前没有可另存的文档。", MessageType.Warning);
                return;
            }
            if (!EnsureTransformCommittedForIO()) return;
            OpenExportDialog(true);
        }

        private void OpenExportDialog(bool saveAs)
        {
            if (!HasValidMaskData())
            {
                SetStatus("当前没有可导出的文档。", MessageType.Warning);
                return;
            }
            if (!EnsureTransformCommittedForIO()) return;
            MaskPainterExportWindow.Open(this, saveAs);
        }

        private void OpenSettingsDialog()
        {
            MaskPainterSettingsWindow.Open(this);
        }

        // ------------------------------------------------------------
        // .mpmask 写入 / 读取
        // ------------------------------------------------------------

        private void CollectLayerRecs(List<MaskLayerNode> nodes, int depth, List<ProjectLayerRec> recs)
        {
            if (nodes == null) return;
            for (int i = 0; i < nodes.Count; i++)
            {
                MaskLayerNode n = nodes[i];
                if (n == null) continue;
                recs.Add(new ProjectLayerRec
                {
                    id = n.id,
                    name = n.name ?? "",
                    isGroup = n.isGroup,
                    visible = n.visible,
                    expanded = n.expanded,
                    opacity = n.isGroup ? 255 : Mathf.Clamp(n.opacity, 0, 255),
                    fill = n.isGroup ? 255 : Mathf.Clamp(n.fill, 0, 255),
                    blend = n.isGroup ? MaskBlend.Normal : MaskBlend.NormalizeKey(n.blendMode),
                    x = n.isGroup ? 0 : n.x,
                    y = n.isGroup ? 0 : n.y,
                    w = n.isGroup ? 0 : n.w,
                    h = n.isGroup ? 0 : n.h,
                    depth = depth,
                    pixels = !n.isGroup && HasLayerPixels(n),
                    isBaseLayer = !n.isGroup && n.isBaseLayer,
                    clipping = !n.isGroup && n.clipping
                });
                if (n.isGroup && n.children != null) CollectLayerRecs(n.children, depth + 1, recs);
            }
        }

        private void CollectPixelLayersPreorder(List<MaskLayerNode> nodes, List<MaskLayerNode> leaves)
        {
            if (nodes == null) return;
            for (int i = 0; i < nodes.Count; i++)
            {
                MaskLayerNode n = nodes[i];
                if (n == null) continue;
                if (n.isGroup)
                {
                    if (n.children != null) CollectPixelLayersPreorder(n.children, leaves);
                }
                else if (HasLayerPixels(n))
                {
                    leaves.Add(n);
                }
            }
        }

        private ProjectManifest BuildProjectManifest(bool isAutosave, string sourcePath, string currentFormat)
        {
            var m = new ProjectManifest();
            m.appVersion = AppVersionLabel;
            m.layerFillVersion = 1;
            m.layerClipVersion = 1;
            m.canvasW = _maskW;
            m.canvasH = _maskH;
            m.hasBase = _basePixels != null && _basePixels.Length == _maskW * _maskH;
            // v0.12.3：底图作为默认图层内容时不写独立底图段（底图就在图层里）。
            if (_baseIsLayer)
            {
                m.hasBase = false;
                m.baseIsLayer = true;
            }
            m.baseMode = m.hasBase ? "embedded" : "none";
            m.baseName = DocumentDisplayName();
            m.baseNameForRecovery = m.baseName;
            if (_targetTexture != null)
            {
                string tp = AssetDatabase.GetAssetPath(_targetTexture);
                m.targetPath = tp ?? "";
                m.targetGuid = string.IsNullOrEmpty(tp) ? "" : AssetDatabase.AssetPathToGUID(tp);
            }
            m.activeId = _activeLayer != null ? _activeLayer.id : 0;
            m.selectedId = _selectedNode != null ? _selectedNode.id : 0;
            m.anchorId = _selectionAnchor != null ? _selectionAnchor.id : 0;
            m.nextNodeId = _nextNodeId;
            m.nextLayerNumber = _nextLayerNumber;
            m.nextGroupNumber = _nextGroupNumber;
            m.nextGradientNumber = _nextGradientNumber;
            m.hasSelection = _hasSelection && _selection != null && _selection.Length == _maskW * _maskH;
            m.selectionCount = _selectionCount;
            m.displayMode = _displayMode;
            m.overlayOpacity = _overlayOpacity;
            m.showUvWireframe = _showUvWireframe;
            m.realtimeEnabled = _realtimePreviewEnabled;
            m.realtimeMode = _realtimePreviewMode;
            m.eyedropperSource = _eyedropperSource;
            m.eyedropperSampleIndex = _eyedropperSampleIndex;
            m.currentFormat = currentFormat ?? "";
            m.sourcePath = sourcePath ?? "";
            m.savedAtUtc = DateTime.UtcNow.ToString("o", CultureInfo.InvariantCulture);
            m.isAutosave = isAutosave;
            CollectLayerRecs(_layerRoots, 0, m.layers);
            return m;
        }

        private byte[] BuildProjectBytes(bool isAutosave, string sourcePath, string currentFormat, out ProjectManifest manifestOut)
        {
            EnsureBasePixels();
            ProjectManifest m = BuildProjectManifest(isAutosave, sourcePath, currentFormat);
            manifestOut = m;
            var pixelLeaves = new List<MaskLayerNode>();
            CollectPixelLayersPreorder(_layerRoots, pixelLeaves);
            byte[] manifestBytes = Encoding.UTF8.GetBytes(JsonUtility.ToJson(m, false));
            using (var ms = new MemoryStream())
            {
                byte[] magic = Encoding.ASCII.GetBytes(ProjectMagic);
                ms.Write(magic, 0, magic.Length);
                WriteInt32(ms, manifestBytes.Length);
                ms.Write(manifestBytes, 0, manifestBytes.Length);
                // 段顺序：base（可选）→ 有像素的层（先序）→ 选区（可选）
                if (m.hasBase) WriteSeg(ms, Color32ToBytes(_basePixels));
                for (int i = 0; i < pixelLeaves.Count; i++)
                {
                    MaskLayerNode n = pixelLeaves[i];
                    WriteSeg(ms, Color32ToBytes(n.pixels));
                }
                if (m.hasSelection) WriteSeg(ms, _selection);
                // 尾部 SHA256（对当前全部数据）
                byte[] all = ms.ToArray();
                byte[] hash;
                using (var sha = SHA256.Create()) hash = sha.ComputeHash(all);
                using (var final = new MemoryStream())
                {
                    final.Write(all, 0, all.Length);
                    final.Write(hash, 0, hash.Length);
                    return final.ToArray();
                }
            }
        }

        private static bool ReadManifestFromBytes(byte[] fileBytes, out ProjectManifest manifest, out int dataStart)
        {
            manifest = null;
            dataStart = 0;
            try
            {
                if (fileBytes == null || fileBytes.Length < 12) return false;
                if (Encoding.ASCII.GetString(fileBytes, 0, 4) != ProjectMagic) return false;
                int len = fileBytes[4] | (fileBytes[5] << 8) | (fileBytes[6] << 16) | (fileBytes[7] << 24);
                if (len <= 0 || len > fileBytes.Length - 8) return false;
                string json = Encoding.UTF8.GetString(fileBytes, 8, len);
                manifest = JsonUtility.FromJson<ProjectManifest>(json);
                dataStart = 8 + len;
                return manifest != null && manifest.canvasW > 0 && manifest.canvasH > 0;
            }
            catch
            {
                return false;
            }
        }

        private static ProjectManifest ReadManifestOnly(string path, out string error)
        {
            error = "";
            try
            {
                using (var fs = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.ReadWrite))
                {
                    var head = new byte[8];
                    if (fs.Read(head, 0, 8) != 8 || Encoding.ASCII.GetString(head, 0, 4) != ProjectMagic) { error = "不是 .mpmask 文件"; return null; }
                    int len = head[4] | (head[5] << 8) | (head[6] << 16) | (head[7] << 24);
                    if (len <= 0 || len > 32 * 1024 * 1024) { error = "manifest 长度异常"; return null; }
                    var buf = new byte[len];
                    int got = 0;
                    while (got < len) { int r = fs.Read(buf, got, len - got); if (r <= 0) break; got += r; }
                    if (got != len) { error = "manifest 不完整"; return null; }
                    var m = JsonUtility.FromJson<ProjectManifest>(Encoding.UTF8.GetString(buf));
                    if (m == null || m.canvasW <= 0 || m.canvasH <= 0) { error = "manifest 无效"; return null; }
                    return m;
                }
            }
            catch (Exception ex)
            {
                error = ex.Message;
                return null;
            }
        }

        private bool WriteProjectFile(string absolutePath, bool updateCurrentFile, bool isAutosave)
        {
            if (!HasValidMaskData() || string.IsNullOrEmpty(absolutePath)) return false;
            try
            {
                absolutePath = Path.GetFullPath(absolutePath);
                ProjectManifest m;
                string sourcePath = _currentFilePath ?? "";
                string currentFormat = _currentFileFormat == 2 ? "psd" : (_currentFileFormat == 1 ? "project" : "");
                byte[] bytes = BuildProjectBytes(isAutosave, sourcePath, currentFormat, out m);
                AtomicWriteAllBytes(absolutePath, bytes);
                RefreshAssetDatabaseIfInsideProject(absolutePath);
                double now = EditorApplication.timeSinceStartup;
                _lastSavedAtTime = now;
                _lastSavedAtText = NowTimeText();
                _lastAutoSaveTime = now;
                _autoSaveText = isAutosave ? ("自动保存 " + NowTimeText()) : "";
                _saveFeedback = "";
                _saveFeedbackType = MessageType.None;
                if (updateCurrentFile)
                {
                    _currentFilePath = absolutePath;
                    _currentFileFormat = 1;
                    string nm = Path.GetFileNameWithoutExtension(absolutePath);
                    if (!string.IsNullOrEmpty(nm)) _docName = nm;
                    _docKey = "proj:" + absolutePath;
                    _dirty = false;
                    _lastSavedPath = absolutePath;
                    MaskPainterSettings.LastProjectDir = Path.GetDirectoryName(absolutePath);
                    DeleteRecoveryForCurrentDoc();
                    _currentRecoveryPath = "";
                    SetStatus((isAutosave ? "自动保存 " : "已保存 ") + NowTimeText() + " → " + GetProjectRelativeOrAbsolute(absolutePath), MessageType.Info);
                }
                else if (isAutosave)
                {
                    _autoSaveText = "自动保存 " + NowTimeText();
                }
                else
                {
                    SetStatus("已另存工程副本：" + absolutePath, MessageType.Info);
                }
                Repaint();
                return true;
            }
            catch (Exception ex)
            {
                SetSaveFeedback("保存失败：" + ex.Message, MessageType.Error);
                return false;
            }
        }

        private bool LoadProjectFile(string absolutePath, bool isRecovery)
        {
            if (string.IsNullOrEmpty(absolutePath)) return false;
            try
            {
                byte[] fileBytes = File.ReadAllBytes(absolutePath);
                ProjectManifest m;
                int dataStart;
                if (!ReadManifestFromBytes(fileBytes, out m, out dataStart))
                {
                    SetSaveFeedback("打开失败：不是有效的 .mpmask 工程文件。", MessageType.Error);
                    return false;
                }
                // 校验尾部 SHA256（若有）
                if (fileBytes.Length >= 32)
                {
                    try
                    {
                        int payloadLen = fileBytes.Length - 32;
                        using (var sha = SHA256.Create())
                        {
                            byte[] h = sha.ComputeHash(fileBytes, 0, payloadLen);
                            bool ok = true;
                            for (int i = 0; i < 32; i++) if (h[i] != fileBytes[payloadLen + i]) { ok = false; break; }
                            if (!ok) Debug.LogWarning("[MaskPainter] .mpmask SHA256 校验不一致（仍尝试读取）：" + absolutePath);
                        }
                    }
                    catch { }
                }
                int W = Mathf.Clamp(m.canvasW, 1, 16384);
                int H = Mathf.Clamp(m.canvasH, 1, 16384);
                if ((long)W * H > 160000000L) { SetSaveFeedback("打开失败：画布过大。", MessageType.Error); return false; }

                // 读取所有段（先读入原始字节）
                var segs = new List<byte[]>();
                using (var ms = new MemoryStream(fileBytes, dataStart, fileBytes.Length - dataStart - 32, false))
                {
                    int pixelLayerCount = 0;
                    if (m.layers != null) for (int i = 0; i < m.layers.Count; i++) if (m.layers[i] != null && m.layers[i].pixels) pixelLayerCount++;
                    int segCount = (m.hasBase ? 1 : 0) + pixelLayerCount + (m.hasSelection ? 1 : 0);
                    for (int i = 0; i < segCount; i++) segs.Add(ReadSeg(ms));
                }
                int si = 0;
                Color32[] basePixels = null;
                if (m.hasBase)
                {
                    byte[] raw = si < segs.Count ? segs[si++] : null;
                    if (raw == null || raw.Length != W * H * 4) { SetSaveFeedback("打开失败：底图像素数据不完整。", MessageType.Error); return false; }
                    basePixels = BytesToColor32(raw, W * H);
                }
                // 先构建图层树（同时按先序消费像素段）
                var recs = m.layers ?? new List<ProjectLayerRec>();
                var nodes = new List<MaskLayerNode>();
                var roots = new List<MaskLayerNode>();
                var stack = new List<MaskLayerNode>();
                var stackDepth = new List<int>();
                int maxId = 0;
                for (int i = 0; i < recs.Count; i++)
                {
                    ProjectLayerRec r = recs[i];
                    if (r == null) continue;
                    var n = new MaskLayerNode
                    {
                        id = r.id,
                        name = r.name ?? "",
                        isGroup = r.isGroup,
                        visible = r.visible,
                        expanded = r.expanded,
                        opacity = Mathf.Clamp(r.opacity, 0, 255),
                        fill = (!r.isGroup && m.layerFillVersion >= 1) ? Mathf.Clamp(r.fill, 0, 255) : 255,
                        blendMode = r.isGroup ? MaskBlend.Normal : MaskBlend.NormalizeKey(r.blend),
                        thumbnailDirty = true,
                        isBaseLayer = !r.isGroup && r.isBaseLayer,
                        clipping = !r.isGroup && m.layerClipVersion >= 1 && r.clipping
                    };
                    maxId = Math.Max(maxId, n.id);
                    if (n.isGroup)
                    {
                        n.children = new List<MaskLayerNode>();
                    }
                    else
                    {
                        n.x = r.x; n.y = r.y; n.w = Mathf.Max(0, r.w); n.h = Mathf.Max(0, r.h);
                        if (r.pixels)
                        {
                            byte[] raw = si < segs.Count ? segs[si++] : null;
                            if (raw == null || raw.Length != Mathf.Max(0, n.w) * Mathf.Max(0, n.h) * 4)
                            {
                                SetSaveFeedback("打开失败：图层「" + n.name + "」像素数据不完整。", MessageType.Error);
                                return false;
                            }
                            n.pixels = BytesToColor32(raw, n.w * n.h);
                        }
                        else if (n.w <= 0 || n.h <= 0)
                        {
                            n.x = 0; n.y = 0; n.w = W; n.h = H;
                            n.pixels = new Color32[W * H];
                        }
                        else
                        {
                            n.pixels = new Color32[n.w * n.h];
                        }
                    }
                    nodes.Add(n);
                    while (stackDepth.Count > 0 && stackDepth[stackDepth.Count - 1] >= r.depth)
                    {
                        stackDepth.RemoveAt(stackDepth.Count - 1);
                        stack.RemoveAt(stack.Count - 1);
                    }
                    if (stack.Count == 0 || r.depth <= 0)
                    {
                        roots.Add(n);
                        stack.Clear(); stackDepth.Clear();
                    }
                    else
                    {
                        MaskLayerNode parent = stack[stack.Count - 1];
                        if (parent.children == null) parent.children = new List<MaskLayerNode>();
                        parent.children.Add(n);
                    }
                    stack.Add(n);
                    stackDepth.Add(r.depth);
                }
                byte[] selData = m.hasSelection && si < segs.Count ? segs[si++] : null;
                if (roots.Count == 0)
                {
                    var blank = new MaskLayerNode { id = 1, name = "图层 1", visible = true, expanded = true, x = 0, y = 0, w = W, h = H, pixels = new Color32[W * H], thumbnailDirty = true };
                    roots.Add(blank);
                    nodes.Add(blank);
                    maxId = 1;
                }

                // 真正替换当前文档（先清理旧状态）
                _suppressRecoveryOnDisable = true;
                try
                {
                    ClearMask();
                }
                finally
                {
                    _suppressRecoveryOnDisable = false;
                }
                _maskW = W;
                _maskH = H;
                _layerRoots.Clear();
                _layerRoots.AddRange(roots);
                _basePixels = basePixels ?? new Color32[W * H];
                _baseSource = BaseSourceKind.ImportedImage;
                _docName = string.IsNullOrEmpty(m.baseName) ? Path.GetFileNameWithoutExtension(absolutePath) : m.baseName;
                if (isRecovery)
                {
                    _currentFilePath = "";
                    _currentFileFormat = 0;
                    _docKey = "recover:" + absolutePath;
                    _docName = string.IsNullOrEmpty(m.baseNameForRecovery) ? (string.IsNullOrEmpty(m.baseName) ? "恢复文档" : m.baseName) : m.baseNameForRecovery;
                }
                else
                {
                    _currentFilePath = Path.GetFullPath(absolutePath);
                    _currentFileFormat = 1;
                    _docKey = "proj:" + _currentFilePath;
                    string fn = Path.GetFileNameWithoutExtension(absolutePath);
                    if (!string.IsNullOrEmpty(fn)) _docName = fn;
                }
                _nextNodeId = Mathf.Max(m.nextNodeId, maxId + 1);
                _nextLayerNumber = Mathf.Max(1, m.nextLayerNumber);
                _nextGroupNumber = Mathf.Max(1, m.nextGroupNumber);
                _nextGradientNumber = Mathf.Max(1, m.nextGradientNumber);
                _activeLayer = FindNodeById(_layerRoots, m.activeId);
                if (_activeLayer == null || _activeLayer.isGroup) _activeLayer = FirstLeaf(_layerRoots);
                _selectedNodes.Clear();
                MaskLayerNode selNode = FindNodeById(_layerRoots, m.selectedId);
                if (selNode != null) _selectedNodes.Add(selNode);
                if (_activeLayer != null) _selectedNodes.Add(_activeLayer);
                _selectedNode = selNode ?? _activeLayer;
                _selectionAnchor = FindNodeById(_layerRoots, m.anchorId) ?? _selectedNode;
                _selection = selData != null && selData.Length == W * H ? selData : null;
                _hasSelection = _selection != null;
                _selectionCount = _hasSelection ? MaskSelection.CountSelected(_selection) : 0;
                _displayMode = Mathf.Clamp(m.displayMode, 0, 3);
                _overlayOpacity = Mathf.Clamp01(m.overlayOpacity);
                _showUvWireframe = m.showUvWireframe;
                _realtimePreviewEnabled = m.realtimeEnabled;
                _realtimePreviewMode = Mathf.Clamp(m.realtimeMode, 0, 2);
                _eyedropperSource = Mathf.Clamp(m.eyedropperSource, 0, 2);
                _eyedropperSampleIndex = Mathf.Clamp(m.eyedropperSampleIndex, 0, 2);
                ClearUndoRedoHistory();
                _strokeActive = false;
                _panning = false;
                _hasLastUv = false;
                _hoverInCanvas = false;
                _zoom = 1f;
                _pan = Vector2.zero;
                _layerScroll = 0f;
                _renameUndoPushed = false;
                _renameUndoNode = null;
                _dirty = isRecovery;
                _lastSavedPath = isRecovery ? "" : _currentFilePath;
                _lastSavedAtTime = EditorApplication.timeSinceStartup;
                _lastSavedAtText = NowTimeText();
                _autoSaveText = "";
                _lastAutoSaveTime = EditorApplication.timeSinceStartup;
                _nextAutoSaveCheck = 0;
                _saveFeedback = "";
                _saveFeedbackType = MessageType.None;

                // 重新关联场景贴图（仅用于实时预览/UV/扫描；底图以工程内嵌为准）
                _targetTexture = null;
                if (_uvWireframe != null) { DestroyImmediate(_uvWireframe); _uvWireframe = null; }
                string tp = m.targetPath;
                if (!string.IsNullOrEmpty(m.targetGuid))
                {
                    string gp = AssetDatabase.GUIDToAssetPath(m.targetGuid);
                    if (!string.IsNullOrEmpty(gp)) tp = gp;
                }
                if (!string.IsNullOrEmpty(tp))
                {
                    Texture2D tex = AssetDatabase.LoadAssetAtPath<Texture2D>(tp);
                    if (tex != null && tex.width == W && tex.height == H)
                    {
                        _targetTexture = tex;
                        BuildUvWireframe(tex);
                    }
                }
                // v0.12.3：旧工程底图=贴图 → 迁移为默认底图层；新工程恢复 baseIsLayer/底图层标记；独立底图保持。
                FinalizeLoadedBaseAndLayers(m, basePixels);
                int clearedClip = NormalizeClipFlags();
                if (clearedClip > 0)
                {
                    _saveFeedback = "已清理 " + clearedClip + " 个无基底的剪贴标记（最底层不能向下剪贴，已按普通图层显示）。";
                    _saveFeedbackType = MessageType.Warning;
                }
                if (_hasSelection) RebuildSelectionOverlay(true); else DestroySelectionOverlay();
                DestroyAllLayerThumbnails();
                UpdateMaskPreview();
                ApplyRealtimePreviewIfNeeded();
                if (isRecovery)
                {
                    SetSaveFeedback("已恢复自动保存：" + _docName + "（" + NowTimeText() + "；原文件未覆盖，请另存/保存）", MessageType.Info);
                    _dirty = true;
                }
                else
                {
                    SetStatus("已打开工程：" + GetProjectRelativeOrAbsolute(_currentFilePath) + "（画布 " + W + "×" + H + "，图层 " + CountLeafLayers() + "）。", MessageType.Info);
                }
                Repaint();
                return true;
            }
            catch (Exception ex)
            {
                SetSaveFeedback("打开工程失败：" + ex.Message, MessageType.Error);
                return false;
            }
        }

        private static MaskLayerNode FindNodeById(List<MaskLayerNode> nodes, int id)
        {
            if (nodes == null || id <= 0) return null;
            for (int i = 0; i < nodes.Count; i++)
            {
                MaskLayerNode n = nodes[i];
                if (n == null) continue;
                if (n.id == id) return n;
                if (n.isGroup)
                {
                    MaskLayerNode r = FindNodeById(n.children, id);
                    if (r != null) return r;
                }
            }
            return null;
        }

        // ------------------------------------------------------------
        // v0.12.3：加载工程/恢复点后的底图处理
        // - 新格式 baseIsLayer / 图层 isBaseLayer：底图已在图层中，不参与独立底图合成；参考底图按关联贴图重建。
        // - 旧格式（v0.12.2 及更早）底图=关联贴图：自动迁移为默认底图层（复用空层/新增最底），其它图层保留。
        // - 独立底图（设为底图导入图片/PSD 底图/无关联贴图）：保持旧语义（_baseIsLayer=false）。
        // ------------------------------------------------------------

        private void FinalizeLoadedBaseAndLayers(ProjectManifest m, Color32[] basePixels)
        {
            int W = _maskW, H = _maskH;
            bool hadBase = basePixels != null && basePixels.Length == W * H;
            bool baseEmpty = !hadBase || IsPixelArrayTransparent(basePixels);
            Texture2D target = _targetTexture;
            bool flag = m != null && m.baseIsLayer;
            bool legacyTextureDoc = !flag && hadBase && target != null && BaseMatchesTexture(basePixels, target);
            bool noBaseWithTarget = !flag && !hadBase && target != null;
            bool treatAsLayer = flag || legacyTextureDoc || noBaseWithTarget;
            if (treatAsLayer)
            {
                _baseIsLayer = true;
                Color32[] reference = null;
                if (target != null)
                {
                    if (legacyTextureDoc)
                    {
                        reference = basePixels;
                    }
                    else
                    {
                        reference = new Color32[W * H];
                        CopyTexturePixels(target, reference, W, H);
                    }
                    _basePixels = reference;
                    _basePixelsFor = target;
                    _baseSource = BaseSourceKind.TargetTexture;
                }
                else
                {
                    _basePixels = hadBase ? basePixels : new Color32[W * H];
                    _basePixelsFor = null;
                    _baseSource = hadBase ? BaseSourceKind.ImportedImage : BaseSourceKind.None;
                }
                MaskLayerNode baseLayer = FindBaseLayer();
                if (baseLayer == null && reference != null)
                {
                    MaskLayerNode match = FindLayerMatchingReference(reference, W, H);
                    if (match != null)
                    {
                        match.isBaseLayer = true;
                        match.thumbnailDirty = true;
                        baseLayer = match;
                    }
                }
                if (baseLayer == null && hadBase && !baseEmpty)
                {
                    string nm = target != null && !string.IsNullOrEmpty(target.name) ? target.name
                        : (m != null && !string.IsNullOrEmpty(m.baseName) ? m.baseName : "底图");
                    baseLayer = ReuseOrAddBaseLayerForLoaded(basePixels, W, H, nm);
                }
                if (baseLayer != null)
                {
                    if (_activeLayer == null || _activeLayer.isGroup || !ContainsNode(_layerRoots, _activeLayer) || IsLayerEffectivelyEmpty(_activeLayer))
                    {
                        _activeLayer = baseLayer;
                    }
                    bool keepSelection = _selectedNode != null && !_selectedNode.isGroup && ContainsNode(_layerRoots, _selectedNode) &&
                                         _selectedNodes.Contains(_selectedNode) && !IsLayerEffectivelyEmpty(_selectedNode) && _selectedNode != baseLayer;
                    if (!keepSelection || !HasAnyNonEmptyLayerExcept(baseLayer))
                    {
                        SelectOnly(baseLayer);
                    }
                    else if (_activeLayer != null && !_selectedNodes.Contains(_activeLayer))
                    {
                        _selectedNodes.Add(_activeLayer);
                    }
                }
                if (legacyTextureDoc) _dirty = true;
            }
            else
            {
                _baseIsLayer = false;
                _basePixels = hadBase ? basePixels : new Color32[W * H];
                _basePixelsFor = null;
                _baseSource = hadBase ? BaseSourceKind.ImportedImage : BaseSourceKind.None;
            }
        }

        private MaskLayerNode ReuseOrAddBaseLayerForLoaded(Color32[] pixels, int W, int H, string name)
        {
            if (pixels == null || pixels.Length != W * H) return null;
            MaskLayerNode reuse = FindEmptyLayerForBase(null);
            if (reuse != null)
            {
                ApplyLayerAsBaseContent(reuse, pixels, W, H, name, true);
                return reuse;
            }
            return AddBaseLayerNode(name, pixels, W, H, true);
        }

        private MaskLayerNode FindLayerMatchingReference(Color32[] reference, int W, int H)
        {
            if (reference == null || reference.Length != W * H) return null;
            return FindLayerMatchingRecursive(_layerRoots, reference, W, H);
        }

        private static MaskLayerNode FindLayerMatchingRecursive(List<MaskLayerNode> nodes, Color32[] reference, int W, int H)
        {
            if (nodes == null) return null;
            for (int i = nodes.Count - 1; i >= 0; i--)
            {
                MaskLayerNode n = nodes[i];
                if (n == null) continue;
                if (n.isGroup)
                {
                    MaskLayerNode r = FindLayerMatchingRecursive(n.children, reference, W, H);
                    if (r != null) return r;
                }
                else if (n.x == 0 && n.y == 0 && n.w == W && n.h == H && PixelsMatchSample(n.pixels, reference, W, H))
                {
                    return n;
                }
            }
            return null;
        }

        // ------------------------------------------------------------
        // 导出（PNG/JPEG/PSD/工程）
        // ------------------------------------------------------------

        private byte[] EncodePng(Color32[] pixels, int w, int h)
        {
            var tex = new Texture2D(w, h, TextureFormat.RGBA32, false, false);
            try
            {
                tex.SetPixels32(pixels);
                tex.Apply(false);
                return tex.EncodeToPNG();
            }
            finally
            {
                DestroyImmediate(tex);
            }
        }

        private byte[] EncodeJpg(Color32[] pixels, int w, int h, int quality)
        {
            var tex = new Texture2D(w, h, TextureFormat.RGBA32, false, false);
            try
            {
                tex.SetPixels32(pixels);
                tex.Apply(false);
                return tex.EncodeToJPG(Mathf.Clamp(quality, 1, 100));
            }
            finally
            {
                DestroyImmediate(tex);
            }
        }

        /// <summary>导出用的画布像素：当前图层（画布裁切、保持 alpha）。</summary>
        private Color32[] BuildCurrentLayerExportPixels()
        {
            if (!HasValidMaskData() || _activeLayer == null || _activeLayer.isGroup) return null;
            var result = new Color32[_maskW * _maskH];
            Color32 transparent = new Color32(0, 0, 0, 0);
            for (int i = 0; i < result.Length; i++) result[i] = transparent;
            for (int y = 0; y < _maskH; y++)
            {
                for (int x = 0; x < _maskW; x++)
                {
                    Color32 c;
                    if (TryGetLayerPixel(_activeLayer, x, y, out c)) result[y * _maskW + x] = c;
                }
            }
            return result;
        }

        private static Color32[] FlattenOver(Color32[] src, Color32 bg)
        {
            if (src == null) return null;
            var result = new Color32[src.Length];
            float ba = bg.a / 255f, br = bg.r / 255f * ba, bgc = bg.g / 255f * ba, bb = bg.b / 255f * ba;
            for (int i = 0; i < src.Length; i++)
            {
                Color32 c = src[i];
                float a = c.a / 255f;
                float keep = ba * (1f - a);
                float oa = a + keep;
                float inv = oa > 1e-6f ? 1f / oa : 0f;
                result[i] = new Color32(
                    (byte)Mathf.Clamp(Mathf.RoundToInt(Mathf.Clamp01(((c.r / 255f) * a + br * keep) * inv) * 255f), 0, 255),
                    (byte)Mathf.Clamp(Mathf.RoundToInt(Mathf.Clamp01(((c.g / 255f) * a + bgc * keep) * inv) * 255f), 0, 255),
                    (byte)Mathf.Clamp(Mathf.RoundToInt(Mathf.Clamp01(((c.b / 255f) * a + bb * keep) * inv) * 255f), 0, 255),
                    255);
            }
            return result;
        }

        internal string DefaultExportPathFor(MaskExportFormat fmt, string docName)
        {
            string baseName = MaskPainterSettings.SanitizeFileName(string.IsNullOrEmpty(docName) ? "未命名" : docName);
            switch (fmt)
            {
                case MaskExportFormat.Project:
                    {
                        string dir = MaskPainterSettings.LastProjectDir;
                        if (string.IsNullOrEmpty(dir) || !Directory.Exists(dir)) dir = MaskPainterSettings.ProjectRoot;
                        return Path.Combine(dir, baseName + ".mpmask");
                    }
                case MaskExportFormat.Psd:
                    {
                        string dir = MaskPainterSettings.LastProjectDir;
                        if (string.IsNullOrEmpty(dir) || !Directory.Exists(dir)) dir = MaskPainterSettings.ProjectRoot;
                        return Path.Combine(dir, baseName + ".psd");
                    }
                case MaskExportFormat.Png:
                    {
                        string dir = MaskPainterSettings.LastExportDir;
                        if (string.IsNullOrEmpty(dir) || !Directory.Exists(dir)) dir = MaskPainterSettings.ExportsDir;
                        return Path.Combine(dir, baseName + ".png");
                    }
                default:
                    {
                        string dir = MaskPainterSettings.LastExportDir;
                        if (string.IsNullOrEmpty(dir) || !Directory.Exists(dir)) dir = MaskPainterSettings.ExportsDir;
                        return Path.Combine(dir, baseName + ".jpg");
                    }
            }
        }

        /// <summary>按请求执行导出/另存；返回结果与提示。对话框、快捷键、导出到电脑都走这里。</summary>
        internal MaskExportResult ExportWithRequest(MaskExportRequest req, out string message)
        {
            message = "";
            if (req == null || !HasValidMaskData()) { message = "当前没有可导出的文档。"; return MaskExportResult.Failed; }
            if (string.IsNullOrEmpty(req.Path)) { message = "未指定导出路径。"; return MaskExportResult.Failed; }
            string abs = MaskPainterSettings.ProjectPathToAbsolute(req.Path);
            try
            {
                string dir = Path.GetDirectoryName(abs);
                if (!string.IsNullOrEmpty(dir)) Directory.CreateDirectory(dir);

                if (req.Format == MaskExportFormat.Project)
                {
                    if (!abs.EndsWith(".mpmask", StringComparison.OrdinalIgnoreCase)) abs += ".mpmask";
                    if (File.Exists(abs) && !req.SkipOverwriteConfirm && MaskPainterSettings.ConfirmOverwrite)
                    {
                        if (!EditorUtility.DisplayDialog("覆盖确认", "文件已存在：\n" + abs + "\n\n要覆盖吗？", "覆盖", "取消")) { message = "已取消。"; return MaskExportResult.Cancelled; }
                    }
                    bool ok = WriteProjectFile(abs, req.AsSaveAs || req.Format == MaskExportFormat.Project && req.AsSaveAs, false);
                    if (ok)
                    {
                        MaskPainterSettings.LastProjectDir = Path.GetDirectoryName(abs);
                        message = (req.AsSaveAs ? "已另存工程：" : "已导出工程：") + GetProjectRelativeOrAbsolute(abs);
                        return MaskExportResult.Success;
                    }
                    message = "工程导出失败。";
                    return MaskExportResult.Failed;
                }
                if (req.Format == MaskExportFormat.Psd)
                {
                    if (!abs.EndsWith(".psd", StringComparison.OrdinalIgnoreCase)) abs += ".psd";
                    if (File.Exists(abs) && !req.SkipOverwriteConfirm && MaskPainterSettings.ConfirmOverwrite)
                    {
                        if (!EditorUtility.DisplayDialog("覆盖确认", "文件已存在：\n" + abs + "\n\n要覆盖吗？", "覆盖", "取消")) { message = "已取消。"; return MaskExportResult.Cancelled; }
                    }
                    bool ok = SavePsdFileCore(abs, req.AsSaveAs, req.PsdEmbedBase, req.PsdKeepHiddenAndGroups);
                    message = ok ? (req.AsSaveAs ? "已另存 PSD：" : "已导出 PSD：") + GetProjectRelativeOrAbsolute(abs) : "PSD 导出失败。";
                    return ok ? MaskExportResult.Success : MaskExportResult.Failed;
                }

                // PNG / JPEG
                string ext = req.Format == MaskExportFormat.Png ? ".png" : ".jpg";
                if (!abs.EndsWith(".png", StringComparison.OrdinalIgnoreCase) && !abs.EndsWith(".jpg", StringComparison.OrdinalIgnoreCase) && !abs.EndsWith(".jpeg", StringComparison.OrdinalIgnoreCase)) abs += ext;
                if (File.Exists(abs) && !req.SkipOverwriteConfirm && MaskPainterSettings.ConfirmOverwrite)
                {
                    if (!EditorUtility.DisplayDialog("覆盖确认", "文件已存在：\n" + abs + "\n\n要覆盖吗？", "覆盖", "取消")) { message = "已取消。"; return MaskExportResult.Cancelled; }
                }
                Color32[] pixels;
                byte[] bytes;
                if (req.Format == MaskExportFormat.Png)
                {
                    switch (req.PngContent)
                    {
                        case MaskPngContent.BlackWhiteMask: pixels = BuildExportPixels(false); break;
                        case MaskPngContent.ColorLayers: pixels = BuildExportPixels(true); break;
                        case MaskPngContent.VisibleComposite: pixels = BuildVisibleCompositePixels(false); break;
                        case MaskPngContent.CurrentLayer: pixels = BuildCurrentLayerExportPixels(); break;
                        default: pixels = BuildExportPixels(false); break;
                    }
                    if (pixels == null) { message = "无法生成导出像素。"; return MaskExportResult.Failed; }
                    bytes = EncodePng(pixels, _maskW, _maskH);
                }
                else
                {
                    switch (req.JpegContent)
                    {
                        case MaskJpegContent.VisibleComposite:
                            pixels = FlattenOver(BuildVisibleCompositePixels(false), new Color32(255, 255, 255, 255)); break;
                        case MaskJpegContent.ColorLayersWhite:
                            pixels = FlattenOver(BuildExportPixels(true), new Color32(255, 255, 255, 255)); break;
                        case MaskJpegContent.ColorLayersBlack:
                            pixels = FlattenOver(BuildExportPixels(true), new Color32(0, 0, 0, 255)); break;
                        case MaskJpegContent.BlackWhiteMask:
                        default:
                            pixels = BuildExportPixels(false); break;
                    }
                    if (pixels == null) { message = "无法生成导出像素。"; return MaskExportResult.Failed; }
                    if (req.JpegContent == MaskJpegContent.VisibleComposite || req.JpegContent == MaskJpegContent.ColorLayersWhite || req.JpegContent == MaskJpegContent.ColorLayersBlack || req.JpegContent == MaskJpegContent.BlackWhiteMask)
                    {
                        // 确保不透明（黑白蒙版本身已不透明；Flatten 已处理）
                    }
                    bytes = EncodeJpg(pixels, _maskW, _maskH, req.JpegQuality);
                }
                if (bytes == null || bytes.Length == 0) { message = "编码失败。"; return MaskExportResult.Failed; }
                File.WriteAllBytes(abs, bytes);
                RefreshAssetDatabaseIfInsideProject(abs);
                MaskPainterSettings.LastExportDir = Path.GetDirectoryName(abs);
                _saveFeedback = "已导出：" + Path.GetFileName(abs) + "（" + NowTimeText() + "）";
                _saveFeedbackType = MessageType.Info;
                SetStatus(_saveFeedback + " → " + GetProjectRelativeOrAbsolute(abs), MessageType.Info);
                message = _saveFeedback;
                Repaint();
                return MaskExportResult.Success;
            }
            catch (Exception ex)
            {
                message = "导出失败：" + ex.Message;
                SetSaveFeedback(message, MessageType.Error);
                return MaskExportResult.Failed;
            }
        }

        // ------------------------------------------------------------
        // 自动保存 / 恢复
        // ------------------------------------------------------------

        private string RecoveryKeyForCurrentDoc()
        {
            string keySource = !string.IsNullOrEmpty(_currentFilePath) ? _currentFilePath : _docKey;
            if (string.IsNullOrEmpty(keySource)) keySource = DocumentDisplayName();
            return ShortHash(keySource + "|" + (_baseSource == BaseSourceKind.TargetTexture && _targetTexture != null ? _targetTexture.GetInstanceID().ToString() : "doc"));
        }

        private string RecoveryPathForCurrentDoc()
        {
            string dir = MaskPainterSettings.AutosaveDir;
            string name = MaskPainterSettings.SanitizeFileName(DocumentDisplayName());
            return Path.Combine(dir, "autosave_" + RecoveryKeyForCurrentDoc() + "_" + name + ".mpmask");
        }

        private bool WriteRecoveryPoint(bool showMessage)
        {
            if (!HasValidMaskData()) return false;
            try
            {
                string path = RecoveryPathForCurrentDoc();
                ProjectManifest m;
                string sourcePath = _currentFilePath ?? "";
                string currentFormat = _currentFileFormat == 2 ? "psd" : (_currentFileFormat == 1 ? "project" : "");
                byte[] bytes = BuildProjectBytes(true, sourcePath, currentFormat, out m);
                AtomicWriteAllBytes(path, bytes);
                if (Path.GetDirectoryName(path) != null) RefreshAssetDatabaseIfInsideProject(path);
                _currentRecoveryPath = path;
                _lastAutoSaveTime = EditorApplication.timeSinceStartup;
                _autoSaveText = "自动保存 " + NowTimeText();
                if (showMessage) SetStatus("已写入自动保存恢复点：" + Path.GetFileName(path), MessageType.Info);
                Repaint();
                return true;
            }
            catch (Exception ex)
            {
                SetSaveFeedback("自动保存失败：" + ex.Message, MessageType.Error);
                return false;
            }
        }

        private void PerformAutoSave()
        {
            if (!HasValidMaskData() || !_dirty) return;
            if (_isSaving || _strokeActive || _panning || _gradientDragging || IsPenDragging() || _transformActive) return;
            if (EditorApplication.isCompiling || EditorApplication.isUpdating || EditorApplication.isPlayingOrWillChangePlaymode) return;
            _isSaving = true;
            try
            {
                if (_currentFileFormat == 1 && !string.IsNullOrEmpty(_currentFilePath) && File.Exists(_currentFilePath))
                {
                    // 当前就是 .mpmask：原子更新当前工程（保留 .bak），并清除未保存标记。
                    WriteProjectFile(_currentFilePath, true, true);
                }
                else
                {
                    // PSD 或尚未保存的文档：只写恢复点，不碰原 PSD/文件。
                    WriteRecoveryPoint(false);
                }
            }
            finally
            {
                _isSaving = false;
            }
        }

        private void UpdateAutoSaveTick()
        {
            if (!MaskPainterSettings.AutoSaveEnabled) return;
            if (!HasValidMaskData() || !_dirty || _isSaving) return;
            double now = EditorApplication.timeSinceStartup;
            if (now < _nextAutoSaveCheck) return;
            _nextAutoSaveCheck = now + 1.0;
            if (_strokeActive || _panning || _gradientDragging || IsPenDragging() || _transformActive) return;
            if (EditorApplication.isCompiling || EditorApplication.isUpdating || EditorApplication.isPlayingOrWillChangePlaymode) return;
            double interval = MaskPainterSettings.AutoSaveMinutes * 60.0;
            if (_lastAutoSaveTime < 0 || now - _lastAutoSaveTime >= interval)
            {
                PerformAutoSave();
            }
        }

        private void WriteRecoveryOnDisableIfNeeded()
        {
            if (_suppressRecoveryOnDisable || !_dirty || !HasValidMaskData()) return;
            try
            {
                WriteRecoveryPoint(false);
            }
            catch { }
        }

        private void DeleteRecoveryPath(string path)
        {
            if (string.IsNullOrEmpty(path)) return;
            try
            {
                if (File.Exists(path)) File.Delete(path);
                if (File.Exists(path + ".bak")) File.Delete(path + ".bak");
                string rel = MaskPainterSettings.ToProjectRelativeIfInside(path);
                if (!string.IsNullOrEmpty(rel) && rel.StartsWith("Assets/", StringComparison.OrdinalIgnoreCase)) AssetDatabase.Refresh();
            }
            catch { }
        }

        private void DeleteRecoveryForCurrentDoc()
        {
            if (!string.IsNullOrEmpty(_currentRecoveryPath)) DeleteRecoveryPath(_currentRecoveryPath);
            try
            {
                string dir = MaskPainterSettings.AutosaveDir;
                if (!Directory.Exists(dir)) return;
                string key = RecoveryKeyForCurrentDoc();
                foreach (string f in Directory.GetFiles(dir, "autosave_" + key + "_*.mpmask"))
                {
                    DeleteRecoveryPath(f);
                }
            }
            catch { }
            _recoveries.RemoveAll(r => r == null || string.IsNullOrEmpty(r.path) || (!string.IsNullOrEmpty(_currentRecoveryPath) && r.path == _currentRecoveryPath));
            _currentRecoveryPath = "";
        }

        private void ScanRecoveries()
        {
            _recoveries.Clear();
            try
            {
                string dir = MaskPainterSettings.AutosaveDir;
                if (!Directory.Exists(dir)) return;
                foreach (string f in Directory.GetFiles(dir, "*.mpmask"))
                {
                    if (_ignoredRecoveries.Contains(f)) continue;
                    if (!string.IsNullOrEmpty(_currentRecoveryPath) && f == _currentRecoveryPath) continue;
                    string err;
                    ProjectManifest m = ReadManifestOnly(f, out err);
                    if (m == null) continue;
                    DateTime local = File.GetLastWriteTime(f);
                    if (!string.IsNullOrEmpty(m.savedAtUtc))
                    {
                        DateTime parsed;
                        if (DateTime.TryParse(m.savedAtUtc, CultureInfo.InvariantCulture, DateTimeStyles.RoundtripKind, out parsed)) local = parsed.ToLocalTime();
                    }
                    string name = string.IsNullOrEmpty(m.baseNameForRecovery) ? (string.IsNullOrEmpty(m.baseName) ? Path.GetFileNameWithoutExtension(f) : m.baseName) : m.baseNameForRecovery;
                    _recoveries.Add(new RecoveryInfo
                    {
                        path = f,
                        displayName = name,
                        sourcePath = m.sourcePath ?? "",
                        savedAtLocal = local,
                        savedAtText = local.ToString("MM-dd HH:mm", CultureInfo.InvariantCulture),
                        isAutosave = m.isAutosave
                    });
                }
                _recoveries.Sort((a, b) => b.savedAtLocal.CompareTo(a.savedAtLocal));
                while (_recoveries.Count > 8) _recoveries.RemoveAt(_recoveries.Count - 1);
            }
            catch { }
        }

        private void RecoverFrom(RecoveryInfo info)
        {
            if (info == null || !File.Exists(info.path)) return;
            if (!ConfirmSaveBeforeLeave("恢复自动保存")) return;
            string recoveryPath = info.path;
            if (!LoadProjectFile(recoveryPath, true)) return;
            DeleteRecoveryPath(recoveryPath);
            _recoveries.Remove(info);
            _currentRecoveryPath = "";
            _dirty = true;
            SetSaveFeedback("已恢复：" + info.displayName + "（" + info.savedAtText + "）；当前为未保存文档，请保存/另存。", MessageType.Info);
            Repaint();
        }

        private void IgnoreRecovery(RecoveryInfo info)
        {
            if (info == null) return;
            _ignoredRecoveries.Add(info.path);
            _recoveries.Remove(info);
            DeleteRecoveryPath(info.path);
            Repaint();
        }

        // ------------------------------------------------------------
        // PSD 写入（由 PSD 模块接入；未接入前给出明确提示）
        // ------------------------------------------------------------

        private bool SavePsdFile(string absolutePath, bool setCurrentFile)
        {
            return SavePsdFileCore(absolutePath, setCurrentFile, true, true);
        }

        internal bool HasValidDocument()
        {
            return HasValidMaskData();
        }

        internal string ExportDefaultPath(MaskExportFormat fmt)
        {
            return DefaultExportPathFor(fmt, DocumentDisplayName());
        }

        private void ApplyPsdSaveSuccess(string absolutePath, bool setCurrentFile)
        {
            string abs = Path.GetFullPath(absolutePath);
            double now = EditorApplication.timeSinceStartup;
            _lastSavedAtTime = now;
            _lastSavedAtText = NowTimeText();
            _lastAutoSaveTime = now;
            _autoSaveText = "";
            _saveFeedback = "";
            _saveFeedbackType = MessageType.None;
            if (setCurrentFile)
            {
                _currentFilePath = abs;
                _currentFileFormat = 2;
                string nm = Path.GetFileNameWithoutExtension(abs);
                if (!string.IsNullOrEmpty(nm)) _docName = nm;
                _docKey = "psd:" + abs;
                _dirty = false;
                _lastSavedPath = abs;
                MaskPainterSettings.LastProjectDir = Path.GetDirectoryName(abs);
                DeleteRecoveryForCurrentDoc();
                _currentRecoveryPath = "";
                SetStatus("已保存 PSD " + NowTimeText() + " → " + GetProjectRelativeOrAbsolute(abs) + "（PSD 只含图层/组/底图/显隐/名称；选区等工具状态不写入）", MessageType.Info);
            }
            else
            {
                SetStatus("已另存 PSD 副本：" + GetProjectRelativeOrAbsolute(abs), MessageType.Info);
            }
            RefreshAssetDatabaseIfInsideProject(abs);
            Repaint();
        }
    }
}
