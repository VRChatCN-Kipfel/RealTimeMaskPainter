using System;
using System.Collections.Generic;
using System.IO;
using UnityEditor;
using UnityEngine;
using Yuwanovo.MaskPainter.Psd;

namespace Yuwanovo.MaskPainter
{
    // v0.12.0：PSD 模块与窗口模型之间的桥接（纯 C# PSD 编解码；运行时零 PS 依赖）。
    public sealed partial class RealTimeMaskPainterWindow
    {
        private string _lastPsdImportError = "";

        internal int CurrentFileFormatForDialog
        {
            get { return _currentFileFormat; }
        }

        // ------------------------------------------------------------
        // 导入
        // ------------------------------------------------------------

        private static PsdImportOptions BuildPsdOptions(string absPath, bool existingDocumentHasBase)
        {
            return new PsdImportOptions
            {
                ExistingDocumentHasBase = existingDocumentHasBase,
                SourcePath = absPath,
                IncludeHiddenLayers = true,
                BakeLayerEffects = true,
                AutoDetectBase = true
            };
        }

        private PsdImportResult RunPsdImport(byte[] bytes, PsdImportOptions options, out string error)
        {
            error = "";
            bool cancelled = false;
            if (options == null) options = new PsdImportOptions();
            options.Cancel = () => cancelled;
            options.Progress = (p, msg) =>
            {
                cancelled = EditorUtility.DisplayCancelableProgressBar("PSD 导入", string.IsNullOrEmpty(msg) ? "处理中…" : msg, Mathf.Clamp01(p));
            };
            try
            {
                return PsdCodec.Import(bytes, options);
            }
            catch (OperationCanceledException)
            {
                error = "已取消 PSD 导入。";
                return null;
            }
            catch (PsdException ex)
            {
                error = "PSD 解析失败：" + ex.Message;
                return null;
            }
            catch (Exception ex)
            {
                error = "PSD 导入异常：" + ex.Message;
                return null;
            }
            finally
            {
                EditorUtility.ClearProgressBar();
            }
        }

        /// <summary>由 ImageImport 的 ImportPsdFromFile 调用：解析预览 → 打开导入确认弹窗（强制栅格化清单/底图规则/继续/取消）。</summary>
        private void ImportPsdFileCore(string absolutePath)
        {
            _lastPsdImportError = "";
            if (string.IsNullOrEmpty(absolutePath) || !File.Exists(absolutePath))
            {
                SetSaveFeedback("PSD 文件不存在。", MessageType.Error);
                return;
            }
            // v0.12.11：新一次 PSD 导入开始时清除旧的保存/错误提示，避免旧的“打开工程失败/PSD 失败”残留误导。
            _saveFeedback = "";
            _saveFeedbackType = MessageType.None;
            try
            {
                byte[] bytes = File.ReadAllBytes(absolutePath);
                if (!MaskImageIo.LooksLikePsd(bytes))
                {
                    SetSaveFeedback("不是有效的 PSD 文件（缺少 8BPS 头）。", MessageType.Error);
                    return;
                }
                bool isNewDoc = !HasValidMaskData();
                bool existingHasBase = !isNewDoc && _baseSource != BaseSourceKind.None;
                // 预览：已有文档 → 全部作为图层（Base=null）；新文档 → 自动底图（标记或最底层）。
                var opts = BuildPsdOptions(absolutePath, !isNewDoc);
                string err;
                PsdImportResult preview = RunPsdImport(bytes, opts, out err);
                if (preview == null)
                {
                    SetSaveFeedback(string.IsNullOrEmpty(err) ? "PSD 解析失败。" : err, MessageType.Error);
                    return;
                }
                if (isNewDoc && (preview.Width > MaxMaskSize || preview.Height > MaxMaskSize))
                {
                    SetSaveFeedback("PSD 画布 " + preview.Width + "×" + preview.Height + " 超过当前上限 " + MaxMaskSize + "；请先缩小 PSD 后重试。", MessageType.Error);
                    return;
                }
                MaskPainterPsdImportWindow.Open(this, absolutePath, bytes, Path.GetFileName(absolutePath), preview, isNewDoc, existingHasBase, !isNewDoc ? 1 : 0);
            }
            catch (Exception ex)
            {
                SetSaveFeedback("PSD 导入失败：" + ex.Message, MessageType.Error);
            }
        }

