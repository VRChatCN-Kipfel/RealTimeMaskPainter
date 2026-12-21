using System;
using System.Collections.Generic;
using UnityEditor;
using UnityEngine;

namespace Yuwanovo.MaskPainter
{
    // v0.12.1：PS 式自由变换（Ctrl+T / 导入图片后自动进入）。
    // - 四角/边手柄缩放（Shift 等比）、角外侧拖动旋转（Shift 吸附 15°）、框内拖动移动
    // - 支持多选图层/分组同时变换（统一包围盒；各自重采样；其他图层/底图不动）
    // - 变换过程中画布与场景实时预览同步刷新（GPU shader 按层逆变换采样 / CPU 回退）
    // - Enter 确认 / Esc 取消；确认后像素栅格化到各层；保留画布外像素（bounds 可超出画布，不裁切）
    public sealed partial class RealTimeMaskPainterWindow
    {
        private const float TransformOverlayHeight = 36f;

        private enum TransformHandle
        {
            None = 0, TL, TR, BR, BL, T, R, B, L
        }

        private enum TransformDragMode
        {
            None = 0, Move, Scale, Rotate
        }

        private MaskLayerNode _transformLayer;
        private bool _transformIsNewLayer;
        private readonly List<MaskLayerNode> _transformLayers = new List<MaskLayerNode>();
        private List<TransformLayerSnapshot> _transformSnapshots = new List<TransformLayerSnapshot>();
        private List<TransformLayerSnapshot> _transformCancelSnapshots = new List<TransformLayerSnapshot>();
        private List<TransformLayerSnapshot> _transformUndoSnapshots = new List<TransformLayerSnapshot>();
        private float _transformUnionOrigCX, _transformUnionOrigCY, _transformUnionOrigW, _transformUnionOrigH;
        private double _transformPreviewLastUpdate = -10.0;
        private bool _transformPreviewDirty;
        private bool _transformImportIntoLayer;
        private Color32[] _transformOrigPixels;
        private int _transformOrigX, _transformOrigY, _transformOrigW, _transformOrigH;
        private int _transformOrigOpacity = 255;
        private string _transformOrigBlend = MaskBlend.Normal;
        private float _transformCenterX, _transformCenterY, _transformW, _transformH, _transformAngle;
        private Texture2D _transformSourceTex;
        private TransformDragMode _transformDragMode;
        private TransformHandle _transformDragHandle;
        private Vector2 _transformStartMouseCanvas;
        private float _transformStartCX, _transformStartCY, _transformStartW, _transformStartH, _transformStartAngle;
        private bool _transformDragMoved;
        private MaskLayerNode _transformNewRestoreActive;
        private MaskLayerNode _transformNewRestoreSelected;
        private MaskLayerNode _transformNewRestoreAnchor;
        private List<MaskLayerNode> _transformNewRestoreSet;
        private int _transformNewRestoreGradientNumber;

        private sealed class TransformLayerSnapshot
        {
            public MaskLayerNode layer;
            public Color32[] pixels;
            public int x, y, w, h;
            public int opacity = 255;
            public int fill = 255;
            public string blend = MaskBlend.Normal;
            public bool hasPixels;
        }

        private sealed class TransformLayerPlan
        {
            public TransformLayerSnapshot snap;
            public int nx, ny, nw, nh;
            public Color32[] result;
        }

        private bool IsTransformLayer(MaskLayerNode n)
        {
            return _transformActive && n != null && _transformLayers.Contains(n);
        }

        /// <summary>空层判定：无像素缓冲或所有像素 alpha=0（新建图层通常是画布大小的全透明缓冲）。</summary>
        private static bool IsLayerEffectivelyEmpty(MaskLayerNode n)
        {
            if (!HasLayerPixels(n)) return true;
            Color32[] px = n.pixels;
            for (int i = 0; i < px.Length; i++)
            {
                if (px[i].a != 0) return false;
            }
            return true;
        }

        private TransformLayerSnapshot CaptureTransformSnapshot(MaskLayerNode layer)
        {
            var s = new TransformLayerSnapshot
            {
                layer = layer,
                x = layer.x, y = layer.y, w = layer.w, h = layer.h,
                opacity = layer.opacity,
                fill = layer.fill,
                blend = layer.blendMode,
                hasPixels = HasLayerPixels(layer)
            };
            if (s.hasPixels) s.pixels = (Color32[])layer.pixels.Clone();
            return s;
        }

        private bool RestoreTransformSnapshot(TransformLayerSnapshot s)
        {
            if (s == null || s.layer == null || !ContainsNode(_layerRoots, s.layer)) return false;
            s.layer.x = s.x; s.layer.y = s.y;
            s.layer.w = s.w; s.layer.h = s.h;
            s.layer.pixels = s.pixels;
            s.layer.opacity = s.opacity;
            s.layer.fill = s.fill;
            s.layer.blendMode = s.blend;
            s.layer.thumbnailDirty = true;
            s.layer.pixelVersion++;
            return true;
        }

        private void ClearTransformLists()
        {
            _transformLayers.Clear();
            _transformSnapshots = new List<TransformLayerSnapshot>();
            _transformCancelSnapshots = new List<TransformLayerSnapshot>();
            _transformUndoSnapshots = new List<TransformLayerSnapshot>();
            _transformImportIntoLayer = false;
            _transformPreviewDirty = false;
        }

        /// <summary>把选中项展开为可变换像素层（分组递归展开全部像素子层；跳过空层；保持显示顺序）。</summary>
        private List<MaskLayerNode> CollectTransformableLayers()
        {
            var result = new List<MaskLayerNode>();
            var seen = new HashSet<MaskLayerNode>();
            List<MaskLayerNode> top = GetTopLevelSelectionInDisplayOrder();
            if (top.Count == 0 && _activeLayer != null) top.Add(_activeLayer);
            for (int i = 0; i < top.Count; i++)
            {
                CollectTransformableRecursive(top[i], result, seen);
            }
            // 注意：仅在“没有选择”时回退 active（见上）；已有选择但选中项全为空层/空分组时返回空，
            // 绝不把未选中的 active 图层卷进变换（保证“其他图层不动”）。
            return result;
        }

        private void CollectTransformableRecursive(MaskLayerNode node, List<MaskLayerNode> result, HashSet<MaskLayerNode> seen)
        {
            if (node == null || !ContainsNode(_layerRoots, node)) return;
            if (node.isGroup)
            {
                if (node.children != null)
                {
                    for (int i = 0; i < node.children.Count; i++) CollectTransformableRecursive(node.children[i], result, seen);
                }
                return;
            }
            if (HasLayerPixels(node) && !IsLayerEffectivelyEmpty(node) && seen.Add(node)) result.Add(node);
        }

