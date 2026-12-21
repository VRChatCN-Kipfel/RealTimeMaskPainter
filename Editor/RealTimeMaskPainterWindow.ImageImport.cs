using System;
using System.Collections.Generic;
using System.IO;
using UnityEditor;
using UnityEngine;

namespace Yuwanovo.MaskPainter
{
    // v0.12.0：图片/PSD 拖入、添加图片、复制/内容哈希去重、设为底图/新工程、图片新图层 + 自由变换。
    public sealed partial class RealTimeMaskPainterWindow
    {
        private bool _dragHover;
        private string _dragHint = "";
        private string _lastImportDir = "";

        private static readonly string[] ImageExtensions = { ".png", ".jpg", ".jpeg", ".tga", ".bmp" };

        private void EnsureAssetFolder(string assetFolder)
        {
            if (string.IsNullOrEmpty(assetFolder)) return;
            string norm = assetFolder.Replace('\\', '/').TrimEnd('/');
            if (AssetDatabase.IsValidFolder(norm)) return;
            string[] parts = norm.Split('/');
            string cur = parts[0];
            for (int i = 1; i < parts.Length; i++)
            {
                string next = cur + "/" + parts[i];
                if (!AssetDatabase.IsValidFolder(next)) AssetDatabase.CreateFolder(cur, parts[i]);
                cur = next;
            }
            try { Directory.CreateDirectory(MaskPainterSettings.ProjectPathToAbsolute(norm)); } catch { }
        }

        /// <summary>把导入文件复制到 Assets/MaskPainter/Images|PSD，按内容 SHA-256 去重；返回项目资产路径（失败/关闭复制时返回空）。</summary>
        private string CopyImportedFile(byte[] bytes, string originalFileName, bool isPsd)
        {
            if (!MaskPainterSettings.CopyImportedAssets) return "";
            if (bytes == null || bytes.Length == 0) return "";
            try
            {
                string dirAsset = isPsd ? MaskPainterSettings.PsdDir : MaskPainterSettings.ImagesDir;
                EnsureAssetFolder(dirAsset);
                string dirAbs = MaskPainterSettings.ProjectPathToAbsolute(dirAsset);
                Directory.CreateDirectory(dirAbs);
                string hash = MaskImageIo.Sha256Hex(bytes);
                if (!string.IsNullOrEmpty(hash))
                {
                    foreach (string existing in Directory.GetFiles(dirAbs))
                    {
                        string ext = Path.GetExtension(existing).ToLowerInvariant();
                        if (isPsd ? ext != ".psd" : !(ext == ".png" || ext == ".jpg" || ext == ".jpeg" || ext == ".tga" || ext == ".bmp")) continue;
                        try
                        {
                            var fi = new FileInfo(existing);
                            if (fi.Length != bytes.Length) continue;
                            if (MaskImageIo.Sha256Hex(File.ReadAllBytes(existing)) == hash)
                            {
                                return dirAsset + "/" + Path.GetFileName(existing);
                            }
                        }
                        catch { }
                    }
                }
                string sourceName = string.IsNullOrEmpty(originalFileName) ? "image" : Path.GetFileName(originalFileName);
                string baseName = MaskPainterSettings.SanitizeFileName(Path.GetFileNameWithoutExtension(sourceName));
                string extOut = (Path.GetExtension(sourceName) ?? "").ToLowerInvariant();
                if (isPsd) extOut = ".psd";
                else if (!(extOut == ".png" || extOut == ".jpg" || extOut == ".jpeg" || extOut == ".tga" || extOut == ".bmp")) extOut = ".png";
                string finalName = baseName + extOut;
                string targetAbs = Path.Combine(dirAbs, finalName);
                int suffix = 1;
                while (File.Exists(targetAbs))
                {
                    // 同名不同内容：自动 _1/_2…
                    finalName = baseName + "_" + suffix + extOut;
                    targetAbs = Path.Combine(dirAbs, finalName);
                    suffix++;
                }
                File.WriteAllBytes(targetAbs, bytes);
                string assetPath = dirAsset + "/" + finalName;
                AssetDatabase.ImportAsset(assetPath, ImportAssetOptions.ForceUpdate);
                if (!isPsd)
                {
                    try
                    {
                        var importer = AssetImporter.GetAtPath(assetPath) as TextureImporter;
                        if (importer != null)
                        {
                            importer.sRGBTexture = true;
                            importer.mipmapEnabled = false;
                            importer.alphaIsTransparency = true;
                            importer.wrapMode = TextureWrapMode.Clamp;
                            importer.npotScale = TextureImporterNPOTScale.None;
                            importer.SaveAndReimport();
                        }
                    }
                    catch { }
                }
                return assetPath;
            }
            catch (Exception ex)
            {
                Debug.LogWarning("[MaskPainter] 复制导入文件失败：" + ex.Message);
                return "";
            }
        }