        /// <summary>弹窗确认后调用：按底图策略重新导入（必要时）并写入文档。</summary>
        internal bool ApplyPsdImport(string absolutePath, byte[] bytes, string fileName, int basePolicy, PsdImportResult preview, int previewPolicy, out string error)
        {
            error = "";
            _lastPsdImportError = "";
            bool isNewDoc = !HasValidMaskData();
            try
            {
                PsdImportResult result = preview;
                if (result == null || basePolicy != previewPolicy)
                {
                    PsdImportOptions opts;
                    if (!isNewDoc)
                    {
                        opts = BuildPsdOptions(absolutePath, true);
                    }
                    else if (basePolicy == 1)
                    {
                        opts = BuildPsdOptions(absolutePath, true); // 全部作为图层
                    }
                    else if (basePolicy == 2)
                    {
                        opts = BuildPsdOptions(absolutePath, true); // 全部作为图层，再由前端把最底层提为底图
                    }
                    else
                    {
                        opts = BuildPsdOptions(absolutePath, false); // 自动底图
                    }
                    string err;
                    result = RunPsdImport(bytes, opts, out err);
                    if (result == null)
                    {
                        error = string.IsNullOrEmpty(err) ? "PSD 解析失败。" : err;
                        _lastPsdImportError = error;
                        SetSaveFeedback(error, MessageType.Error);
                        return false;
                    }
                }
                if (isNewDoc && (result.Width > MaxMaskSize || result.Height > MaxMaskSize))
                {
                    error = "PSD 画布 " + result.Width + "×" + result.Height + " 超过当前上限 " + MaxMaskSize + "。";
                    _lastPsdImportError = error;
                    return false;
                }
                // 规则：已有文档导入 / “全部作为图层” / “最底层作底图” 都要求先得到完整图层列表（含被 codec 选为 Base 的层）。
                bool needAllLayers = !isNewDoc || basePolicy == 1 || basePolicy == 2;
                if (needAllLayers) FoldBaseBackIntoRoots(result);
                if (isNewDoc && basePolicy == 2)
                {
                    ExtractBottomRootAsBase(result);
                }
                // v0.12.11：空/无法烘焙的 PSD 明确失败，不能静默“成功导入 0 层”。合并图（MergedComposite）可作为无独立像素层 PSD 的兜底：
                // 新文档自动/最底层作底图 → 作底图；全部作为图层或追加到当前文档 → 生成一个“PSD 合成”像素图层。
                bool baseAvail = result.BaseRgba != null && result.BaseRgba.Length >= result.Width * result.Height * 4;
                bool mergedAvail = result.MergedCompositeRgba != null && result.MergedCompositeRgba.Length >= result.Width * result.Height * 4;
                bool hasLayerPixels = HasPsdPixelLeaf(result.Roots);
                if (!baseAvail && !hasLayerPixels && !mergedAvail)
                {
                    error = "PSD 中没有可导入的像素内容（空 PSD，或仅含空图层/不支持的结构且无合并合成图）。";
                    _lastPsdImportError = error;
                    SetSaveFeedback(error, MessageType.Error);
                    return false;
                }

                string copiedAsset = CopyImportedFile(bytes, fileName, true);
                string displayName = Path.GetFileNameWithoutExtension(fileName);
                if (string.IsNullOrEmpty(displayName)) displayName = "PSD";
                int skipped = 0;
                var warnings = new List<string>();
                if (result.Warnings != null) warnings.AddRange(result.Warnings);
                bool mergedBaseUsed = isNewDoc && result.BaseRgba == null && basePolicy != 1 && !HasPsdPixelLeaf(result.Roots) &&
                    result.MergedCompositeRgba != null && result.MergedCompositeRgba.Length >= result.Width * result.Height * 4;

                if (isNewDoc)
                {
                    ApplyPsdAsNewDocument(result, displayName, copiedAsset, warnings, out skipped, basePolicy);
                }
                else
                {
                    ApplyPsdAppendToCurrent(result, warnings, out skipped, basePolicy);
                }
                string forcedInfo = result.ForcedRasterizations != null && result.ForcedRasterizations.Count > 0 ? ("，强制栅格化 " + result.ForcedRasterizations.Count + " 项") : "";
                string skipInfo = skipped > 0 ? ("，跳过空层 " + skipped + " 个") : "";
                string copyInfo = !string.IsNullOrEmpty(copiedAsset) ? "；PSD 副本 " + copiedAsset : "";
                string depthInfo = result.SourceBitDepth != 8 ? ("；位深 " + result.SourceBitDepth + "-bit → 8-bit") : "";
                string baseInfo = isNewDoc
                    ? (result.Base != null ? "；底图=「" + ShortenName(result.Base.Name, 12) + "」" : (mergedBaseUsed ? "；底图=PSD 合并合成图" : "；无底图（透明底）"))
                    : "；保持现有底图不变，PSD 全部作为图层";
                SetStatus("已导入 PSD「" + fileName + "」：" + result.Width + "×" + result.Height + "，图层 " + result.LayerCount + depthInfo + forcedInfo + skipInfo + baseInfo + copyInfo + "；保留分层未合并。" +
                          (warnings.Count > 0 ? " 警告 " + warnings.Count + " 条（导入报告见控制台/状态）" : ""), warnings.Count > 0 ? MessageType.Warning : MessageType.Info);
                if (warnings.Count > 0)
                {
                    var sb = new System.Text.StringBuilder("[MaskPainter] PSD 导入警告（" + fileName + "）：\n");
                    int max = Mathf.Min(warnings.Count, 30);
                    for (int i = 0; i < max; i++) sb.AppendLine("• " + warnings[i]);
                    if (warnings.Count > max) sb.AppendLine("… 其余 " + (warnings.Count - max) + " 条略");
                    Debug.LogWarning(sb.ToString());
                }
                return true;
            }
            catch (Exception ex)
            {
                error = "PSD 导入失败：" + ex.Message;
                _lastPsdImportError = error;
                SetSaveFeedback(error, MessageType.Error);
                return false;
            }
        }