        /// <summary>当前某变换层在其原包围盒坐标系下的目标中心/尺寸（由统一包围盒变换推导）。</summary>
        private void GetLayerTransformTarget(TransformLayerSnapshot s, float unionCX, float unionCY, float unionW, float unionH, float unionAngle,
            out float tx, out float ty, out float tw, out float th)
        {
            float sx = unionW / Mathf.Max(0.001f, _transformUnionOrigW);
            float sy = unionH / Mathf.Max(0.001f, _transformUnionOrigH);
            float dx = (s.x + s.w * 0.5f) - _transformUnionOrigCX;
            float dy = (s.y + s.h * 0.5f) - _transformUnionOrigCY;
            float rad = unionAngle * Mathf.Deg2Rad;
            float c = Mathf.Cos(rad), sn = Mathf.Sin(rad);
            float lx = dx * sx, ly = dy * sy;
            tx = unionCX + lx * c - ly * sn;
            ty = unionCY + lx * sn + ly * c;
            tw = Mathf.Max(1f, s.w * sx);
            th = Mathf.Max(1f, s.h * sy);
        }

        private void ComputeLayerTargetBounds(TransformLayerSnapshot s, out int minX, out int minY, out int maxX, out int maxY,
            out float tx, out float ty, out float tw, out float th, out bool axisAligned, out bool integerRect)
        {
            GetLayerTransformTarget(s, _transformCenterX, _transformCenterY, _transformW, _transformH, _transformAngle, out tx, out ty, out tw, out th);
            float hw = tw * 0.5f, hh = th * 0.5f;
            float rad = _transformAngle * Mathf.Deg2Rad;
            float c = Mathf.Cos(rad), sn = Mathf.Sin(rad);
            float[] lxs = { -hw, hw, hw, -hw };
            float[] lys = { hh, hh, -hh, -hh };
            float x0 = float.MaxValue, x1 = float.MinValue, y0 = float.MaxValue, y1 = float.MinValue;
            for (int i = 0; i < 4; i++)
            {
                float wx = tx + lxs[i] * c - lys[i] * sn;
                float wy = ty + lxs[i] * sn + lys[i] * c;
                if (wx < x0) x0 = wx; if (wx > x1) x1 = wx;
                if (wy < y0) y0 = wy; if (wy > y1) y1 = wy;
            }
            axisAligned = Mathf.Abs(Mathf.DeltaAngle(_transformAngle, 0f)) < 0.01f || Mathf.Abs(Mathf.Abs(Mathf.DeltaAngle(_transformAngle, 0f)) - 180f) < 0.01f;
            integerRect = Mathf.Abs(tx - Mathf.Round(tx)) < 0.01f && Mathf.Abs(ty - Mathf.Round(ty)) < 0.01f &&
                          Mathf.Abs(tw - Mathf.Round(tw)) < 0.01f && Mathf.Abs(th - Mathf.Round(th)) < 0.01f;
            int margin = (axisAligned && integerRect) ? 0 : 1;
            minX = Mathf.FloorToInt(x0) - margin;
            minY = Mathf.FloorToInt(y0) - margin;
            maxX = Mathf.CeilToInt(x1) + margin;
            maxY = Mathf.CeilToInt(y1) + margin;
        }

        private bool TryFindTransformSnapshot(MaskLayerNode n, out TransformLayerSnapshot snap)
        {
            snap = null;
            if (!_transformActive || n == null || _transformSnapshots == null) return false;
            for (int i = 0; i < _transformSnapshots.Count; i++)
            {
                if (_transformSnapshots[i] != null && _transformSnapshots[i].layer == n) { snap = _transformSnapshots[i]; return true; }
            }
            return false;
        }

        /// <summary>变换中的图层：按当前统一变换，把源像素逆采样到画布坐标 (canvasX, canvasY)（双线性 + 预乘 alpha）。</summary>
        private bool TryGetTransformSample(MaskLayerNode n, float canvasX, float canvasY, out Color32 c)
        {
            c = new Color32(0, 0, 0, 0);
            TransformLayerSnapshot snap;
            if (!TryFindTransformSnapshot(n, out snap) || snap == null || !snap.hasPixels || snap.pixels == null) return false;
            float tx, ty, tw, th;
            GetLayerTransformTarget(snap, _transformCenterX, _transformCenterY, _transformW, _transformH, _transformAngle, out tx, out ty, out tw, out th);
            float dx = canvasX - tx, dy = canvasY - ty;
            float rad = -_transformAngle * Mathf.Deg2Rad;
            float cs = Mathf.Cos(rad), sn = Mathf.Sin(rad);
            float lx = dx * cs - dy * sn;
            float ly = dx * sn + dy * cs;
            float u = lx / Mathf.Max(0.001f, tw) + 0.5f;
            float v = ly / Mathf.Max(0.001f, th) + 0.5f;
            if (u < -0.002f || u > 1.002f || v < -0.002f || v > 1.002f) return false;
            return SampleFlatBilinear(snap.pixels, snap.w, snap.h, u, v, out c);
        }

        /// <summary>合成采样：变换中的图层按实时变换采样；其余图层按画布坐标直接取像素。</summary>
        private bool TryGetCompositingPixel(MaskLayerNode n, int cx, int cy, out Color32 c)
        {
            if (_transformActive && n != null && _transformLayers.Contains(n))
            {
                return TryGetTransformSample(n, cx + 0.5f, cy + 0.5f, out c);
            }
            return TryGetLayerPixel(n, cx, cy, out c);
        }

        /// <summary>供 GPU 合成的每层实时变换参数（源层原 bounds；目标中心/尺寸/角度由统一包围盒推导）。</summary>
        private bool TryGetLayerPreviewTransform(MaskLayerNode n, out float tx, out float ty, out float tw, out float th, out float angle)
        {
            tx = ty = tw = th = angle = 0f;
            TransformLayerSnapshot snap;
            if (!TryFindTransformSnapshot(n, out snap) || snap == null || !snap.hasPixels) return false;
            GetLayerTransformTarget(snap, _transformCenterX, _transformCenterY, _transformW, _transformH, _transformAngle, out tx, out ty, out tw, out th);
            angle = _transformAngle;
            return true;
        }

        private bool TryGetTransformedLayerBounds(MaskLayerNode n, out int minX, out int minY, out int maxX, out int maxY)
        {
            minX = minY = maxX = maxY = 0;
            TransformLayerSnapshot snap;
            if (!TryFindTransformSnapshot(n, out snap) || snap == null || !snap.hasPixels) return false;
            float tx, ty, tw, th;
            bool aa, ir;
            ComputeLayerTargetBounds(snap, out minX, out minY, out maxX, out maxY, out tx, out ty, out tw, out th, out aa, out ir);
            return true;
        }

        /// <summary>预览 bbox 纳入变换层的实时目标范围（原 bounds 不再计入）。</summary>
        private void ExpandPreviewBoundsWithTransforms(ref int minX, ref int minY, ref int maxX, ref int maxY)
        {
            if (!_transformActive || _transformSnapshots == null) return;
            for (int i = 0; i < _transformSnapshots.Count; i++)
            {
                TransformLayerSnapshot s = _transformSnapshots[i];
                if (s == null || !s.hasPixels || s.layer == null) continue;
                float tx, ty, tw, th;
                bool aa, ir;
                int x0, y0, x1, y1;
                ComputeLayerTargetBounds(s, out x0, out y0, out x1, out y1, out tx, out ty, out tw, out th, out aa, out ir);
                minX = Math.Min(minX, x0);
                minY = Math.Min(minY, y0);
                maxX = Math.Max(maxX, x1);
                maxY = Math.Max(maxY, y1);
            }
        }

