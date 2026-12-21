using System;
using System.Collections.Generic;
using UnityEngine;

namespace Yuwanovo.MaskPainter
{
    // v0.12.0 文档/底图/图层边界/合成核心。
    // 坐标约定：画布与图层都用「画布像素坐标、左下原点（y=0 为底部）」；图层像素数组行 0=图层底部一行。
    // PSD 原生坐标（左上原点、top-down）只在 PSD 编解码/导入导出边界转换。
    public sealed partial class RealTimeMaskPainterWindow
    {
        internal enum BaseSourceKind
        {
            None = 0,
            TargetTexture = 1,
            ImportedImage = 2
        }

        private BaseSourceKind _baseSource = BaseSourceKind.None;
        private string _docName = "";
        private string _docKey = "";
        private int _docSerial;

        // 当前画布预览覆盖的内容边界（画布 ∪ 可见图层 bounds）；用于 PS 式在 pasteboard 显示画布外像素。
        private int _previewMinX;
        private int _previewMinY;
        private int _previewW;
        private int _previewH;
        private int _previewTexW;
        private int _previewTexH;

        // ------------------------------------------------------------
        // 图层边界 helpers
        // ------------------------------------------------------------

        private static bool HasLayerPixels(MaskLayerNode n)
        {
            return n != null && !n.isGroup && n.pixels != null && n.w > 0 && n.h > 0 && n.pixels.Length == n.w * n.h;
        }

        private bool LayerCoversCanvas(MaskLayerNode n)
        {
            return n != null && !n.isGroup && n.pixels != null && n.x <= 0 && n.y <= 0 &&
                   n.x + n.w >= _maskW && n.y + n.h >= _maskH;
        }

        /// <summary>把图层边界扩展到包含 [nx, nx+nw) × [ny, ny+nh)（保留已有像素；可超出画布）。</summary>
        private void ExpandLayerBounds(MaskLayerNode n, int nx, int ny, int nw, int nh)
        {
            if (n == null || n.isGroup || nw <= 0 || nh <= 0) return;
            int x0 = Math.Min(n.x, nx);
            int y0 = Math.Min(n.y, ny);
            int x1 = Math.Max(n.x + n.w, nx + nw);
            int y1 = Math.Max(n.y + n.h, ny + nh);
            int w = x1 - x0;
            int h = y1 - y0;
            if (w == n.w && h == n.h && x0 == n.x && y0 == n.y && n.pixels != null && n.pixels.Length == w * h) return;
            // 防御：极端变换不要一次分配超过 1.2 亿像素（约 480MB）的层。
            long total = (long)w * h;
            if (total > 120000000L)
            {
                Debug.LogWarning("[MaskPainter] ExpandLayerBounds 超过安全上限，已忽略扩展：" + w + "×" + h);
                return;
            }
            var next = new Color32[w * h];
            if (n.pixels != null && n.w > 0 && n.h > 0)
            {
                int copyW = Math.Min(n.w, w);
                int copyH = Math.Min(n.h, h);
                int dx = n.x - x0;
                int dy = n.y - y0;
                for (int ly = 0; ly < copyH; ly++)
                {
                    int srcRow = ly * n.w;
                    int dstRow = (ly + dy) * w + dx;
                    Array.Copy(n.pixels, srcRow, next, dstRow, copyW);
                }
            }
            n.x = x0;
            n.y = y0;
            n.w = w;
            n.h = h;
            n.pixels = next;
            n.thumbnailDirty = true;
            n.pixelVersion++;
        }

        /// <summary>保证图层像素覆盖整个画布（画布内绘制/填充/反相需要；画布外像素保留）。</summary>
        private void EnsureLayerCoversCanvas(MaskLayerNode n)
        {
            if (n == null || n.isGroup || _maskW <= 0 || _maskH <= 0) return;
            if (LayerCoversCanvas(n)) return;
            if (n.pixels == null || n.w <= 0 || n.h <= 0)
            {
                n.x = 0;
                n.y = 0;
                n.w = _maskW;
                n.h = _maskH;
                n.pixels = new Color32[_maskW * _maskH];
                n.thumbnailDirty = true;
                return;
            }
            ExpandLayerBounds(n, 0, 0, _maskW, _maskH);
        }