        /// <summary>把最底层像素根层提为底图（弹窗选择“最底层作底图”时）。</summary>
        private static void FoldBaseBackIntoRoots(PsdImportResult result)
        {
            if (result == null || result.Base == null) return;
            PsdLayer b = result.Base;
            byte[] rgba = result.BaseRgba ?? b.Rgba;
            if (rgba != null && rgba.Length > 0)
            {
                b.Rgba = rgba;
                b.IsGroup = false;
                b.Left = result.BaseLeft;
                b.Top = result.BaseTop;
                b.Right = result.BaseRight;
                b.Bottom = result.BaseBottom;
                if (b.Right <= b.Left || b.Bottom <= b.Top)
                {
                    b.Left = 0; b.Top = 0; b.Right = result.Width; b.Bottom = result.Height;
                }
                b.Visible = true;
                b.Opacity = 255;
                b.BlendModeKey = "norm";
                b.Clipping = false;
                b.IsBaseCandidate = true;
                if (b.LayerId <= 0) b.LayerId = 1;
                if (result.Roots == null) result.Roots = new List<PsdLayer>();
                // Roots 为 top-to-bottom；底图放最底部。
                result.Roots.Add(b);
                if (result.LayerCount > 0) result.LayerCount++;
            }
            result.Base = null;
            result.BaseRgba = null;
            result.BaseLayerId = 0;
            result.HadBaseMarker = false;
        }