        /// <summary>拖动变换时刷新画布合成预览与场景实时预览（约 30ms 节流；松手/确认时强制刷新）。</summary>
        private void UpdateTransformLivePreview(bool force)
        {
            if (!_transformActive) return;
            double now = EditorApplication.timeSinceStartup;
            if (!force && now - _transformPreviewLastUpdate < 0.033)
            {
                _transformPreviewDirty = true;
                return;
            }
            _transformPreviewLastUpdate = now;
            _transformPreviewDirty = false;
            UpdateMaskPreview();
        }

        internal bool IsTransforming
        {
            get { return _transformActive; }
        }

        private static readonly Color TransformBorderColor = new Color(0.35f, 0.78f, 1f, 0.98f);
        private static readonly Color TransformHandleFill = new Color(0.96f, 0.98f, 1f, 1f);
        private static readonly Color TransformHandleEdge = new Color(0.06f, 0.12f, 0.2f, 1f);

        // ------------------------------------------------------------
        // 开始 / 结束
        // ------------------------------------------------------------

        private void ToggleTransform()
        {
            if (_transformActive)
            {
                ConfirmTransform();
                return;
            }
            if (!HasValidMaskData())
            {
                SetStatus("自由变换：请先打开文档并选中至少一个像素图层或分组。", MessageType.Warning);
                return;
            }
            List<MaskLayerNode> layers = CollectTransformableLayers();
            if (layers.Count == 0)
            {
                SetStatus("自由变换：当前选中项没有可变换的像素图层（空层/空分组不能变换；可多选图层或分组同时变换）。", MessageType.Warning);
                return;
            }
            BeginTransformForSelection(layers);
        }

        /// <summary>Ctrl+T / 工具栏：变换当前选中的全部像素图层/分组（统一包围盒；单层与旧行为一致）。</summary>
        private void BeginTransformForSelection(List<MaskLayerNode> layers)
        {
            if (layers == null || layers.Count == 0) return;
            var snaps = new List<TransformLayerSnapshot>();
            for (int i = 0; i < layers.Count; i++)
            {
                if (layers[i] != null && !layers[i].isGroup && HasLayerPixels(layers[i])) snaps.Add(CaptureTransformSnapshot(layers[i]));
            }
            if (snaps.Count == 0) return;
            var snapLayers = new List<MaskLayerNode>();
            for (int i = 0; i < snaps.Count; i++) snapLayers.Add(snaps[i].layer);
            BeginTransformCore(snapLayers, snaps, snaps, snaps, false, false, null, null, null, null, 0);
        }

        /// <summary>导入图片到已有图层后的进入变换（新层路径）：保留旧签名兼容调用；取消时移除该新层并回退结构撤销。</summary>
        private bool BeginTransformForLayer(MaskLayerNode layer, bool isNewLayer, bool allowExisting,
            MaskLayerNode restoreActive, MaskLayerNode restoreSelected, List<MaskLayerNode> restoreSet, int restoreGradientNumber)
        {
            if (layer == null || layer.isGroup || !HasLayerPixels(layer)) return false;
            if (_transformActive) ConfirmTransform();
            if (!isNewLayer && !allowExisting) return false;
            var snap = CaptureTransformSnapshot(layer);
            var snaps = new List<TransformLayerSnapshot> { snap };
            var layers = new List<MaskLayerNode> { layer };
            var cancels = new List<TransformLayerSnapshot>(); // isNewLayer：取消时直接移除新层并撤销结构
            var undos = new List<TransformLayerSnapshot>();   // 新层的撤销由结构撤销承担
            BeginTransformCore(layers, snaps, cancels, undos, isNewLayer, false, restoreActive, restoreSelected, restoreSet, restoreSelected, restoreGradientNumber);
            return true;
        }

        /// <summary>
        /// 把图片作为「选中图层」的底图载入并立即进入自由变换：
        /// - 空层：图片按原尺寸居中直接作为该层图像；
        /// - 已有内容：图片铺在该层原内容下方（原内容保留在上层），只影响该层，其它图层不动；
        /// - 取消：恢复导入前；确认：一次撤销可回到导入前（含载入 + 变换）。
        /// </summary>
        private bool BeginTransformImportIntoLayer(MaskLayerNode target, Color32[] imagePixels, int imgW, int imgH)
        {
            if (target == null || target.isGroup || imagePixels == null || imgW <= 0 || imgH <= 0 || imagePixels.Length != imgW * imgH) return false;
            if (!HasValidMaskData()) return false;
            if (_transformActive) ConfirmTransform();
            TransformLayerSnapshot preImport = CaptureTransformSnapshot(target);
            int ix = Mathf.FloorToInt((_maskW - imgW) * 0.5f);
            int iy = Mathf.FloorToInt((_maskH - imgH) * 0.5f);
            bool targetEmpty = !preImport.hasPixels || IsLayerEffectivelyEmpty(target);
            if (targetEmpty)
            {
                target.x = ix;
                target.y = iy;
                target.w = imgW;
                target.h = imgH;
                target.pixels = (Color32[])imagePixels.Clone();
            }
            else
            {
                int ux0 = Mathf.Min(target.x, ix);
                int uy0 = Mathf.Min(target.y, iy);
                int ux1 = Mathf.Max(target.x + target.w, ix + imgW);
                int uy1 = Mathf.Max(target.y + target.h, iy + imgH);
                int uw = Mathf.Max(1, ux1 - ux0), uh = Mathf.Max(1, uy1 - uy0);
                if ((long)uw * uh > 120000000L)
                {
                    SetSaveFeedback("图片作为底图失败：与原图层合并后尺寸过大（" + uw + "×" + uh + "）。", MessageType.Error);
                    return false;
                }
                Color32[] origPixels = target.pixels;
                int ox = target.x, oy = target.y, ow = target.w, oh = target.h;
                var merged = new Color32[uw * uh];
                for (int y = 0; y < uh; y++)
                {
                    for (int x = 0; x < uw; x++)
                    {
                        int cx = ux0 + x, cy = uy0 + y;
                        Color32 under = new Color32(0, 0, 0, 0);
                        if (cx >= ix && cy >= iy && cx < ix + imgW && cy < iy + imgH)
                            under = imagePixels[(cy - iy) * imgW + (cx - ix)];
                        Color32 over = new Color32(0, 0, 0, 0);
                        if (cx >= ox && cy >= oy && cx < ox + ow && cy < oy + oh)
                            over = origPixels[(cy - oy) * ow + (cx - ox)];
                        if (over.a == 0) { merged[y * uw + x] = under; continue; }
                        if (under.a == 0 || over.a == 255) { merged[y * uw + x] = over; continue; }
                        // 原内容 over 图片（保留原内容在上层；图片作为该层底图）
                        float ta = over.a / 255f, ba = under.a / 255f;
                        float outA = ta + ba * (1f - ta);
                        float r = (over.r / 255f * ta + under.r / 255f * ba * (1f - ta)) / outA;
                        float g = (over.g / 255f * ta + under.g / 255f * ba * (1f - ta)) / outA;
                        float b = (over.b / 255f * ta + under.b / 255f * ba * (1f - ta)) / outA;
                        merged[y * uw + x] = new Color32(
                            (byte)Mathf.Clamp(Mathf.RoundToInt(Mathf.Clamp01(r) * 255f), 0, 255),
                            (byte)Mathf.Clamp(Mathf.RoundToInt(Mathf.Clamp01(g) * 255f), 0, 255),
                            (byte)Mathf.Clamp(Mathf.RoundToInt(Mathf.Clamp01(b) * 255f), 0, 255),
                            (byte)Mathf.Clamp(Mathf.RoundToInt(Mathf.Clamp01(outA) * 255f), 0, 255));
                    }
                }
                target.x = ux0; target.y = uy0; target.w = uw; target.h = uh;
                target.pixels = merged;
            }
            target.thumbnailDirty = true;
            target.pixelVersion++;
            TransformLayerSnapshot postImport = CaptureTransformSnapshot(target);
            _activeLayer = target;
            SelectOnly(target);
            var snaps = new List<TransformLayerSnapshot> { postImport };
            var cancels = new List<TransformLayerSnapshot> { preImport };
            var undos = new List<TransformLayerSnapshot> { preImport };
            BeginTransformCore(new List<MaskLayerNode> { target }, snaps, cancels, undos, false, true, null, null, null, null, 0);
            SetStatus("已把图片作为选中图层「" + ShortenName(target.name, 12) + "」的底图并进入自由变换（其他图层不动；Enter 确认 / Esc 取消；取消恢复导入前，确认后 Alt+Z 一步撤销）。", MessageType.Info);
            return true;
        }