        // ------------------------------------------------------------
        // 入口
        // ------------------------------------------------------------

        [MenuItem("实时蒙版绘制/添加图片…", false, 14)]
        private static void MenuAddImage()
        {
            RealTimeMaskPainterWindow w = GetOrOpenWindow();
            if (w != null) w.AddImageDialog(false);
        }

        [MenuItem("实时蒙版绘制/添加 PSD…", false, 15)]
        private static void MenuAddPsd()
        {
            RealTimeMaskPainterWindow w = GetOrOpenWindow();
            if (w != null) w.AddPsdDialog();
        }

        [MenuItem("实时蒙版绘制/设为底图…", false, 16)]
        private static void MenuSetBase()
        {
            RealTimeMaskPainterWindow w = GetOrOpenWindow();
            if (w != null) w.AddImageDialog(true);
        }

        private void AddImageDialog(bool asBase)
        {
            string dir = MaskPainterSettings.LastImportDir;
            if (string.IsNullOrEmpty(dir) || !Directory.Exists(dir)) dir = MaskPainterSettings.ProjectPathToAbsolute(MaskPainterSettings.ExportsDir);
            if (!Directory.Exists(dir)) dir = Environment.GetFolderPath(Environment.SpecialFolder.DesktopDirectory);
            string path = EditorUtility.OpenFilePanelWithFilters(asBase ? "选择底图图片" : "添加图片", dir,
                new[] { "图片（PNG/JPG/TGA/BMP）", "png,jpg,jpeg,tga,bmp", "PSD（分层导入）", "psd", "所有文件", "*" });
            if (string.IsNullOrEmpty(path)) return;
            MaskPainterSettings.LastImportDir = Path.GetDirectoryName(path);
            if (MaskImageIo.IsPsdPath(path)) ImportPsdFromFile(path);
            else ImportImageFromFile(path, asBase, true);
        }

        private void AddPsdDialog()
        {
            string dir = MaskPainterSettings.LastImportDir;
            if (string.IsNullOrEmpty(dir) || !Directory.Exists(dir)) dir = MaskPainterSettings.ProjectPathToAbsolute(MaskPainterSettings.PsdDir);
            if (!Directory.Exists(dir)) dir = Environment.GetFolderPath(Environment.SpecialFolder.DesktopDirectory);
            string path = EditorUtility.OpenFilePanel("添加 PSD（分层导入）", dir, "psd");
            if (string.IsNullOrEmpty(path)) return;
            MaskPainterSettings.LastImportDir = Path.GetDirectoryName(path);
            ImportPsdFromFile(path);
        }