        private static int LayerIndex(MaskLayerNode n, int cx, int cy)
        {
            if (n == null || n.pixels == null) return -1;
            int lx = cx - n.x;
            int ly = cy - n.y;
            if (lx < 0 || ly < 0 || lx >= n.w || ly >= n.h) return -1;
            return ly * n.w + lx;
        }

        private static bool TryGetLayerPixel(MaskLayerNode n, int cx, int cy, out Color32 c)
        {
            int idx = LayerIndex(n, cx, cy);
            if (idx < 0)
            {
                c = new Color32(0, 0, 0, 0);
                return false;
            }
            c = n.pixels[idx];
            return true;
        }

        private static bool SetLayerPixel(MaskLayerNode n, int cx, int cy, Color32 c)
        {
            int idx = LayerIndex(n, cx, cy);
            if (idx < 0) return false;
            n.pixels[idx] = c;
            return true;
        }

        private bool TryGetBasePixel(int cx, int cy, out Color32 c)
        {
            // v0.12.3：底图已作为默认图层内容（_baseIsLayer）时，不再有独立底图参与合成；
            // 原图参考请用 TryGetReferencePixel / ReferenceCanvasPixels。
            if (_baseIsLayer || _basePixels == null || _basePixels.Length != _maskW * _maskH || cx < 0 || cy < 0 || cx >= _maskW || cy >= _maskH)
            {
                c = new Color32(0, 0, 0, 0);
                return false;
            }
            c = _basePixels[cy * _maskW + cx];
            return true;
        }

        internal string DocumentDisplayName()
        {
            if (!string.IsNullOrEmpty(_docName)) return _docName;
            if (_targetTexture != null) return _targetTexture.name;
            return "未命名文档";
        }

        private void InvalidatePreviewBBox()
        {
            _previewMinX = 0;
            _previewMinY = 0;
            _previewW = 0;
            _previewH = 0;
        }

        // ------------------------------------------------------------
        // 合成 helpers（CPU 参考实现；与 GPU shader 同公式）
        // ------------------------------------------------------------

        /// <summary>仅图层（不含底图）：按 bottom→top 在画布坐标 (cx,cy) 合成；输出 premultiplied。</summary>
        private void CompositeLayersAt(List<MaskLayerNode> visible, int cx, int cy,
            out float pr, out float pg, out float pb, out float pa, float layerOpacityScale = 1f)
        {
            pr = pg = pb = pa = 0f;
            if (visible == null) return;
            MaskLayerNode clipBase = null;
            for (int i = 0; i < visible.Count; i++)
            {
                MaskLayerNode n = visible[i];
                float clipA = 1f;
                if (n.clipping)
                {
                    // v0.12.13：剪贴蒙版——仅在下方向下最近的非剪贴层像素 alpha 内显示。
                    if (clipBase != null)
                    {
                        Color32 clipBaseC;
                        if (!TryGetCompositingPixel(clipBase, cx, cy, out clipBaseC)) continue;
                        clipA = clipBaseC.a / 255f;
                        if (clipA <= 0f) continue;
                    }
                }
                else clipBase = n;
                Color32 c;
            if (!TryGetCompositingPixel(n, cx, cy, out c) || c.a == 0) continue;
                float op = (n.opacity / 255f) * (n.fill / 255f) * layerOpacityScale;
                if (op <= 0f) continue;
                MaskBlend.CompositePremul(ref pr, ref pg, ref pb, ref pa,
                    c.r / 255f, c.g / 255f, c.b / 255f, (c.a / 255f) * clipA, op, n.blendMode);
            }
        }