        private void BeginTransformCore(List<MaskLayerNode> layers, List<TransformLayerSnapshot> snapshots,
            List<TransformLayerSnapshot> cancelSnapshots, List<TransformLayerSnapshot> undoSs,
            bool isNewLayer, bool importIntoLayer,
            MaskLayerNode restoreActive, MaskLayerNode restoreSelected, List<MaskLayerNode> restoreSet, MaskLayerNode restoreAnchor, int restoreGradientNumber)
        {
            if (snapshots == null || snapshots.Count == 0) return;
            if (_transformActive) ConfirmTransform();
            ClearTransformLists();
            _transformIsNewLayer = isNewLayer;
            _transformImportIntoLayer = importIntoLayer;
            _transformSnapshots = snapshots;
            _transformCancelSnapshots = cancelSnapshots ?? new List<TransformLayerSnapshot>();
            _transformUndoSnapshots = undoSs ?? new List<TransformLayerSnapshot>();
            for (int i = 0; i < layers.Count; i++)
            {
                if (layers[i] != null && !_transformLayers.Contains(layers[i])) _transformLayers.Add(layers[i]);
            }

            // 统一包围盒（取所有快照层的原 bounds 并集）
            int minX = int.MaxValue, minY = int.MaxValue, maxX = int.MinValue, maxY = int.MinValue;
            for (int i = 0; i < snapshots.Count; i++)
            {
                TransformLayerSnapshot s = snapshots[i];
                if (s == null || !s.hasPixels) continue;
                minX = Math.Min(minX, s.x); minY = Math.Min(minY, s.y);
                maxX = Math.Max(maxX, s.x + s.w); maxY = Math.Max(maxY, s.y + s.h);
            }
            if (minX == int.MaxValue) return;
            float unionW = Mathf.Max(1f, maxX - minX), unionH = Mathf.Max(1f, maxY - minY);
            _transformUnionOrigW = unionW;
            _transformUnionOrigH = unionH;
            _transformUnionOrigCX = (minX + maxX) * 0.5f;
            _transformUnionOrigCY = (minY + maxY) * 0.5f;
            _transformCenterX = _transformUnionOrigCX;
            _transformCenterY = _transformUnionOrigCY;
            _transformW = unionW;
            _transformH = unionH;
            _transformAngle = 0f;
            _transformDragMode = TransformDragMode.None;
            _transformDragHandle = TransformHandle.None;
            _transformDragMoved = false;
            _panning = false;
            _strokeActive = false;
            _hasLastUv = false;
            _transformNewRestoreActive = restoreActive;
            _transformNewRestoreSelected = restoreSelected;
            _transformNewRestoreAnchor = restoreAnchor ?? restoreSelected;
            _transformNewRestoreSet = restoreSet;
            _transformNewRestoreGradientNumber = restoreGradientNumber;
            _transformPreviewDirty = false;
            _transformPreviewLastUpdate = EditorApplication.timeSinceStartup - 1.0;

            MaskLayerNode lead = _activeLayer != null && _transformLayers.Contains(_activeLayer) ? _activeLayer : _transformLayers[0];
            _transformLayer = lead;
            for (int i = 0; i < snapshots.Count; i++)
            {
                if (snapshots[i] != null && snapshots[i].layer == lead)
                {
                    _transformOrigPixels = snapshots[i].pixels;
                    _transformOrigX = snapshots[i].x; _transformOrigY = snapshots[i].y;
                    _transformOrigW = snapshots[i].w; _transformOrigH = snapshots[i].h;
                    _transformOrigOpacity = snapshots[i].opacity;
                    _transformOrigBlend = snapshots[i].blend;
                    break;
                }
            }
            if (_transformSourceTex != null) { DestroyImmediate(_transformSourceTex); _transformSourceTex = null; }

            _transformActive = true;
            _activeLayer = lead;
            UpdateMaskPreview();
            int n = _transformLayers.Count;
            SetStatus(n > 1
                ? "自由变换 " + n + " 项：拖动角/边缩放（Shift 等比）、角外侧旋转（Shift 15°）、框内移动；Enter 确认 / Esc 取消。变换中画布与场景实时预览同步；其他图层不动。"
                : "自由变换：拖动角/边手柄缩放（Shift 等比）；角外侧拖动旋转（Shift 吸附 15°）；框内拖动移动；Enter 确认 / Esc 取消。变换中画布与场景实时预览同步。", MessageType.Info);
            Repaint();
        }

        private void EndTransformState()
        {
            _transformActive = false;
            _transformDragMode = TransformDragMode.None;
            _transformDragHandle = TransformHandle.None;
            _panning = false;
            _transformLayer = null;
            _transformIsNewLayer = false;
            _transformOrigPixels = null;
            if (_transformSourceTex != null) { DestroyImmediate(_transformSourceTex); _transformSourceTex = null; }
            ClearTransformLists();
        }