        /// <summary>从磁盘导入图片：空文档→新工程（图片作底图）；已有文档→新图层（默认进入自由变换）；asBase=true→设为底图/新工程。</summary>
        private void ImportImageFromFile(string absolutePath, bool asBase, bool allowEnterTransform)
        {
            if (string.IsNullOrEmpty(absolutePath) || !File.Exists(absolutePath)) return;
            if (!MaskImageIo.IsSupportedImageExtension(absolutePath))
            {
                if (MaskImageIo.IsPsdPath(absolutePath)) { ImportPsdFromFile(absolutePath); return; }
                SetSaveFeedback("不支持的图片格式：" + Path.GetExtension(absolutePath) + "（支持 PNG/JPG/TGA/BMP/PSD）", MessageType.Warning);
                return;
            }
            try
            {
                byte[] bytes = File.ReadAllBytes(absolutePath);
                if (MaskImageIo.LooksLikePsd(bytes)) { ImportPsdFromFile(absolutePath); return; }
                Color32[] pixels; int w, h; string err;
                if (!MaskImageIo.TryDecode(bytes, absolutePath, out pixels, out w, out h, out err))
                {
                    SetSaveFeedback("添加图片失败：" + err, MessageType.Error);
                    return;
                }
                ImportDecodedImage(pixels, w, h, Path.GetFileName(absolutePath), absolutePath, bytes, asBase, allowEnterTransform);
            }
            catch (Exception ex)
            {
                SetSaveFeedback("添加图片失败：" + ex.Message, MessageType.Error);
            }
        }

        private void ImportDecodedImage(Color32[] pixels, int w, int h, string fileName, string sourcePath, byte[] originalBytes, bool asBase, bool allowEnterTransform)
        {
            if (w <= 0 || h <= 0 || pixels == null || pixels.Length != w * h) { SetSaveFeedback("图片像素无效。", MessageType.Error); return; }
            if (w > MaxMaskSize || h > MaxMaskSize)
            {
                SetSaveFeedback("图片尺寸 " + w + "×" + h + " 超过当前上限 " + MaxMaskSize + "；请先缩小后重试。", MessageType.Warning);
                return;
            }
            string assetPath = originalBytes != null ? CopyImportedFile(originalBytes, fileName, false) : "";
            if (!string.IsNullOrEmpty(assetPath)) _lastImportDir = Path.GetDirectoryName(assetPath);

            if (asBase)
            {
                ApplyImageAsBase(pixels, w, h, fileName, sourcePath);
                return;
            }
            if (!HasValidMaskData() || _maskW <= 0 || _maskH <= 0)
            {
                CreateDocumentFromImageBase(pixels, w, h, Path.GetFileNameWithoutExtension(fileName));
                SetStatus("已用图片新建工程：默认底图层=图片（" + w + "×" + h + "，可画/擦/变换）；可拖入更多图片/PSD 或直接绘制。" + (!string.IsNullOrEmpty(assetPath) ? "（已复制到 " + assetPath + "）" : ""), MessageType.Info);
                return;
            }
            if (_transformActive) ConfirmTransform();
            string layerName = MaskPainterSettings.SanitizeFileName(Path.GetFileNameWithoutExtension(fileName));
            if (string.IsNullOrEmpty(layerName)) layerName = "图片";
            // v0.12.1：已有文档且选中像素图层 → 图片作为「选中图层」的底图（不新建层、其他图层不动），并进入自由变换。
            MaskLayerNode targetLayer = null;
            // 多选时以“当前图层”（active，图层列表右上“当前：”）为目标；活动层无效时退回选中节点。
            if (_activeLayer != null && !_activeLayer.isGroup && (_selectedNodes.Contains(_activeLayer) || _selectedNodes.Count == 0))
                targetLayer = _activeLayer;
            else if (_selectedNode != null && !_selectedNode.isGroup && _selectedNodes.Contains(_selectedNode))
                targetLayer = _selectedNode;
            if (targetLayer != null && !targetLayer.isGroup)
            {
                bool began = BeginTransformImportIntoLayer(targetLayer, pixels, w, h);
                if (began)
                {
                    if (!allowEnterTransform && _transformActive) ConfirmTransform();
                    if (!_transformActive)
                        SetStatus("已把图片作为选中图层「" + targetLayer.name + "」的底图（" + w + "×" + h + "；其他图层未动" + (!string.IsNullOrEmpty(assetPath) ? "；复制到 " + assetPath : "") + "）。", MessageType.Info);
                    return;
                }
            }
            AddImageLayer(pixels, w, h, layerName, allowEnterTransform);
            if (!_transformActive)
                SetStatus("已添加图片图层「" + layerName + "」（" + w + "×" + h + "，原尺寸居中；超出画布部分保留在 pasteboard，可在变换中调整；复制到 " + assetPath + "）。", MessageType.Info);
        }