        /// <summary>把最底层像素根层提为底图（弹窗选择“最底层作底图”时）。</summary>
        private void ExtractBottomRootAsBase(PsdImportResult result)
        {
            if (result == null || result.Roots == null) return;
            int idx = -1;
            for (int i = result.Roots.Count - 1; i >= 0; i--)
            {
                PsdLayer l = result.Roots[i];
                if (l == null || l.IsGroup || l.Rgba == null || l.Rgba.Length == 0 || l.Width <= 0 || l.Height <= 0) continue;
                idx = i;
                break;
            }
            if (idx < 0) return;
            PsdLayer bottom = result.Roots[idx];
            result.Roots.RemoveAt(idx);
            int W = result.Width, H = result.Height;
            byte[] canvas = new byte[W * H * 4];
            int lw = bottom.Width, lh = bottom.Height;
            float op = Mathf.Clamp01(bottom.Opacity / 255f);
            for (int py = 0; py < lh; py++)
            {
                int cy = bottom.Top + py;
                if (cy < 0 || cy >= H) continue;
                for (int px = 0; px < lw; px++)
                {
                    int cx = bottom.Left + px;
                    if (cx < 0 || cx >= W) continue;
                    int si = (py * lw + px) * 4;
                    int di = (cy * W + cx) * 4;
                    byte a = bottom.Rgba[si + 3];
                    if (a == 0) continue;
                    canvas[di] = bottom.Rgba[si];
                    canvas[di + 1] = bottom.Rgba[si + 1];
                    canvas[di + 2] = bottom.Rgba[si + 2];
                    canvas[di + 3] = (byte)Mathf.Clamp(Mathf.RoundToInt(a * op), 0, 255);
                }
            }
            result.Base = new PsdLayer
            {
                Name = bottom.Name,
                IsGroup = false,
                Visible = true,
                Opacity = 255,
                BlendModeKey = "norm",
                Left = 0, Top = 0, Right = W, Bottom = H,
                Rgba = canvas,
                IsBaseCandidate = true,
                LayerId = bottom.LayerId,
                SourceKind = bottom.SourceKind
            };
            result.BaseRgba = canvas;
            result.BaseLeft = 0; result.BaseTop = 0; result.BaseRight = W; result.BaseBottom = H;
            result.BaseLayerId = bottom.LayerId;
            result.HadBaseMarker = false;
        }

        private static Color32[] ConvertPsdRgbaToHost(byte[] rgba, int w, int h)
        {
            var px = new Color32[w * h];
            if (rgba == null || rgba.Length < w * h * 4) return px;
            for (int y = 0; y < h; y++)
            {
                int srcRow = (h - 1 - y) * w;
                int dstRow = y * w;
                for (int x = 0; x < w; x++)
                {
                    int si = (srcRow + x) * 4;
                    px[dstRow + x] = new Color32(rgba[si], rgba[si + 1], rgba[si + 2], rgba[si + 3]);
                }
            }
            return px;
        }

        private static byte[] ConvertHostRgbaToPsd(Color32[] px, int w, int h)
        {
            var bytes = new byte[w * h * 4];
            if (px == null || px.Length < w * h) return bytes;
            for (int y = 0; y < h; y++)
            {
                int srcRow = (h - 1 - y) * w;
                int dstRow = y * w;
                for (int x = 0; x < w; x++)
                {
                    Color32 c = px[srcRow + x];
                    int di = (dstRow + x) * 4;
                    bytes[di] = c.r; bytes[di + 1] = c.g; bytes[di + 2] = c.b; bytes[di + 3] = c.a;
                }
            }
            return bytes;
        }

        private static string HostBlendToPsd(string hostBlend)
        {
            string k = MaskBlend.NormalizeKey(hostBlend);
            if (k == "pass" || k == "diss") return "norm";
            return k;
        }

        private MaskLayerNode ConvertPsdLayerToHost(PsdLayer pl, int psdW, int psdH, int docW, int docH, int offsetX, int offsetY, List<string> warnings, ref int skipped)
        {
            if (pl == null) return null;
            string nm = string.IsNullOrEmpty(pl.Name) ? "图层" : pl.Name;
            if (pl.IsGroup)
            {
                var g = new MaskLayerNode
                {
                    id = _nextNodeId++,
                    name = nm,
                    isGroup = true,
                    visible = pl.Visible,
                    expanded = true,
                    opacity = 255,
                    blendMode = MaskBlend.Normal,
                    children = new List<MaskLayerNode>(),
                    thumbnailDirty = true
                };
                if (pl.Children != null)
                {
                    for (int i = 0; i < pl.Children.Count; i++)
                    {
                        MaskLayerNode c = ConvertPsdLayerToHost(pl.Children[i], psdW, psdH, docW, docH, offsetX, offsetY, warnings, ref skipped);
                        if (c != null) g.children.Add(c);
                    }
                }
                return g;
            }
            int w = pl.Width, h = pl.Height;
            if (w <= 0 || h <= 0 || pl.Rgba == null || pl.Rgba.Length < w * h * 4)
            {
                skipped++;
                if (warnings != null && warnings.Count < 200) warnings.Add("跳过空图层/无缓存像素层「" + nm + "」");
                return null;
            }
            int destLeft = pl.Left + offsetX;
            int destTop = pl.Top + offsetY;
            int hostY = docH - (destTop + h);
            var node = new MaskLayerNode
            {
                id = _nextNodeId++,
                name = nm,
                isGroup = false,
                visible = pl.Visible,
                expanded = true,
                opacity = Mathf.Clamp(pl.Opacity, 0, 255),
                blendMode = MaskBlend.NormalizeKey(HostBlendToPsd(pl.BlendModeKey)),
                x = destLeft,
                y = hostY,
                w = w,
                h = h,
                pixels = ConvertPsdRgbaToHost(pl.Rgba, w, h),
                thumbnailDirty = true
            };
            return node;
        }