        private bool ResampleTransformLayerPixels(TransformLayerSnapshot s, float tx, float ty, float tw, float th, float angle,
            int nx, int ny, int nw, int nh, out Color32[] result)
        {
            result = null;
            if (s == null || s.pixels == null || s.w <= 0 || s.h <= 0 || s.pixels.Length != s.w * s.h) return false;
            float[] cx = new float[4], cy = new float[4];
            float hw = tw * 0.5f, hh = th * 0.5f;
            float rad = angle * Mathf.Deg2Rad;
            float c = Mathf.Cos(rad), sn = Mathf.Sin(rad);
            float[] lxs = { -hw, hw, hw, -hw };
            float[] lys = { hh, hh, -hh, -hh };
            for (int i = 0; i < 4; i++)
            {
                cx[i] = tx + lxs[i] * c - lys[i] * sn;
                cy[i] = ty + lxs[i] * sn + lys[i] * c;
            }
            // 目标 bbox 由调用方给出；重新采样（GPU 优先，CPU 回退；与旧单层实现同公式）
            if (GpuPreferFor(1, nw, nh))
            {
                string gerr;
                if (MaskGpuCompositor.ResampleTransform(s.pixels, s.w, s.h, nx, ny, nw, nh, tx, ty, tw, th, angle, out result, out gerr))
                {
                    return result != null && result.Length == nw * nh;
                }
                result = null;
            }
            result = new Color32[nw * nh];
            float cosA = Mathf.Cos(-angle * Mathf.Deg2Rad);
            float sinA = Mathf.Sin(-angle * Mathf.Deg2Rad);
            float invW = 1f / Mathf.Max(0.001f, tw);
            float invH = 1f / Mathf.Max(0.001f, th);
            for (int y = 0; y < nh; y++)
            {
                float py = ny + y + 0.5f - ty;
                for (int x = 0; x < nw; x++)
                {
                    float px = nx + x + 0.5f - tx;
                    float lx = px * cosA - py * sinA;
                    float ly = px * sinA + py * cosA;
                    float u = lx * invW + 0.5f;
                    float v = ly * invH + 0.5f;
                    if (u < -0.002f || u > 1.002f || v < -0.002f || v > 1.002f)
                    {
                        result[y * nw + x] = new Color32(0, 0, 0, 0);
                        continue;
                    }
                    Color32 sample;
                    if (SampleFlatBilinear(s.pixels, s.w, s.h, u, v, out sample)) result[y * nw + x] = sample;
                    else result[y * nw + x] = new Color32(0, 0, 0, 0);
                }
            }
            return true;
        }

        private UndoState BuildTransformUndoState(List<TransformLayerSnapshot> snaps, string label)
        {
            var state = new UndoState { label = label };
            state.pixelSnapshots = new List<TransformLayerSnapshot>();
            if (snaps != null)
            {
                for (int i = 0; i < snaps.Count; i++)
                {
                    TransformLayerSnapshot s = snaps[i];
                    if (s == null || s.layer == null) continue;
                    state.pixelSnapshots.Add(new TransformLayerSnapshot
                    {
                        layer = s.layer, pixels = s.pixels, x = s.x, y = s.y, w = s.w, h = s.h,
                        opacity = s.opacity, blend = s.blend, hasPixels = s.hasPixels
                    });
                }
            }
            return state;
        }

        private void ConfirmTransform()
        {
            if (!_transformActive || _transformSnapshots == null || _transformSnapshots.Count == 0) return;
            float tfCX = _transformCenterX, tfCY = _transformCenterY, tfW = _transformW, tfH = _transformH, tfAngle = _transformAngle;
            bool isNew = _transformIsNewLayer;
            bool importInto = _transformImportIntoLayer;
            MaskLayerNode lead = _transformLayer;
            var plans = new List<TransformLayerPlan>();
            long totalAll = 0;
            for (int i = 0; i < _transformSnapshots.Count; i++)
            {
                TransformLayerSnapshot s = _transformSnapshots[i];
                if (s == null || s.layer == null || !s.hasPixels) continue;
                int minX, minY, maxX, maxY;
                float tx, ty, tw, th;
                bool axisAligned, integerRect;
                ComputeLayerTargetBounds(s, out minX, out minY, out maxX, out maxY, out tx, out ty, out tw, out th, out axisAligned, out integerRect);
                int nx = minX, ny = minY, nw = Mathf.Max(1, maxX - minX), nh = Mathf.Max(1, maxY - minY);
                long total = (long)nw * nh;
                if (total > 120000000L || totalAll + total > 160000000L)
                {
                    SetSaveFeedback("自由变换失败：结果尺寸过大（" + nw + "×" + nh + "；多图层合计约 " + (totalAll + total) / 1000000 + "M 像素）。", MessageType.Error);
                    return;
                }
                totalAll += total;
                Color32[] res;
                if (!ResampleTransformLayerPixels(s, tx, ty, tw, th, tfAngle, nx, ny, nw, nh, out res))
                {
                    SetSaveFeedback("自由变换失败：图层「" + s.layer.name + "」重采样失败。", MessageType.Error);
                    return;
                }
                plans.Add(new TransformLayerPlan { snap = s, nx = nx, ny = ny, nw = nw, nh = nh, result = res });
            }
            if (plans.Count == 0)
            {
                CancelTransform();
                return;
            }

            // 记录变换前（或图片载入前）状态：一次撤销恢复全部受影响图层。
            if (!isNew && _transformUndoSnapshots != null && _transformUndoSnapshots.Count > 0)
            {
                string label = importInto ? "载入图片到底图并变换「" + ShortenName(lead != null ? lead.name : "图层", 10) + "」"
                    : (plans.Count > 1 ? "自由变换（" + plans.Count + " 项）" : "自由变换「" + ShortenName(lead != null ? lead.name : "图层", 10) + "」");
                PushUndoState(BuildTransformUndoState(_transformUndoSnapshots, label));
            }

            // 先应用 lead 再其它；全部成功后结束变换状态。
            for (int i = 0; i < plans.Count; i++)
            {
                TransformLayerPlan p = plans[i];
                MaskLayerNode layer = p.snap.layer;
                layer.x = p.nx; layer.y = p.ny; layer.w = p.nw; layer.h = p.nh;
                layer.pixels = p.result;
                layer.opacity = p.snap.opacity;
                layer.blendMode = p.snap.blend;
                layer.thumbnailDirty = true;
                layer.pixelVersion++;
            }
            _activeLayer = lead;
            if (isNew || importInto)
            {
                SelectOnly(lead);
            }
            else if (plans.Count == 1)
            {
                if (_selectedNodes.Count == 0 || !_selectedNodes.Contains(lead)) SelectOnly(lead);
            }
            // 多选/分组：保留原选择（可再次 Ctrl+T 整组变换）；仅保证 active 为像素 lead。
            _dirty = true;
            EndTransformState();
            UpdateMaskPreview();
            MarkEdited();
            if (importInto)
            {
                SetStatus("已把图片作为底图并应用变换：「" + ShortenName(lead != null ? lead.name : "图层", 12) + "」（" + plans[0].nw + "×" + plans[0].nh + "；其他图层不动；Alt+Z 可一步撤销回导入前）。", MessageType.Info);
            }
            else if (plans.Count > 1)
            {
                SetStatus("已应用自由变换（" + plans.Count + " 项，统一包围盒）：" + ShortenName(lead != null ? lead.name : "图层", 12) + " 等 → 当前框 " + Mathf.RoundToInt(tfW) + "×" + Mathf.RoundToInt(tfH) + "；画布外像素保留；Alt+Z 一步撤销。", MessageType.Info);
            }
            else
            {
                SetStatus((isNew ? "已放置图片图层：" : "已应用自由变换：") + "「" + ShortenName(lead != null ? lead.name : "图层", 12) + "」→ " + plans[0].nw + "×" + plans[0].nh +
                          "（位置 " + plans[0].nx + "," + plans[0].ny + "；画布外像素保留；可 Ctrl+T 再次变换）", MessageType.Info);
            }
            Repaint();
        }