        /// <summary>已有文档：插入新图片图层（结构撤销先入栈），默认进入 PS 式自由变换。</summary>
        private MaskLayerNode AddImageLayer(Color32[] pixels, int w, int h, string layerName, bool enterTransform)
        {
            if (!HasValidMaskData()) return null;
            PushLayerStructureUndo("导入图片图层「" + ShortenName(layerName, 10) + "」");
            var layer = CreateLayerNode(layerName, false);
            layer.x = Mathf.FloorToInt((_maskW - w) * 0.5f);
            layer.y = Mathf.FloorToInt((_maskH - h) * 0.5f);
            layer.w = w;
            layer.h = h;
            layer.pixels = pixels;
            layer.opacity = 255;
            layer.blendMode = MaskBlend.Normal;
            layer.thumbnailDirty = true;
            List<MaskLayerNode> parent;
            int index;
            if (_selectedNode != null)
            {
                if (_selectedNode.isGroup)
                {
                    _selectedNode.expanded = true;
                    parent = _selectedNode.children;
                    index = 0;
                }
                else if (FindParentAndIndex(_selectedNode, out parent, out index))
                {
                    index = Mathf.Clamp(index, 0, parent.Count);
                }
                else
                {
                    parent = _layerRoots;
                    index = 0;
                }
            }
            else
            {
                parent = _layerRoots;
                index = 0;
            }
            if (parent == null) parent = _layerRoots;
            parent.Insert(Mathf.Clamp(index, 0, parent.Count), layer);
            _activeLayer = layer;
            SelectOnly(layer);
            _dirty = true;
            if (enterTransform)
            {
                BeginTransformForLayer(layer, true, true, null, null, null, 1);
            }
            else
            {
                UpdateMaskPreview();
                Repaint();
            }
            return layer;
        }

        // ------------------------------------------------------------
        // 底图 / 新工程
        // ------------------------------------------------------------

        private void CreateDocumentFromImageBase(Color32[] pixels, int w, int h, string docName)
        {
            if (pixels == null || w <= 0 || h <= 0 || pixels.Length != w * h) return;
            bool prevSuppress = _suppressRecoveryOnDisable;
            _suppressRecoveryOnDisable = true;
            try
            {
                ClearMask();
                _maskW = w;
                _maskH = h;
                Color32[] content = (Color32[])pixels.Clone();
                _basePixels = content; // 参考底图（吸管/魔棒/快速选择）；不参与合成
                _basePixelsFor = null;
                _baseSource = BaseSourceKind.ImportedImage;
                _baseIsLayer = true;
                _targetTexture = null;
                _docName = string.IsNullOrEmpty(docName) ? "未命名图片" : docName;
                _docKey = "image:" + (++_docSerial);
                _currentFilePath = "";
                _currentFileFormat = 0;
                InvalidatePreviewBBox();
                // v0.12.3：选图/新工程时图片直接作为默认底图层（图层面板缩略图=图片，可直接画/擦/变换）。
                _layerRoots.Clear();
                _nextNodeId = 1;
                _nextLayerNumber = 1;
                _nextGroupNumber = 1;
                _nextGradientNumber = 1;
                _renameUndoPushed = false;
                _renameUndoNode = null;
                _layerScroll = 0f;
                var layer = new MaskLayerNode
                {
                    id = _nextNodeId++,
                    name = string.IsNullOrEmpty(docName) ? "图片" : docName,
                    isGroup = false,
                    visible = true,
                    expanded = true,
                    opacity = 255,
                    blendMode = MaskBlend.Normal,
                    x = 0, y = 0, w = w, h = h,
                    pixels = content,
                    isBaseLayer = true,
                    thumbnailDirty = true,
                    pixelVersion = 1
                };
                _layerRoots.Add(layer);
                _nextLayerNumber = 2;
                _activeLayer = layer;
                _selectedNode = layer;
                _selectionAnchor = layer;
                _selectedNodes.Clear();
                _selectedNodes.Add(layer);
                ClearLayerDragState();
                _layerRows.Clear();
                _dirty = true;
                _lastSavedAtTime = -1;
                _lastSavedAtText = "";
                _autoSaveText = "";
                _lastAutoSaveTime = EditorApplication.timeSinceStartup;
                _nextAutoSaveCheck = 0;
                _saveFeedback = "";
                _saveFeedbackType = MessageType.None;
                UpdateMaskPreview();
                ApplyRealtimePreviewIfNeeded();
                Repaint();
            }
            finally
            {
                _suppressRecoveryOnDisable = prevSuppress;
            }
        }