        /// <summary>v0.12.11：PSD 结果树中是否存在可用的像素叶（有 RGBA 缓冲且尺寸有效）。</summary>
        private static bool HasPsdPixelLeaf(List<PsdLayer> roots)
        {
            if (roots == null) return false;
            for (int i = 0; i < roots.Count; i++)
            {
                PsdLayer l = roots[i];
                if (l == null) continue;
                if (l.IsGroup) { if (HasPsdPixelLeaf(l.Children)) return true; }
                else if (l.Rgba != null && l.Width > 0 && l.Height > 0 && l.Rgba.Length >= l.Width * l.Height * 4) return true;
            }
            return false;
        }

        private void ApplyPsdAsNewDocument(PsdImportResult result, string displayName, string copiedAsset, List<string> warnings, out int skipped, int basePolicy = 0)
        {
            skipped = 0;
            int W = result.Width, H = result.Height;
            bool prevSuppress = _suppressRecoveryOnDisable;
            _suppressRecoveryOnDisable = true;
            try
            {
                ClearMask();
                _maskW = W;
                _maskH = H;
                _basePixels = new Color32[W * H];
                if (result.BaseRgba != null && result.BaseRgba.Length >= W * H * 4)
                {
                    _basePixels = ConvertPsdRgbaToHost(result.BaseRgba, W, H);
                }
                else if (basePolicy != 1 && !HasPsdPixelLeaf(result.Roots) && result.MergedCompositeRgba != null && result.MergedCompositeRgba.Length >= W * H * 4)
                {
                    // v0.12.11：无独立像素层（如已合并/扁平化、仅组/调整层）时用 PSD 合并合成图作底图，保证新文档可见。
                    _basePixels = ConvertPsdRgbaToHost(result.MergedCompositeRgba, W, H);
                    if (warnings != null) warnings.Add("PSD 无独立像素图层，已使用合并合成图作为底图。");
                }
                _basePixelsFor = null;
                _baseSource = BaseSourceKind.ImportedImage;
                _targetTexture = null;
                _docName = displayName;
                _currentFilePath = "";
                _currentFileFormat = 0;
                _docKey = "psd:" + (++_docSerial);
                _nextNodeId = 1;
                _nextLayerNumber = 1;
                _nextGroupNumber = 1;
                _nextGradientNumber = 1;
                _layerRoots.Clear();
                if (result.Roots != null)
                {
                    for (int i = 0; i < result.Roots.Count; i++)
                    {
                        MaskLayerNode n = ConvertPsdLayerToHost(result.Roots[i], W, H, W, H, 0, 0, warnings, ref skipped);
                        if (n != null) _layerRoots.Add(n);
                    }
                }
                // v0.12.11：选择“全部作为图层（透明底图）”且 PSD 没有可像素叶时，用合并合成图生成一个可编辑像素图层（不静默丢图）。
                MaskLayerNode firstLeaf = null;
                CollectFirstPixelLeaf(_layerRoots, ref firstLeaf);
                if (firstLeaf == null && basePolicy == 1 && result.MergedCompositeRgba != null && result.MergedCompositeRgba.Length >= W * H * 4)
                {
                    _layerRoots.Add(new MaskLayerNode
                    {
                        id = _nextNodeId++,
                        name = "PSD 合成",
                        isGroup = false,
                        visible = true,
                        expanded = true,
                        opacity = 255,
                        blendMode = MaskBlend.Normal,
                        x = 0, y = 0, w = W, h = H,
                        pixels = ConvertPsdRgbaToHost(result.MergedCompositeRgba, W, H),
                        thumbnailDirty = true
                    });
                    if (result.LayerCount <= 0) result.LayerCount = 1;
                    if (warnings != null) warnings.Add("PSD 无独立像素图层，已使用合并合成图创建一个像素图层「PSD 合成」。");
                }
                if (_layerRoots.Count == 0)
                {
                    var blank = new MaskLayerNode { id = _nextNodeId++, name = "图层 1", x = 0, y = 0, w = W, h = H, pixels = new Color32[W * H], visible = true, expanded = true, thumbnailDirty = true };
                    _layerRoots.Add(blank);
                }
                _nextLayerNumber = Mathf.Max(2, CountLeafLayers() + 1);
                _activeLayer = null;
                CollectFirstPixelLeaf(_layerRoots, ref _activeLayer);
                if (_activeLayer == null)
                {
                    // 全部为空层/分组：补一个透明图层，保证可绘制。
                    var blank = new MaskLayerNode { id = _nextNodeId++, name = "图层 1", x = 0, y = 0, w = W, h = H, pixels = new Color32[W * H], visible = true, expanded = true, thumbnailDirty = true };
                    _layerRoots.Add(blank);
                    _activeLayer = blank;
                }
                _selectedNodes.Clear();
                _selectedNode = _activeLayer;
                _selectionAnchor = _activeLayer;
                if (_activeLayer != null) _selectedNodes.Add(_activeLayer);
                _selection = null; _hasSelection = false; _selectionCount = 0;
                ClearUndoRedoHistory();
                _undoMemoryBytes = 0;
                _undoMemoryEvicted = false;
                _strokeActive = false; _panning = false; _hasLastUv = false; _hoverInCanvas = false;
                _zoom = 1f; _pan = Vector2.zero;
                _layerScroll = 0f;
                _renameUndoPushed = false; _renameUndoNode = null;
                _displayMode = 0;
                _overlayOpacity = 0.5f;
                _showUvWireframe = true;
                _lastSavedAtTime = EditorApplication.timeSinceStartup;
                _lastSavedAtText = NowTimeText();
                _autoSaveText = "";
                _lastAutoSaveTime = EditorApplication.timeSinceStartup;
                _nextAutoSaveCheck = 0;
                _saveFeedback = ""; _saveFeedbackType = MessageType.None;
                _currentRecoveryPath = "";
                if (!string.IsNullOrEmpty(copiedAsset))
                {
                    string absCopy = MaskPainterSettings.ProjectPathToAbsolute(copiedAsset);
                    _currentFilePath = absCopy;
                    _currentFileFormat = 2;
                    _docKey = "psd:" + absCopy;
                    _lastSavedPath = absCopy;
                    _dirty = false;
                    _lastSavedAtText = NowTimeText();
                }
                else
                {
                    _dirty = true;
                    _lastSavedAtTime = -1;
                    _lastSavedAtText = "";
                }
                DestroyAllLayerThumbnails();
                UpdateMaskPreview();
                Repaint();
            }
            finally
            {
                _suppressRecoveryOnDisable = prevSuppress;
            }
        }

