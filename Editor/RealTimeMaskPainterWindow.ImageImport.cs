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

        /// <summary>
        /// v0.12.10：把导入文件复制到 Assets/MaskPainter/Images|PSD，按内容 SHA-256 去重。
        /// Unity 原生支持的图片格式（PNG/JPG/TGA/BMP）复制原始字节；WEBP/TIFF/GIF/ICO/HEIC/AVIF/JXL 等由
        /// CopyDecodedImageAsPng 先解码再转存 PNG，避免 Unity TextureImporter 无法识别原始扩展名而产生导入错误。
        /// </summary>
        private string CopyImportedFile(byte[] bytes, string originalFileName, bool isPsd)
        {
            if (!MaskPainterSettings.CopyImportedAssets) return "";
            if (bytes == null || bytes.Length == 0) return "";
            if (isPsd) return CopyProjectAssetBytes(bytes, originalFileName, ".psd", MaskPainterSettings.PsdDir, false);
            if (!MaskImageIo.IsDirectCopyImageExtension(originalFileName))
            {
                // 非原生格式必须走 CopyDecodedImageAsPng；直接写原字节会得到错误扩展名/损坏文件。
                Debug.LogWarning("[MaskPainter] 非原生图片格式未直接复制：" + originalFileName);
                return "";
            }
            string ext = (Path.GetExtension(originalFileName) ?? "").ToLowerInvariant();
            if (ext == ".jpe" || ext == ".jfif") ext = ".jpg";
            else if (ext == ".targa") ext = ".tga";
            return CopyProjectAssetBytes(bytes, originalFileName, ext, MaskPainterSettings.ImagesDir, true);
        }

        /// <summary>v0.12.10：把已解码的像素（任意 WIC 支持格式）转存为 PNG 复制到工程 Images（按 PNG 字节 SHA-256 去重），并配置 TextureImporter。</summary>
        private string CopyDecodedImageAsPng(Color32[] pixels, int w, int h, string originalFileName)
        {
            if (!MaskPainterSettings.CopyImportedAssets) return "";
            if (pixels == null || w <= 0 || h <= 0 || pixels.Length != w * h) return "";
            byte[] png;
            Texture2D tex = null;
            try
            {
                tex = new Texture2D(w, h, TextureFormat.RGBA32, false, false);
                tex.SetPixels32(pixels);
                tex.Apply(false);
                png = tex.EncodeToPNG();
            }
            catch (Exception ex)
            {
                Debug.LogWarning("[MaskPainter] 转存 PNG 失败：" + ex.Message);
                return "";
            }
            finally
            {
                if (tex != null) UnityEngine.Object.DestroyImmediate(tex);
            }
            if (png == null || png.Length == 0) return "";
            return CopyProjectAssetBytes(png, originalFileName, ".png", MaskPainterSettings.ImagesDir, true);
        }

        private string CopyProjectAssetBytes(byte[] bytes, string originalFileName, string extOut, string dirAsset, bool configureTexture)
        {
            try
            {
                EnsureAssetFolder(dirAsset);
                string dirAbs = MaskPainterSettings.ProjectPathToAbsolute(dirAsset);
                Directory.CreateDirectory(dirAbs);
                string hash = MaskImageIo.Sha256Hex(bytes);
                if (!string.IsNullOrEmpty(hash))
                {
                    foreach (string existing in Directory.GetFiles(dirAbs))
                    {
                        if ((Path.GetExtension(existing) ?? "").ToLowerInvariant() != extOut) continue;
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
                if (string.IsNullOrEmpty(baseName)) baseName = "image";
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
                if (configureTexture)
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
                new[] { "图片（PNG/JPG/TGA/BMP/WEBP/TIFF/GIF/ICO/HEIC/AVIF/JXL）", "png,apng,jpg,jpeg,jpe,jfif,tga,targa,bmp,gif,webp,tif,tiff,ico,heic,heif,avif,jxl", "PSD（分层导入）", "psd", "所有文件", "*" });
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

        /// <summary>
        /// 从磁盘导入图片：空文档→新工程（图片作底图）；已有文档→按 forceNewLayer 决定：
        /// forceNewLayer=true（拖入）→始终新增独立顶层图层；false（菜单“添加图片…”）→沿用 v0.12.1 选中层底图行为；
        /// asBase=true（“设为底图…”）→设为底图/新工程。
        /// </summary>
        private void ImportImageFromFile(string absolutePath, bool asBase, bool allowEnterTransform, bool forceNewLayer = false)
        {
            if (string.IsNullOrEmpty(absolutePath) || !File.Exists(absolutePath)) return;
            try
            {
                byte[] bytes = File.ReadAllBytes(absolutePath);
                if (MaskImageIo.IsPsdPath(absolutePath) || MaskImageIo.LooksLikePsd(bytes)) { ImportPsdFromFile(absolutePath); return; }
                Color32[] pixels; int w, h; string err;
                if (!MaskImageIo.TryDecode(bytes, absolutePath, out pixels, out w, out h, out err))
                {
                    SetSaveFeedback("添加图片失败：" + Path.GetFileName(absolutePath) + "：" + err, MessageType.Error);
                    return;
                }
                ImportDecodedImage(pixels, w, h, Path.GetFileName(absolutePath), absolutePath, bytes, asBase, allowEnterTransform, forceNewLayer);
            }
            catch (Exception ex)
            {
                SetSaveFeedback("添加图片失败：" + ex.Message, MessageType.Error);
            }
        }

        private void ImportDecodedImage(Color32[] pixels, int w, int h, string fileName, string sourcePath, byte[] originalBytes, bool asBase, bool allowEnterTransform, bool forceNewLayer)
        {
            if (w <= 0 || h <= 0 || pixels == null || pixels.Length != w * h) { SetSaveFeedback("图片像素无效。", MessageType.Error); return; }
            if (w > MaxMaskSize || h > MaxMaskSize)
            {
                SetSaveFeedback("图片尺寸 " + w + "×" + h + " 超过当前上限 " + MaxMaskSize + "；请先缩小后重试。", MessageType.Warning);
                return;
            }
            // v0.12.10：Unity 原生格式（PNG/JPG/TGA/BMP）复制原始字节；WEBP/TIFF/GIF/ICO/HEIC/AVIF/JXL 等解码后转存 PNG。
            string assetPath = "";
            if (originalBytes != null)
            {
                assetPath = MaskImageIo.IsDirectCopyImageExtension(fileName)
                    ? CopyImportedFile(originalBytes, fileName, false)
                    : CopyDecodedImageAsPng(pixels, w, h, fileName);
            }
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
            // v0.12.10：从外部拖入（forceNewLayer）→ 始终新增独立顶层图层，绝不合并/覆盖当前选中图层；
            // 菜单“添加图片…”（forceNewLayer=false）保留 v0.12.1 的“选中图层底图”行为。
            if (forceNewLayer)
            {
                MaskLayerNode added = AddImageLayer(pixels, w, h, layerName, allowEnterTransform, true);
                if (!_transformActive)
                    SetStatus("已拖入为新图层「" + layerName + "」（" + w + "×" + h + "；原图层未改动，位于顶层；可独立显隐/不透明度/混合；" + (!string.IsNullOrEmpty(assetPath) ? "复制到 " + assetPath : "未复制到工程资源") + "）。", MessageType.Info);
                return;
            }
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
        private MaskLayerNode AddImageLayer(Color32[] pixels, int w, int h, string layerName, bool enterTransform, bool rootTop = false)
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
            if (rootTop)
            {
                // v0.12.10：拖入图片始终作为顶层独立图层（不插入当前选中分组）。
                parent = _layerRoots;
                index = 0;
            }
            else if (_selectedNode != null)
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
                    if (File.Exists(abs) && (MaskImageIo.IsSupportedImageFile(abs) || MaskImageIo.IsPsdPath(abs)))
                    {
                        if (seen.Add(abs)) result.Add(abs);
                    }
                }
            }
            return result;
        }

        /// <summary>v0.12.10：任何可能是文件/资产的拖入都接受，实际格式在 ProcessDroppedFiles 内逐个校验并给出明确提示（不再静默拒绝）。</summary>
        private bool DropHasAnyImportCandidate()
        {
            string[] paths = DragAndDrop.paths;
            if (paths != null)
            {
                for (int i = 0; i < paths.Length; i++) if (!string.IsNullOrEmpty(paths[i])) return true;
            }
            UnityEngine.Object[] objs = DragAndDrop.objectReferences;
            if (objs != null)
            {
                for (int i = 0; i < objs.Length; i++)
                {
                    UnityEngine.Object o = objs[i];
                    if (o == null) continue;
                    string ap = AssetDatabase.GetAssetPath(o);
                    if (!string.IsNullOrEmpty(ap)) return true;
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
                bool ok = DropHasAnyImportCandidate();
                DragAndDrop.visualMode = ok ? DragAndDropVisualMode.Copy : DragAndDropVisualMode.Rejected;
                _dragHover = ok;
                _dragHint = "松开以导入：图片 → 已有工程新增独立图层（不覆盖当前层）/空工程→新工程；PSD → 分层导入；不支持的格式会明确提示";
                Repaint();
                e.Use();
                return true;
            }
            if (e.type == EventType.DragPerform)
            {
                bool ok = DropHasAnyImportCandidate();
                _dragHover = false;
                if (!ok)
                {
                    DragAndDrop.visualMode = DragAndDropVisualMode.Rejected;
                    SetSaveFeedback("拖入的内容不是可导入的图片/PSD 文件（支持 PNG/JPG/TGA/BMP/WEBP/TIFF/GIF/ICO/HEIC/AVIF/JXL/PSD）。", MessageType.Warning);
                    e.Use();
                    Repaint();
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
            if (files == null || files.Count == 0)
            {
                SetSaveFeedback("拖入的文件中没有可导入的图片/PSD（支持 PNG/JPG/TGA/BMP/WEBP/TIFF/GIF/ICO/HEIC/AVIF/JXL/PSD）。", MessageType.Warning);
                return;
            }
            var unsupported = new List<string>();
            int importCount = 0;
            for (int i = 0; i < files.Count; i++)
            {
                string p = files[i];
                if (string.IsNullOrEmpty(p)) continue;
                if (MaskImageIo.IsPsdPath(p))
                {
                    ImportPsdFromFile(p);
                    importCount++;
                }
                else if (MaskImageIo.IsSupportedImageFile(p))
                {
                    // v0.12.10：拖入的图片始终新增独立图层（forceNewLayer=true）；空工程才新建文档。
                    ImportImageFromFile(p, false, true, true);
                    importCount++;
                }
                else
                {
                    string ext = Path.GetExtension(p);
                    unsupported.Add(Path.GetFileName(p) + (string.IsNullOrEmpty(ext) ? "（无扩展名）" : "（" + ext + "）"));
                }
            }
            if (unsupported.Count > 0)
            {
                string list = string.Join("、", unsupported.ToArray());
                if (list.Length > 140) list = list.Substring(0, 140) + "…";
                string msg = "未导入 " + unsupported.Count + " 个文件：" + list + "；格式不支持。支持 PNG/JPG/TGA/BMP/WEBP/TIFF/GIF/ICO/HEIC/AVIF/JXL/PSD（WEBP/HEIC/AVIF/JXL 依赖系统 WIC 解码器）。";
                SetSaveFeedback(msg, MessageType.Warning);
                Debug.LogWarning("[MaskPainter] " + msg);
            }
            else if (importCount == 0)
            {
                SetSaveFeedback("拖入的文件中没有可导入的图片/PSD。", MessageType.Warning);
            }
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
            GUI.Label(new Rect(box.x + 16f, box.y + 42f, box.width - 32f, 42f), "图片：已有工程→新增独立图层（不覆盖当前层，可自由变换）；空工程→以图片新建工程\nPSD：纯 C# 分层导入（保留组/层名/顺序/显隐，文字/形状/智能对象按缓存像素栅格化）", EditorStyles.wordWrappedMiniLabel);
        }
    }
}