        private void ApplyImageAsBase(Color32[] pixels, int w, int h, string fileName, string sourcePath)
        {
            if (w > MaxMaskSize || h > MaxMaskSize)
            {
                SetSaveFeedback("图片尺寸 " + w + "×" + h + " 超过当前上限 " + MaxMaskSize + "。", MessageType.Warning);
                return;
            }
            if (!HasValidMaskData() || _maskW <= 0 || _maskH <= 0)
            {
                CreateDocumentFromImageBase(pixels, w, h, Path.GetFileNameWithoutExtension(fileName));
                SetStatus("已用图片新建工程：默认底图层=图片（可编辑），" + w + "×" + h + "。", MessageType.Info);
                return;
            }
            int choice = EditorUtility.DisplayDialogComplex("设为底图",
                "当前已有文档。如何处理图片「" + fileName + "」（" + w + "×" + h + "）？\n\n" +
                "新建工程（推荐）：保存/丢弃当前未保存更改后，以该图片作为默认底图层新建文档。\n" +
                "替换当前底图层并调整画布：把图片作为默认底图层（替换旧底图层/空层），保留其它图层，画布改为 " + w + "×" + h + "，清空选区与撤销历史。\n",
                "新建工程（推荐）", "替换底图并调整画布", "取消");
            if (choice == 2) return;
            if (choice == 0)
            {
                if (!ConfirmSaveBeforeLeave("设为底图（新建工程）")) return;
                CreateDocumentFromImageBase(pixels, w, h, Path.GetFileNameWithoutExtension(fileName));
                SetStatus("已用图片新建工程：默认底图层=图片（可编辑），" + w + "×" + h + "。", MessageType.Info);
                return;
            }
            ApplyImageAsBaseReplaceCurrent(pixels, w, h, fileName);
        }

        /// <summary>v0.12.3：把图片作为默认底图层并调整画布（替换旧底图层/复用空层/新增最底；其它图层保留）。</summary>
        private void ApplyImageAsBaseReplaceCurrent(Color32[] pixels, int w, int h, string fileName)
        {
            if (_transformActive) CancelTransform();
            RestoreRealtimePreview(false);
            _basePixels = pixels; // 参考底图（吸管/魔棒/快速选择）；不参与合成
            _basePixelsFor = null;
            _baseSource = BaseSourceKind.ImportedImage;
            _baseIsLayer = true;
            _targetTexture = null;
            if (_uvWireframe != null) { DestroyImmediate(_uvWireframe); _uvWireframe = null; }
            _maskW = w;
            _maskH = h;
            InvalidatePreviewBBox();
            ResetSelectionAndPen();
            ClearUndoRedoHistory();
            _zoom = 1f;
            _pan = Vector2.zero;
            _dirty = true;
            _lastSavedAtTime = -1;
            _lastSavedAtText = "";
            _autoSaveText = "";
            _lastAutoSaveTime = EditorApplication.timeSinceStartup;
            _nextAutoSaveCheck = 0;
            _saveFeedback = "";
            _saveFeedbackType = MessageType.None;
            // v0.12.3：图片作为默认底图层（替换旧底图层/复用空层/新增最底）；其它图层保留。
            MaskLayerNode baseLayer = FindBaseLayer();
            if (baseLayer == null) baseLayer = FindEmptyLayerForBase(null);
            if (baseLayer != null) ApplyLayerAsBaseContent(baseLayer, pixels, w, h, fileName, true);
            else baseLayer = AddBaseLayerNode(fileName, pixels, w, h, true);
            if (baseLayer != null && !HasAnyNonEmptyLayerExcept(baseLayer))
            {
                _activeLayer = baseLayer;
                SelectOnly(baseLayer);
            }
            // 让图层仍可被画布内绘制：保持其它原图层 bounds；后续画笔会按需扩展到新画布。
            DestroyAllLayerThumbnails();
            UpdateMaskPreview();
            ApplyRealtimePreviewIfNeeded();
            SetStatus("已将图片作为默认底图层并调整画布为 " + w + "×" + h + "（图层「" + ShortenName(baseLayer.name, 14) + "」= 图片，可编辑；其它图层保留；选区/撤销历史已清空）。", MessageType.Info);
            Repaint();
        }