        private void ApplyPsdAppendToCurrent(PsdImportResult result, List<string> warnings, out int skipped, int basePolicy = 0)
        {
            skipped = 0;
            if (!HasValidMaskData())
            {
                ApplyPsdAsNewDocument(result, "PSD", "", warnings, out skipped, basePolicy);
                return;
            }
            int docW = _maskW, docH = _maskH;
            int psdW = result.Width, psdH = result.Height;
            int offsetX = (docW - psdW) / 2;
            int offsetY = (docH - psdH) / 2;
            var hostRoots = new List<MaskLayerNode>();
            if (result.Roots != null)
            {
                for (int i = 0; i < result.Roots.Count; i++)
                {
                    MaskLayerNode n = ConvertPsdLayerToHost(result.Roots[i], psdW, psdH, docW, docH, offsetX, offsetY, warnings, ref skipped);
                    if (n != null) hostRoots.Add(n);
                }
            }
            // v0.12.11：无像素叶（扁平化 PSD / 仅空组、调整、空层）但存在合并合成图 → 生成一个“PSD 合成”像素图层，避免追加 0 层却报成功。
            MaskLayerNode appendedLeaf = null;
            CollectFirstPixelLeaf(hostRoots, ref appendedLeaf);
            if (appendedLeaf == null && result.MergedCompositeRgba != null && result.MergedCompositeRgba.Length >= psdW * psdH * 4)
            {
                var mergedLayer = new MaskLayerNode
                {
                    id = _nextNodeId++,
                    name = "PSD 合成",
                    isGroup = false,
                    visible = true,
                    expanded = true,
                    opacity = 255,
                    blendMode = MaskBlend.Normal,
                    x = offsetX,
                    y = offsetY,
                    w = psdW,
                    h = psdH,
                    pixels = ConvertPsdRgbaToHost(result.MergedCompositeRgba, psdW, psdH),
                    thumbnailDirty = true
                };
                hostRoots.Insert(0, mergedLayer);
                if (result.LayerCount <= 0) result.LayerCount = 1;
                if (warnings != null) warnings.Add("PSD 无独立像素图层，已使用合并合成图创建一个像素图层「PSD 合成」。");
            }
            if (hostRoots.Count == 0)
            {
                warnings.Add("PSD 中没有可导入的像素图层。");
                return;
            }
            PushLayerStructureUndo("导入 PSD 图层（" + hostRoots.Count + " 个顶层项）");
            for (int i = hostRoots.Count - 1; i >= 0; i--) _layerRoots.Insert(0, hostRoots[i]);
            MaskLayerNode firstLeaf = null;
            CollectFirstPixelLeaf(hostRoots, ref firstLeaf);
            if (firstLeaf != null)
            {
                _activeLayer = firstLeaf;
                SelectOnly(firstLeaf);
            }
            _dirty = true;
            _saveFeedback = "";
            _saveFeedbackType = MessageType.None;
            MarkEdited();
        }