        private void CancelTransform()
        {
            if (!_transformActive) return;
            bool isNew = _transformIsNewLayer;
            bool importInto = _transformImportIntoLayer;
            MaskLayerNode layer = _transformLayer;
            if (isNew)
            {
                MaskLayerNode newLayer = _transformLayer;
                EndTransformState();
                if (newLayer != null) DestroyNodeThumbnailsRecursive(newLayer);
                // 新导入图层：撤回导入前推入的结构撤销（移除图层并恢复选择/当前层/编号）。
                UndoLast();
                SetStatus("已取消放置图片（未添加图层）。", MessageType.Info);
                Repaint();
                return;
            }
            if (importInto && _transformCancelSnapshots != null && _transformCancelSnapshots.Count > 0)
            {
                for (int i = 0; i < _transformCancelSnapshots.Count; i++) RestoreTransformSnapshot(_transformCancelSnapshots[i]);
                EndTransformState();
                if (_activeLayer != null) SelectOnly(_activeLayer);
                UpdateMaskPreview();
                SetStatus("已取消图片载入/变换（选中图层恢复为导入前状态；其他图层未动）。", MessageType.Info);
                Repaint();
                return;
            }
            if (_transformCancelSnapshots != null && _transformCancelSnapshots.Count > 0)
            {
                for (int i = 0; i < _transformCancelSnapshots.Count; i++) RestoreTransformSnapshot(_transformCancelSnapshots[i]);
            }
            else if (layer != null && _transformOrigPixels != null)
            {
                if (_transformLayers.Count == 1)
                {
                    layer.x = _transformOrigX; layer.y = _transformOrigY; layer.w = _transformOrigW; layer.h = _transformOrigH;
                    layer.pixels = _transformOrigPixels;
                    layer.opacity = _transformOrigOpacity;
                    layer.blendMode = _transformOrigBlend;
                    layer.thumbnailDirty = true;
                }
            }
            EndTransformState();
            UpdateMaskPreview();
            SetStatus("已取消自由变换（图层保持原状）。", MessageType.Info);
            Repaint();
        }

        /// <summary>保存/另存/导出前提交进行中的变换（与 PS 一致：写盘的是已确认的变换结果）；失败则中止 IO。</summary>
        private bool EnsureTransformCommittedForIO()
        {
            if (!_transformActive) return true;
            ConfirmTransform();
            return !_transformActive;
        }

        // ------------------------------------------------------------
        // 几何
        // ------------------------------------------------------------

        private void GetTransformedCorners(float[] xs, float[] ys)
        {
            float hw = _transformW * 0.5f;
            float hh = _transformH * 0.5f;
            float rad = _transformAngle * Mathf.Deg2Rad;
            float c = Mathf.Cos(rad), s = Mathf.Sin(rad);
            // 顺序：TL, TR, BR, BL（画布 y 向上）
            float[] lx = { -hw, hw, hw, -hw };
            float[] ly = { hh, hh, -hh, -hh };
            for (int i = 0; i < 4; i++)
            {
                xs[i] = _transformCenterX + lx[i] * c - ly[i] * s;
                ys[i] = _transformCenterY + lx[i] * s + ly[i] * c;
            }
        }

        private static Vector2 CanvasToScreen(float cx, float cy, Rect drawRect, float scale)
        {
            return new Vector2(drawRect.x + cx * scale, drawRect.yMax - cy * scale);
        }

        private static Vector2 ScreenToCanvas(Vector2 screen, Rect drawRect, float scale)
        {
            if (scale <= 1e-6f) return Vector2.zero;
            return new Vector2((screen.x - drawRect.x) / scale, (drawRect.yMax - screen.y) / scale);
        }

        private void HandleCenterLocal(float[] xs, float[] ys)
        {
            // 用于命中测试的局部坐标：相对中心、旋转到框轴向（画布 y 向上）。
        }

        private void PointToTransformLocal(Vector2 canvasPt, out float lx, out float ly)
        {
            float rad = -_transformAngle * Mathf.Deg2Rad;
            float c = Mathf.Cos(rad), s = Mathf.Sin(rad);
            float dx = canvasPt.x - _transformCenterX;
            float dy = canvasPt.y - _transformCenterY;
            lx = dx * c - dy * s;
            ly = dx * s + dy * c;
        }

        private Vector2 TransformLocalToCanvas(float lx, float ly)
        {
            float rad = _transformAngle * Mathf.Deg2Rad;
            float c = Mathf.Cos(rad), s = Mathf.Sin(rad);
            return new Vector2(_transformCenterX + lx * c - ly * s, _transformCenterY + lx * s + ly * c);
        }

        private static void GetHandleLocal(TransformHandle h, float hw, float hh, out float lx, out float ly)
        {
            lx = 0f; ly = 0f;
            switch (h)
            {
                case TransformHandle.TL: lx = -hw; ly = hh; break;
                case TransformHandle.TR: lx = hw; ly = hh; break;
                case TransformHandle.BR: lx = hw; ly = -hh; break;
                case TransformHandle.BL: lx = -hw; ly = -hh; break;
                case TransformHandle.T: lx = 0f; ly = hh; break;
                case TransformHandle.R: lx = hw; ly = 0f; break;
                case TransformHandle.B: lx = 0f; ly = -hh; break;
                case TransformHandle.L: lx = -hw; ly = 0f; break;
            }
        }

        private static bool IsCornerHandle(TransformHandle h)
        {
            return h == TransformHandle.TL || h == TransformHandle.TR || h == TransformHandle.BR || h == TransformHandle.BL;
        }

        private static void HandleScaleSigns(TransformHandle h, out float sx, out float sy)
        {
            sx = 0f; sy = 0f;
            switch (h)
            {
                case TransformHandle.TL: sx = -1f; sy = 1f; break;
                case TransformHandle.TR: sx = 1f; sy = 1f; break;
                case TransformHandle.BR: sx = 1f; sy = -1f; break;
                case TransformHandle.BL: sx = -1f; sy = -1f; break;
                case TransformHandle.T: sy = 1f; break;
                case TransformHandle.R: sx = 1f; break;
                case TransformHandle.B: sy = -1f; break;
                case TransformHandle.L: sx = -1f; break;
            }
        }

        private bool SampleFlatBilinear(Color32[] src, int w, int h, float u, float v, out Color32 result)
        {
            result = new Color32(0, 0, 0, 0);
            if (src == null || w <= 0 || h <= 0) return false;
            float fx = u * w - 0.5f;
            float fy = v * h - 0.5f;
            int x0 = Mathf.FloorToInt(fx);
            int y0 = Mathf.FloorToInt(fy);
            float tx = fx - x0;
            float ty = fy - y0;
            float sr = 0f, sg = 0f, sb = 0f, sa = 0f;
            for (int j = 0; j < 2; j++)
            {
                int yy = Mathf.Clamp(y0 + j, 0, h - 1);
                float wy = j == 0 ? (1f - ty) : ty;
                for (int i = 0; i < 2; i++)
                {
                    int xx = Mathf.Clamp(x0 + i, 0, w - 1);
                    float wx = i == 0 ? (1f - tx) : tx;
                    float wgt = wx * wy;
                    if (wgt <= 0f) continue;
                    Color32 c = src[yy * w + xx];
                    float a = c.a / 255f;
                    sa += a * wgt;
                    sr += (c.r / 255f) * a * wgt;
                    sg += (c.g / 255f) * a * wgt;
                    sb += (c.b / 255f) * a * wgt;
                }
            }
            if (sa <= 1e-5f) return false;
            float inv = 1f / sa;
            result = new Color32(
                (byte)Mathf.Clamp(Mathf.RoundToInt(Mathf.Clamp01(sr * inv) * 255f), 0, 255),
                (byte)Mathf.Clamp(Mathf.RoundToInt(Mathf.Clamp01(sg * inv) * 255f), 0, 255),
                (byte)Mathf.Clamp(Mathf.RoundToInt(Mathf.Clamp01(sb * inv) * 255f), 0, 255),
                (byte)Mathf.Clamp(Mathf.RoundToInt(Mathf.Clamp01(sa) * 255f), 0, 255));
            return true;
        }

