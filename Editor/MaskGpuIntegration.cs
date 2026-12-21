using System.Collections.Generic;
using UnityEngine;

namespace Yuwanovo.MaskPainter
{
    // v0.12.0：窗口合成路径的 GPU 选择 + 图层输入构建（CPU 参考实现保留为回退）。
    public sealed partial class RealTimeMaskPainterWindow
    {
        /// <summary>按设置优先级（GPU 优先/自动/CPU 优先）与规模决定是否用 GPU 合成。</summary>
        private bool GpuPreferFor(int layerCount, int outW, int outH)
        {
            if (!MaskGpuCompositor.IsAvailable) return false;
            int p = MaskPainterSettings.GpuPriority;
            if (p == (int)MaskGpuPriority.CpuFirst) return false;
            if (p == (int)MaskGpuPriority.GpuFirst) return true;
            // 自动：图层多或输出像素量大时走 GPU；小图单层避免上传/回读开销。
            long px = (long)Mathf.Max(1, outW) * Mathf.Max(1, outH);
            return layerCount >= 3 || px >= 262144L;
        }

        private bool BuildGpuLayerInputs(List<MaskLayerNode> visible, out List<MaskGpuLayer> inputs)
        {
            inputs = new List<MaskGpuLayer>();
            if (visible == null) return true;
            for (int i = 0; i < visible.Count; i++)
            {
                MaskLayerNode n = visible[i];
                if (!HasLayerPixels(n)) continue;
                if (n.opacity <= 0) continue;
                if (!MaskGpuCompositor.SupportsBlend(n.blendMode)) return false; // 含非分离混合/dissolve → 整次回退 CPU
                inputs.Add(new MaskGpuLayer
                {
                    id = n.id,
                    pixels = n.pixels,
                    x = n.x,
                    y = n.y,
                    w = n.w,
                    h = n.h,
                opacity = n.opacity,
                fill = n.fill,
                blend = n.blendMode,
                    version = n.pixelVersion
                });
                float tfX, tfY, tfW, tfH, tfAngle;
                if (TryGetLayerPreviewTransform(n, out tfX, out tfY, out tfW, out tfH, out tfAngle))
                {
                    MaskGpuLayer gl = inputs[inputs.Count - 1];
                    gl.useTransform = true;
                    gl.tfCenterX = tfX; gl.tfCenterY = tfY; gl.tfW = tfW; gl.tfH = tfH; gl.tfAngle = tfAngle;
                }
            }
            return true;
        }

        /// <summary>用 GPU 合成「可见图层（+可选底图）」到 bbox 区域的 outW×outH；返回 straight RGBA（行 0=底部）。</summary>
        private bool TryComposeVisibleGpu(int bboxX, int bboxY, int bboxW, int bboxH, int outW, int outH,
            bool includeBase, float layerOpacityScale, out Color32[] pixels, bool includeTransforming = false)
        {
            pixels = null;
            if (!MaskGpuCompositor.IsAvailable) return false;
            // v0.12.3：底图作为默认图层内容时，底图已在 layers 中，不再额外叠独立底图（避免重复/半透明贴图双重叠加）。
            if (_baseIsLayer) includeBase = false;
            List<MaskLayerNode> visible = GetVisibleLayersBottomToTop(includeTransforming);
            // v0.12.13：剪贴蒙版需要读取下方基底的逐像素 alpha，GPU 合成路径暂不实现 → 统一回退 CPU 参考合成（结果一致，较慢）。
            for (int i = 0; i < visible.Count; i++) if (visible[i].clipping) return false;
            if (!GpuPreferFor(visible.Count, outW, outH)) return false;
            List<MaskGpuLayer> inputs;
            if (!BuildGpuLayerInputs(visible, out inputs)) return false;
            // GPU 贴图缓存预算：超大文档（如 4096²×几十层）全部上传会占用数 GB 显存，改用 CPU 参考实现更稳。
            long texBytes = 0;
            for (int i = 0; i < inputs.Count; i++)
            {
                MaskGpuLayer l = inputs[i];
                texBytes += (long)l.w * l.h * 4L;
            }
            const long GpuLayerBudgetBytes = 2L * 1024 * 1024 * 1024;
            if (texBytes > GpuLayerBudgetBytes) return false;
            EnsureBasePixels();
            string err;
            bool ok = MaskGpuCompositor.Compose(includeBase ? _basePixels : null, inputs, _maskW, _maskH,
                bboxX, bboxY, bboxW, bboxH, outW, outH, includeBase, layerOpacityScale, out pixels, out err);
            if (!ok && !string.IsNullOrEmpty(err))
            {
                // 只记录一次，避免刷屏；调用方立即回退 CPU。
                if (MaskGpuCompositor.LastError != err) MaskGpuCompositor.LastError = err;
            }
            return ok;
        }

        private static Color32 GrayFromStraightPremul(Color32 c)
        {
            float a = c.a / 255f;
            float gray = Mathf.Clamp01((0.299f * c.r + 0.587f * c.g + 0.114f * c.b) / 255f * a);
            byte g = (byte)Mathf.RoundToInt(gray * 255f);
            return new Color32(g, g, g, 255);
        }
    }
}