        /// <summary>底图 + 图层：按 bottom→top 在画布坐标 (cx,cy) 合成；输出 premultiplied。</summary>
        private void CompositeOverBaseAt(List<MaskLayerNode> visible, int cx, int cy, Color32 baseC,
            out float pr, out float pg, out float pb, out float pa, float layerOpacityScale = 1f)
        {
            float ba = baseC.a / 255f;
            pr = (baseC.r / 255f) * ba;
            pg = (baseC.g / 255f) * ba;
            pb = (baseC.b / 255f) * ba;
            pa = ba;
            if (visible == null) return;
            MaskLayerNode clipBase = null;
            for (int i = 0; i < visible.Count; i++)
            {
                MaskLayerNode n = visible[i];
                float clipA = 1f;
                if (n.clipping)
                {
                    if (clipBase != null)
                    {
                        Color32 clipBaseC;
                        if (!TryGetCompositingPixel(clipBase, cx, cy, out clipBaseC)) continue;
                        clipA = clipBaseC.a / 255f;
                        if (clipA <= 0f) continue;
                    }
                }
                else clipBase = n;
                Color32 c;
            if (!TryGetCompositingPixel(n, cx, cy, out c) || c.a == 0) continue;
                float op = (n.opacity / 255f) * (n.fill / 255f) * layerOpacityScale;
                if (op <= 0f) continue;
                MaskBlend.CompositePremul(ref pr, ref pg, ref pb, ref pa,
                    c.r / 255f, c.g / 255f, c.b / 255f, (c.a / 255f) * clipA, op, n.blendMode);
            }
        }

        /// <summary>仅图层合成的 straight 像素（画布坐标；透明处为 0）。</summary>
        private Color32 CompositeLayersStraightAt(List<MaskLayerNode> visible, int cx, int cy)
        {
            float pr, pg, pb, pa;
            CompositeLayersAt(visible, cx, cy, out pr, out pg, out pb, out pa);
            byte r, g, b, a;
            MaskBlend.ToStraightBytes(pr, pg, pb, pa, out r, out g, out b, out a);
            return new Color32(r, g, b, a);
        }

        /// <summary>底图 + 图层合成的 straight 像素（画布坐标）。</summary>
        private Color32 CompositeOverBaseStraightAt(List<MaskLayerNode> visible, int cx, int cy, float layerOpacityScale = 1f)
        {
            Color32 baseC;
            if (!TryGetBasePixel(cx, cy, out baseC)) baseC = new Color32(0, 0, 0, 0);
            float pr, pg, pb, pa;
            CompositeOverBaseAt(visible, cx, cy, baseC, out pr, out pg, out pb, out pa, layerOpacityScale);
            byte r, g, b, a;
            MaskBlend.ToStraightBytes(pr, pg, pb, pa, out r, out g, out b, out a);
            return new Color32(r, g, b, a);
        }

        /// <summary>画布可见合成（底图+图层，画布裁切；用于“可见合成（含底图）”/PSD/JPEG 导出与实时预览）。</summary>
        private Color32[] BuildVisibleCompositePixels(bool flattenOnOpaque = false, Color32? opaqueBackground = null)
        {
            if (!HasValidMaskData()) return null;
            EnsureBasePixels();
            List<MaskLayerNode> visible = GetVisibleLayersBottomToTop();
            Color32[] gpu;
            if (TryComposeVisibleGpu(0, 0, _maskW, _maskH, _maskW, _maskH, true, 1f, out gpu))
            {
                return flattenOnOpaque ? FlattenOver(gpu, opaqueBackground ?? new Color32(255, 255, 255, 255)) : gpu;
            }
            var result = new Color32[_maskW * _maskH];
            for (int y = 0; y < _maskH; y++)
            {
                int row = y * _maskW;
                for (int x = 0; x < _maskW; x++)
                {
                    Color32 baseC;
                    if (!TryGetBasePixel(x, y, out baseC)) baseC = new Color32(0, 0, 0, 0);
                    float pr, pg, pb, pa;
                    CompositeOverBaseAt(visible, x, y, baseC, out pr, out pg, out pb, out pa);
                    if (flattenOnOpaque)
                    {
                        Color32 bg = opaqueBackground ?? new Color32(255, 255, 255, 255);
                        float ba = bg.a / 255f;
                        float br = (bg.r / 255f) * ba;
                        float bgc = (bg.g / 255f) * ba;
                        float bb = (bg.b / 255f) * ba;
                        float keep = 1f - pa;
                        float oa = pa + ba * keep;
                        float or = pr + br * keep;
                        float og = pg + bgc * keep;
                        float ob = pb + bb * keep;
                        result[row + x] = new Color32(
                            (byte)Mathf.Clamp(Mathf.RoundToInt(Mathf.Clamp01(oa > 1e-6f ? or / oa : 0f) * 255f), 0, 255),
                            (byte)Mathf.Clamp(Mathf.RoundToInt(Mathf.Clamp01(oa > 1e-6f ? og / oa : 0f) * 255f), 0, 255),
                            (byte)Mathf.Clamp(Mathf.RoundToInt(Mathf.Clamp01(oa > 1e-6f ? ob / oa : 0f) * 255f), 0, 255),
                            255);
                    }
                    else
                    {
                        byte r, g, b, a;
                        MaskBlend.ToStraightBytes(pr, pg, pb, pa, out r, out g, out b, out a);
                        result[row + x] = new Color32(r, g, b, a);
                    }
                }
            }
            return result;
        }