        // ------------------------------------------------------------
        // 鼠标事件（在 DrawCanvas 中优先于普通工具处理）
        // ------------------------------------------------------------

        private void ProcessTransformEvent(Event e, Rect canvasRect, Rect drawRect, float displayScale)
        {
            if (e == null) return;
            // 顶部变换工具条区域留给 OnGUI 的按钮/输入框处理。
            Rect barArea = new Rect(canvasRect.x, canvasRect.y, canvasRect.width, TransformOverlayHeight);
            if (e.type == EventType.MouseDown || e.type == EventType.MouseUp || e.type == EventType.MouseDrag)
            {
                if (barArea.Contains(e.mousePosition)) return;
            }
            _hoverMouse = e.mousePosition;
            _hoverInCanvas = canvasRect.Contains(e.mousePosition) && drawRect.Contains(e.mousePosition);

            if (e.type == EventType.ScrollWheel && canvasRect.Contains(e.mousePosition))
            {
                ZoomAtPoint(e.mousePosition, Mathf.Pow(1.15f, -e.delta.y));
                e.Use();
                Repaint();
                return;
            }
            if (e.type == EventType.MouseDown && e.button == 2 && canvasRect.Contains(e.mousePosition))
            {
                _panning = true;
                _lastPanMouse = e.mousePosition;
                e.Use();
                return;
            }
            if (e.type == EventType.MouseDrag && _panning && (e.button == 0 || e.button == 2))
            {
                _pan += e.mousePosition - _lastPanMouse;
                _lastPanMouse = e.mousePosition;
                e.Use();
                Repaint();
                return;
            }
            if (e.type == EventType.MouseUp && _panning && (e.button == 0 || e.button == 2))
            {
                _panning = false;
                e.Use();
                Repaint();
                return;
            }
            if (e.type == EventType.MouseDown && e.button == 0 && canvasRect.Contains(e.mousePosition))
            {
                if (_spaceHeld)
                {
                    _panning = true;
                    _lastPanMouse = e.mousePosition;
                    e.Use();
                    return;
                }
                Vector2 cp = ScreenToCanvas(e.mousePosition, drawRect, displayScale);
                float hitR = 12f / Mathf.Max(0.0001f, displayScale);
                float hw = _transformW * 0.5f, hh = _transformH * 0.5f;
                TransformHandle best = TransformHandle.None;
                float bestDist = hitR;
                foreach (TransformHandle h in new[] { TransformHandle.TL, TransformHandle.TR, TransformHandle.BR, TransformHandle.BL, TransformHandle.T, TransformHandle.R, TransformHandle.B, TransformHandle.L })
                {
                    float lx, ly;
                    GetHandleLocal(h, hw, hh, out lx, out ly);
                    Vector2 hp = TransformLocalToCanvas(lx, ly);
                    float d = Vector2.Distance(cp, hp);
                    if (d <= bestDist)
                    {
                        bestDist = d;
                        best = h;
                    }
                }
                float lx0, ly0;
                PointToTransformLocal(cp, out lx0, out ly0);
                bool inside = Mathf.Abs(lx0) <= hw && Mathf.Abs(ly0) <= hh;
                if (best != TransformHandle.None)
                {
                    _transformDragMode = TransformDragMode.Scale;
                    _transformDragHandle = best;
                }
                else if (inside)
                {
                    _transformDragMode = TransformDragMode.Move;
                    _transformDragHandle = TransformHandle.None;
                }
                else
                {
                    // 框外（角外侧/边缘外）拖动 = 旋转；只对靠近变形框一定范围内响应，避免误触。
                    float dx = Mathf.Max(0f, Mathf.Abs(lx0) - hw);
                    float dy = Mathf.Max(0f, Mathf.Abs(ly0) - hh);
                    float outsideDist = Mathf.Sqrt(dx * dx + dy * dy);
                    if (outsideDist <= 48f / Mathf.Max(0.0001f, displayScale))
                    {
                        _transformDragMode = TransformDragMode.Rotate;
                        _transformDragHandle = TransformHandle.None;
                    }
                    else
                    {
                        return;
                    }
                }
                _transformStartMouseCanvas = cp;
                _transformStartCX = _transformCenterX;
                _transformStartCY = _transformCenterY;
                _transformStartW = _transformW;
                _transformStartH = _transformH;
                _transformStartAngle = _transformAngle;
                _transformDragMoved = false;
                e.Use();
                Repaint();
                return;
            }
            if (e.type == EventType.MouseDrag && _transformDragMode != TransformDragMode.None)
            {
                Vector2 cp = ScreenToCanvas(e.mousePosition, drawRect, displayScale);
                Vector2 delta = cp - _transformStartMouseCanvas;
                if (_transformDragMode == TransformDragMode.Move)
                {
                    _transformCenterX = _transformStartCX + delta.x;
                    _transformCenterY = _transformStartCY + delta.y;
                }
                else if (_transformDragMode == TransformDragMode.Rotate)
                {
                    float a0 = Mathf.Atan2(_transformStartMouseCanvas.y - _transformStartCY, _transformStartMouseCanvas.x - _transformStartCX) * Mathf.Rad2Deg;
                    float a1 = Mathf.Atan2(cp.y - _transformCenterY, cp.x - _transformCenterX) * Mathf.Rad2Deg;
                    float ang = _transformStartAngle + Mathf.DeltaAngle(a0, a1);
                    if (e.shift) ang = Mathf.Round(ang / 15f) * 15f;
                    ang = Mathf.Repeat(ang + 180f, 360f) - 180f;
                    _transformAngle = ang;
                }
                else if (_transformDragMode == TransformDragMode.Scale)
                {
                    float rad = _transformStartAngle * Mathf.Deg2Rad;
                    float c = Mathf.Cos(rad), s = Mathf.Sin(rad);
                    // 鼠标位移分解到变形框轴向
                    float du = delta.x * c + delta.y * s;
                    float dv = -delta.x * s + delta.y * c;
                    float sx, sy;
                    HandleScaleSigns(_transformDragHandle, out sx, out sy);
                    float nw = _transformStartW + sx * du;
                    float nh = _transformStartH + sy * dv;
                    nw = Mathf.Max(6f, nw);
                    nh = Mathf.Max(6f, nh);
                    if (e.shift && IsCornerHandle(_transformDragHandle))
                    {
                        float sc = Mathf.Max(nw / Mathf.Max(1f, _transformStartW), nh / Mathf.Max(1f, _transformStartH));
                        nw = _transformStartW * sc;
                        nh = _transformStartH * sc;
                    }
                    // 以对角/对边为锚点：中心随尺寸变化移动一半。
                    float shiftX = sx * (nw - _transformStartW) * 0.5f;
                    float shiftY = sy * (nh - _transformStartH) * 0.5f;
                    _transformW = nw;
                    _transformH = nh;
                    _transformCenterX = _transformStartCX + shiftX * c - shiftY * s;
                    _transformCenterY = _transformStartCY + shiftX * s + shiftY * c;
                }
                _transformDragMoved = true;
                UpdateTransformLivePreview(false);
                e.Use();
                Repaint();
                return;
            }
            if (e.type == EventType.MouseUp && _transformDragMode != TransformDragMode.None)
            {
                _transformDragMode = TransformDragMode.None;
                _transformDragHandle = TransformHandle.None;
                if (_transformPreviewDirty || _transformDragMoved) UpdateTransformLivePreview(true);
                e.Use();
                Repaint();
                return;
            }
            if (e.type == EventType.MouseMove)
            {
                Repaint();
            }
        }