        private static void CollectFirstPixelLeaf(List<MaskLayerNode> nodes, ref MaskLayerNode found)
        {
            if (found != null || nodes == null) return;
            for (int i = 0; i < nodes.Count; i++)
            {
                MaskLayerNode n = nodes[i];
                if (n == null) continue;
                if (n.isGroup) { CollectFirstPixelLeaf(n.children, ref found); if (found != null) return; }
                else if (HasLayerPixels(n)) { found = n; return; }
            }
        }

        // ------------------------------------------------------------
        // 导出
        // ------------------------------------------------------------

        private PsdLayer ConvertHostLayerToPsd(MaskLayerNode n, int docH, bool keepHidden, ref int nextLayerId)
        {
            if (n == null) return null;
            if (!keepHidden && !n.visible) return null;
            if (n.isGroup)
            {
                var g = new PsdLayer(n.name ?? "分组", true)
                {
                    Visible = n.visible,
                    Opacity = 255,
                    BlendModeKey = "pass",
                    LayerId = nextLayerId++,
                    Left = 0, Top = 0, Right = 0, Bottom = 0,
                    Rgba = null,
                    SourceKind = "Group"
                };
                if (n.children != null)
                {
                    for (int i = 0; i < n.children.Count; i++)
                    {
                        PsdLayer c = ConvertHostLayerToPsd(n.children[i], docH, keepHidden, ref nextLayerId);
                        if (c != null) g.Children.Add(c);
                    }
                }
                return g;
            }
            if (!HasLayerPixels(n)) return null;
            // v0.12.13：工程内“向下剪贴”以原生 PSD 剪贴蒙版写出（像素不预先裁剪；PS 重新打开/再次导入时由 PSD 语义裁剪）。
            bool hostClip = n.clipping && TryFindClipBase(n, out _);
            int left = n.x;
            int top = docH - (n.y + n.h);
            int right = n.x + n.w;
            int bottom = docH - n.y;
            var pl = new PsdLayer(n.name ?? "图层", false)
            {
                Visible = n.visible,
                // v0.12.8：PSD 不支持本插件的独立“填充”；导出时把填充折算进不透明度，保证 PSD 外观一致
                Opacity = Mathf.Clamp(Mathf.RoundToInt(n.opacity * (n.fill / 255f)), 0, 255),
                BlendModeKey = HostBlendToPsd(n.blendMode),
                Left = left,
                Top = top,
                Right = right,
                Bottom = bottom,
                Rgba = ConvertHostRgbaToPsd(n.pixels, n.w, n.h),
                Clipping = hostClip,
                ClippingAlphaApplied = false,
                LayerId = nextLayerId++,
                SourceKind = "Pixel"
            };
            return pl;
        }