        // ------------------------------------------------------------
        // 图层像素操作（bounds 感知）
        // ------------------------------------------------------------

        /// <summary>填充当前图层：有选区仅画布选区内；无选区整层（含画布外）。</summary>
        private void FillLayerPixels(MaskLayerNode layer, Color32 color, byte[] selection)
        {
            if (layer == null || layer.isGroup) return;
            if (selection == null || selection.Length != _maskW * _maskH)
            {
                if (layer.pixels == null || layer.pixels.Length != layer.w * layer.h)
                {
                    EnsureLayerCoversCanvas(layer);
                }
                Color32 opaque = new Color32(color.r, color.g, color.b, 255);
                for (int i = 0; i < layer.pixels.Length; i++) layer.pixels[i] = opaque;
                layer.thumbnailDirty = true;
                layer.pixelVersion++;
                return;
            }
            EnsureLayerCoversCanvas(layer);
            for (int cy = 0; cy < _maskH; cy++)
            {
                int row = cy * _maskW;
                for (int cx = 0; cx < _maskW; cx++)
                {
                    int cov = selection[row + cx];
                    if (cov <= 0) continue;
                    int idx = LayerIndex(layer, cx, cy);
                    if (idx < 0) continue;
                    if (cov >= 255)
                    {
                        layer.pixels[idx] = new Color32(color.r, color.g, color.b, 255);
                    }
                    else
                    {
                        layer.pixels[idx] = MaskPainterBrush.SourceOver(layer.pixels[idx], color, cov / 255f);
                    }
                }
            }
            layer.thumbnailDirty = true;
            layer.pixelVersion++;
        }

        /// <summary>反相当前图层：alpha>0 的像素反转 RGB；有选区仅画布选区内。无选区整层（含画布外）。</summary>
        private void InvertLayerPixels(MaskLayerNode layer, byte[] selection)
        {
            if (layer == null || layer.isGroup || layer.pixels == null) return;
            bool clip = selection != null && selection.Length == _maskW * _maskH;
            if (!clip)
            {
                InvertPixelArray(layer.pixels, null);
                layer.thumbnailDirty = true;
                layer.pixelVersion++;
                return;
            }
            EnsureLayerCoversCanvas(layer);
            for (int cy = 0; cy < _maskH; cy++)
            {
                int row = cy * _maskW;
                for (int cx = 0; cx < _maskW; cx++)
                {
                    int cov = selection[row + cx];
                    if (cov <= 0) continue;
                    int idx = LayerIndex(layer, cx, cy);
                    if (idx < 0) continue;
                    Color32 c = layer.pixels[idx];
                    if (c.a == 0) continue;
                    if (cov >= 255)
                    {
                        c.r = (byte)(255 - c.r);
                        c.g = (byte)(255 - c.g);
                        c.b = (byte)(255 - c.b);
                    }
                    else
                    {
                        float k = cov / 255f;
                        c.r = (byte)Mathf.Clamp(Mathf.RoundToInt(c.r + (255 - 2 * c.r) * k), 0, 255);
                        c.g = (byte)Mathf.Clamp(Mathf.RoundToInt(c.g + (255 - 2 * c.g) * k), 0, 255);
                        c.b = (byte)Mathf.Clamp(Mathf.RoundToInt(c.b + (255 - 2 * c.b) * k), 0, 255);
                    }
                    layer.pixels[idx] = c;
                }
            }
            layer.thumbnailDirty = true;
            layer.pixelVersion++;
        }