        // ------------------------------------------------------------
        // 绘制
        // ------------------------------------------------------------

        private void DrawTransformLayerAndHandles(Rect clipRect, Rect drawRect, float displayScale)
        {
            if (!_transformActive) return;
            // 图层实时变换后的像素已由预览合成（画布预览 + 场景实时预览）绘制；这里只画变换框/手柄/中心点。
            Vector2 centerScreen = CanvasToScreen(_transformCenterX, _transformCenterY, drawRect, displayScale);

            // 边框与手柄（局部坐标）
            float[] xs = new float[4], ys = new float[4];
            GetTransformedCorners(xs, ys);
            Vector2[] pts = new Vector2[4];
            for (int i = 0; i < 4; i++) pts[i] = CanvasToScreen(xs[i], ys[i], drawRect, displayScale) - new Vector2(clipRect.x, clipRect.y);
            Color dark = new Color(0f, 0f, 0f, 0.72f);
            for (int i = 0; i < 4; i++)
            {
                Vector2 a = pts[i], b = pts[(i + 1) % 4];
                DrawThickLine(a, b, 3f, dark);
                DrawThickLine(a, b, 1.4f, TransformBorderColor);
            }
            float hw = _transformW * 0.5f, hh = _transformH * 0.5f;
            foreach (TransformHandle h in new[] { TransformHandle.TL, TransformHandle.TR, TransformHandle.BR, TransformHandle.BL, TransformHandle.T, TransformHandle.R, TransformHandle.B, TransformHandle.L })
            {
                float lx, ly;
                GetHandleLocal(h, hw, hh, out lx, out ly);
                Vector2 hp = TransformLocalToCanvas(lx, ly);
                Vector2 sp = CanvasToScreen(hp.x, hp.y, drawRect, displayScale) - new Vector2(clipRect.x, clipRect.y);
                float hs = IsCornerHandle(h) ? 5.5f : 4.5f;
                EditorGUI.DrawRect(new Rect(sp.x - hs - 1f, sp.y - hs - 1f, (hs + 1f) * 2f, (hs + 1f) * 2f), TransformHandleEdge);
                EditorGUI.DrawRect(new Rect(sp.x - hs, sp.y - hs, hs * 2f, hs * 2f), TransformHandleFill);
            }
            // 中心参考点
            Vector2 cs = centerScreen - new Vector2(clipRect.x, clipRect.y);
            EditorGUI.DrawRect(new Rect(cs.x - 3f, cs.y - 1f, 6f, 2f), dark);
            EditorGUI.DrawRect(new Rect(cs.x - 1f, cs.y - 3f, 2f, 6f), dark);
            EditorGUI.DrawRect(new Rect(cs.x - 1f, cs.y - 1f, 2f, 2f), TransformBorderColor);
        }

        private static void DrawThickLine(Vector2 a, Vector2 b, float width, Color color)
        {
            Vector2 d = b - a;
            float len = d.magnitude;
            if (len < 0.001f) return;
            Vector2 n = new Vector2(-d.y, d.x) / len * (width * 0.5f);
            var old = Handles.color;
            Handles.color = color;
            Handles.DrawAAConvexPolygon(a + n, b + n, b - n, a - n);
            Handles.color = old;
        }

        private void DrawTransformBar(Rect canvasRect)
        {
            if (!_transformActive) return;
            Rect bar = new Rect(canvasRect.x + 4f, canvasRect.y + 4f, canvasRect.width - 8f, 30f);
            if (Event.current.type == EventType.Repaint)
            {
                EditorGUI.DrawRect(bar, new Color(0.07f, 0.085f, 0.11f, 0.96f));
                EditorGUI.DrawRect(new Rect(bar.x, bar.y, bar.width, 1f), new Color(0.35f, 0.78f, 1f, 0.55f));
                EditorGUI.DrawRect(new Rect(bar.x, bar.yMax - 1f, bar.width, 1f), new Color(0f, 0f, 0f, 0.55f));
            }
            GUILayout.BeginArea(new Rect(bar.x + 6f, bar.y + 3f, bar.width - 12f, 25f));
            using (new EditorGUILayout.HorizontalScope())
            {
                GUILayout.Label("自由变换", EditorStyles.whiteMiniLabel);
                GUILayout.Label(_transformW.ToString("0") + " × " + _transformH.ToString("0") + " px · " + _transformAngle.ToString("0.#") + "°", EditorStyles.whiteMiniLabel);
                GUILayout.FlexibleSpace();
                if (GUILayout.Button(new GUIContent("−90°", "逆时针旋转 90°"), EditorStyles.miniButton, GUILayout.Width(38f), GUILayout.Height(20f)))
                {
                    _transformAngle = Mathf.Repeat(_transformAngle - 90f + 180f, 360f) - 180f;
                    Repaint();
                }
                if (GUILayout.Button(new GUIContent("+90°", "顺时针旋转 90°"), EditorStyles.miniButton, GUILayout.Width(38f), GUILayout.Height(20f)))
                {
                    _transformAngle = Mathf.Repeat(_transformAngle + 90f + 180f, 360f) - 180f;
                    Repaint();
                }
                if (GUILayout.Button(new GUIContent("重置", "恢复原始位置/尺寸/角度"), EditorStyles.miniButton, GUILayout.Width(38f), GUILayout.Height(20f)))
                {
                    _transformCenterX = _transformOrigX + _transformOrigW * 0.5f;
                    _transformCenterY = _transformOrigY + _transformOrigH * 0.5f;
                    _transformW = _transformOrigW;
                    _transformH = _transformOrigH;
                    _transformAngle = 0f;
                    Repaint();
                }
            if (GUILayout.Button(new GUIContent("确认 Enter", "应用变换并栅格化到选中图层/分组（一步撤销）"), EditorStyles.miniButton, GUILayout.Width(68f), GUILayout.Height(20f))) ConfirmTransform();
            if (GUILayout.Button(new GUIContent("取消 Esc", "取消变换；新导入图片会移除该图层；图片作为底图载入则恢复导入前"), EditorStyles.miniButton, GUILayout.Width(60f), GUILayout.Height(20f))) CancelTransform();
            }
            GUILayout.EndArea();
        }
    }
}