        /// <summary>PSD 写出（保存/另存/导出共用）。</summary>
        private bool SavePsdFileCore(string absolutePath, bool setCurrentFile, bool includeBase, bool keepHiddenAndGroups)
        {
            if (!HasValidMaskData() || string.IsNullOrEmpty(absolutePath))
            {
                SetSaveFeedback("当前没有可导出的文档。", MessageType.Warning);
                return false;
            }
            bool cancelled = false;
            try
            {
                absolutePath = Path.GetFullPath(absolutePath);
                EnsureBasePixels();
                int W = _maskW, H = _maskH;
                EditorUtility.DisplayProgressBar("导出 PSD", "准备图层数据…", 0.05f);
                int nextId = 2;
                var req = new PsdExportRequest
                {
                    Width = W,
                    Height = H,
                    // v0.12.3：底图作为默认图层内容时，底图已是普通图层（会随 Roots 导出），不再写独立底图/底图段。
                    IncludeBase = includeBase && !_baseIsLayer && _basePixels != null && _basePixels.Length == W * H,
                    IncludeHidden = keepHiddenAndGroups,
                    MergedHasAlpha = true,
                    MetadataJson = "{\"app\":\"RealTimeMaskPainter\",\"version\":\"" + AppVersionLabel + "\"}",
                    UseRle = true,
                    Progress = (p, msg) => { cancelled = EditorUtility.DisplayCancelableProgressBar("导出 PSD", string.IsNullOrEmpty(msg) ? "写入…" : msg, Mathf.Clamp01(0.1f + p * 0.85f)); },
                    Cancel = () => cancelled
                };
                req.Roots = new List<PsdLayer>();
                for (int i = 0; i < _layerRoots.Count; i++)
                {
                    PsdLayer l = ConvertHostLayerToPsd(_layerRoots[i], H, keepHiddenAndGroups, ref nextId);
                    if (l != null) req.Roots.Add(l);
                }
                int baseId = 1;
                if (req.IncludeBase)
                {
                    req.Base = new PsdLayer("底图", false)
                    {
                        Visible = true,
                        Opacity = 255,
                        BlendModeKey = "norm",
                        Left = 0, Top = 0, Right = W, Bottom = H,
                        Rgba = ConvertHostRgbaToPsd(_basePixels, W, H),
                        LayerId = baseId,
                        IsBaseCandidate = true,
                        SourceKind = "Pixel"
                    };
                    req.BaseLayerId = baseId;
                }
                // 合并合成图（画布裁切；含底图或仅图层；可见层）。
                Color32[] comp = req.IncludeBase ? BuildVisibleCompositePixels(false) : BuildExportPixels(true);
                if (comp != null)
                {
                    req.MergedCompositeRgba = ConvertHostRgbaToPsd(comp, W, H);
                    bool hasAlpha = false;
                    for (int i = 3; i < req.MergedCompositeRgba.Length; i += 4) if (req.MergedCompositeRgba[i] < 255) { hasAlpha = true; break; }
                    req.MergedHasAlpha = hasAlpha;
                }
                byte[] bytes = PsdCodec.Export(req);
                if (bytes == null || bytes.Length == 0) throw new Exception("PSD 写出结果为空。");
                AtomicWriteAllBytes(absolutePath, bytes);
                RefreshAssetDatabaseIfInsideProject(absolutePath);
                ApplyPsdSaveSuccess(absolutePath, setCurrentFile);
                return true;
            }
            catch (OperationCanceledException)
            {
                SetSaveFeedback("已取消 PSD 写出。", MessageType.Info);
                return false;
            }
            catch (PsdException ex)
            {
                SetSaveFeedback("PSD 导出失败：" + ex.Message, MessageType.Error);
                return false;
            }
            catch (Exception ex)
            {
                SetSaveFeedback("PSD 导出失败：" + ex.Message, MessageType.Error);
                return false;
            }
            finally
            {
                EditorUtility.ClearProgressBar();
            }
        }
    }
}