        private static void InvertPixelArray(Color32[] pixels, byte[] selection)
        {
            if (pixels == null) return;
            bool clip = selection != null && selection.Length == pixels.Length;
            for (int i = 0; i < pixels.Length; i++)
            {
                Color32 c = pixels[i];
                if (c.a == 0) continue;
                if (clip && selection[i] <= 0) continue;
                c.r = (byte)(255 - c.r);
                c.g = (byte)(255 - c.g);
                c.b = (byte)(255 - c.b);
                pixels[i] = c;
            }
        }

        /// <summary>清空当前图层：有选区仅画布选区内（按覆盖度衰减）；无选区整层（含画布外）。</summary>
        private void ClearLayerPixels(MaskLayerNode layer, byte[] selection)
        {
            if (layer == null || layer.isGroup || layer.pixels == null) return;
            bool clip = selection != null && selection.Length == _maskW * _maskH;
            if (!clip)
            {
                Array.Clear(layer.pixels, 0, layer.pixels.Length);
                layer.thumbnailDirty = true;
                layer.pixelVersion++;
                return;
            }
            EnsureLayerCoversCanvas(layer);
            for (int cy = 0; cy < _maskH; cy++)
            {
                int row = cy * _maskW;
                for (int cx = 0; cx < _maskW; cx++)
                {
                    int cov = selection[row + cx];
                    if (cov <= 0) continue;
                    int idx = LayerIndex(layer, cx, cy);
                    if (idx < 0) continue;
                    if (cov >= 255)
                    {
                        layer.pixels[idx] = new Color32(0, 0, 0, 0);
                        continue;
                    }
                    Color32 c = layer.pixels[idx];
                    int newAlpha = Mathf.RoundToInt(c.a * (1f - cov / 255f));
                    if (newAlpha <= 0) layer.pixels[idx] = new Color32(0, 0, 0, 0);
                    else
                    {
                        c.a = (byte)Mathf.Clamp(newAlpha, 0, 255);
                        layer.pixels[idx] = c;
                    }
                }
            }
            layer.thumbnailDirty = true;
            layer.pixelVersion++;
        }

        /// <summary>把画布尺寸的图片像素载入当前图层：无选区=整层替换（bounds 回到画布）；有选区=仅选区内 source-over 叠加。</summary>
        private void LoadCanvasPixelsIntoLayer(MaskLayerNode layer, Color32[] loadedCanvas, byte[] selection)
        {
            if (layer == null || layer.isGroup || loadedCanvas == null || loadedCanvas.Length != _maskW * _maskH) return;
            if (selection == null || selection.Length != _maskW * _maskH)
            {
                layer.x = 0;
                layer.y = 0;
                layer.w = _maskW;
                layer.h = _maskH;
                layer.pixels = (Color32[])loadedCanvas.Clone();
                layer.thumbnailDirty = true;
                layer.pixelVersion++;
                return;
            }
            EnsureLayerCoversCanvas(layer);
            for (int cy = 0; cy < _maskH; cy++)
            {
                int row = cy * _maskW;
                for (int cx = 0; cx < _maskW; cx++)
                {
                    int idxCanvas = row + cx;
                    int cov = selection[idxCanvas];
                    if (cov <= 0) continue;
                    Color32 src = loadedCanvas[idxCanvas];
                    float a = (src.a / 255f) * (cov / 255f);
                    if (a <= 0f) continue;
                    int idx = LayerIndex(layer, cx, cy);
                    if (idx < 0) continue;
                    layer.pixels[idx] = MaskPainterBrush.SourceOver(layer.pixels[idx], src, a);
                }
            }
            layer.thumbnailDirty = true;
            layer.pixelVersion++;
        }
    }
}