        // ------------------------------------------------------------
        // PSD 导入入口（由 PsdBridge 接入）
        // ------------------------------------------------------------

        private void ImportPsdFromFile(string absolutePath)
        {
            if (string.IsNullOrEmpty(absolutePath) || !File.Exists(absolutePath))
            {
                SetSaveFeedback("PSD 文件不存在。", MessageType.Error);
                return;
            }
            ImportPsdFileCore(absolutePath);
        }

        // ------------------------------------------------------------
        // 拖放（OS 资源管理器 / Unity Project）
        // ------------------------------------------------------------

        private List<string> CollectDropPaths()
        {
            var result = new List<string>();
            var seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            string projectRoot = null;
            try { projectRoot = Path.GetFullPath(Path.Combine(Application.dataPath, "..")); } catch { }

            // 1) 外部文件路径（资源管理器）与项目相对路径
            string[] paths = DragAndDrop.paths;
            if (paths != null)
            {
                for (int i = 0; i < paths.Length; i++)
                {
                    string p = paths[i];
                    if (string.IsNullOrEmpty(p)) continue;
                    string abs = p;
                    if (!Path.IsPathRooted(p) && projectRoot != null) abs = Path.Combine(projectRoot, p.Replace('/', Path.DirectorySeparatorChar));
                    try { abs = Path.GetFullPath(abs); } catch { continue; }
                    if (Directory.Exists(abs) || !File.Exists(abs)) continue;
                    if (seen.Add(abs)) result.Add(abs);
                }
            }
            // 2) Unity Project 资产对象（Texture2D / PSD DefaultAsset 等）
            UnityEngine.Object[] objs = DragAndDrop.objectReferences;
            if (objs != null)
            {
                for (int i = 0; i < objs.Length; i++)
                {
                    UnityEngine.Object o = objs[i];
                    if (o == null) continue;
                    string ap = AssetDatabase.GetAssetPath(o);
                    if (string.IsNullOrEmpty(ap)) continue;
                    string abs = Path.GetFullPath(Path.Combine(projectRoot ?? Application.dataPath, ap.Replace('/', Path.DirectorySeparatorChar)));
                    if (File.Exists(abs) && (MaskImageIo.IsSupportedImageExtension(abs) || MaskImageIo.IsPsdPath(abs)))
                    {
                        if (seen.Add(abs)) result.Add(abs);
                    }
                }
            }
            return result;
        }

        private bool DropHasSupportedFiles()
        {
            string[] paths = DragAndDrop.paths;
            if (paths != null)
            {
                for (int i = 0; i < paths.Length; i++)
                {
                    string p = paths[i];
                    if (string.IsNullOrEmpty(p)) continue;
                    if (MaskImageIo.IsSupportedImageExtension(p) || MaskImageIo.IsPsdPath(p)) return true;
                }
            }
            UnityEngine.Object[] objs = DragAndDrop.objectReferences;
            if (objs != null)
            {
                for (int i = 0; i < objs.Length; i++)
                {
                    UnityEngine.Object o = objs[i];
                    if (o == null) continue;
                    string ap = AssetDatabase.GetAssetPath(o);
                    if (!string.IsNullOrEmpty(ap) && (MaskImageIo.IsSupportedImageExtension(ap) || MaskImageIo.IsPsdPath(ap))) return true;
                }
            }
            return false;
        }

        /// <summary>在 OnGUI 最前面处理拖放事件；返回 true 表示已处理并消费事件。</summary>
        private bool HandleFileDragAndDrop()
        {
            Event e = Event.current;
            if (e == null) return false;
            if (e.type == EventType.DragUpdated)
            {
                bool ok = DropHasSupportedFiles();
                DragAndDrop.visualMode = ok ? DragAndDropVisualMode.Copy : DragAndDropVisualMode.Rejected;
                _dragHover = ok;
                _dragHint = "松开以导入：图片 → 当前选中图层的底图（可自由变换，其他层不动）/空文档新工程；PSD → 分层导入";
                Repaint();
                e.Use();
                return true;
            }
            if (e.type == EventType.DragPerform)
            {
                bool ok = DropHasSupportedFiles();
                _dragHover = false;
                if (!ok)
                {
                    DragAndDrop.visualMode = DragAndDropVisualMode.Rejected;
                    e.Use();
                    return true;
                }
                DragAndDrop.AcceptDrag();
                var files = CollectDropPaths();
                e.Use();
                ProcessDroppedFiles(files);
                Repaint();
                return true;
            }
            if (e.type == EventType.DragExited)
            {
                _dragHover = false;
                Repaint();
                return false;
            }
            return false;
        }

        private void ProcessDroppedFiles(List<string> files)
        {
            if (files == null || files.Count == 0) return;
            int okCount = 0;
            for (int i = 0; i < files.Count; i++)
            {
                string p = files[i];
                if (string.IsNullOrEmpty(p)) continue;
                if (MaskImageIo.IsPsdPath(p))
                {
                    ImportPsdFromFile(p);
                    okCount++;
                }
                else if (MaskImageIo.IsSupportedImageExtension(p))
                {
                    ImportImageFromFile(p, false, true);
                    okCount++;
                }
            }
            if (okCount == 0)
                SetSaveFeedback("拖入的文件中没有可导入的图片/PSD（支持 PNG/JPG/TGA/BMP/PSD；GIF/WebP/TIFF 暂不支持）。", MessageType.Warning);
        }

        private void DrawDropOverlay()
        {
            if (!_dragHover || Event.current.type != EventType.Repaint) return;
            Rect full = new Rect(0f, 0f, position.width, position.height);
            EditorGUI.DrawRect(full, new Color(0.10f, 0.36f, 0.74f, 0.22f));
            Color border = new Color(0.45f, 0.82f, 1f, 0.95f);
            EditorGUI.DrawRect(new Rect(2f, 2f, full.width - 4f, 3f), border);
            EditorGUI.DrawRect(new Rect(2f, full.height - 5f, full.width - 4f, 3f), border);
            EditorGUI.DrawRect(new Rect(2f, 2f, 3f, full.height - 4f), border);
            EditorGUI.DrawRect(new Rect(full.width - 5f, 2f, 3f, full.height - 4f), border);
            Rect box = new Rect(full.center.x - 300f, full.center.y - 48f, 600f, 96f);
            EditorGUI.DrawRect(box, new Color(0.06f, 0.08f, 0.11f, 0.94f));
            EditorGUI.DrawRect(new Rect(box.x, box.y, box.width, 1f), border);
            GUI.Label(new Rect(box.x + 16f, box.y + 12f, box.width - 32f, 26f), "松开鼠标导入图片 / PSD", EditorStyles.boldLabel);
            GUI.Label(new Rect(box.x + 16f, box.y + 42f, box.width - 32f, 42f), "图片：已有文档→作为当前选中图层的底图（原尺寸居中，可自由变换，其他层不动）；空文档→新工程\nPSD：纯 C# 分层导入（保留组/层名/顺序/显隐，文字/形状/智能对象按缓存像素栅格化）", EditorStyles.wordWrappedMiniLabel);
        }
    }
}
