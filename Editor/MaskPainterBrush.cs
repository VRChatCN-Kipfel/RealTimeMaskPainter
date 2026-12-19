using UnityEngine;

namespace Yuwanovo.MaskPainter
{
    public sealed class MaskBrushSettings
    {
        public float radiusPixels = 48f;
        public float strength = 1f;
        public float hardness = 0.5f;
        public Color32 color = new Color32(255, 255, 255, 255);
        /// <summary>可选选区覆盖度（byte[w*h]，0..255）。非空且长度匹配时，只按覆盖度比例在选区内绘制；null/长度不符 = 不裁剪。</summary>
        public byte[] selectionMask;
        /// <summary>橡皮擦：true 时按同一软边/强度/硬度/插值/选区裁剪计算 alpha，但把旧 alpha 擦除为 round(oldA*(1-alpha))（颜色不参与）；false = 旧画笔 source-over。</summary>
        public bool erase;
    }

    /// <summary>
    /// CPU 端 RGBA 彩色画笔（straight RGB + alpha 覆盖度）。
    /// v0.12.2：任意长跳跃都连续插值（取消 radius*6 截断，消除快速滑动断点）；径向 alpha 查表 + 透明底/同色快路径。
    /// - RGB 存颜色（straight，不预乘 alpha）
    /// - Alpha 存已绘制覆盖度
    /// - 直接修改图层像素数组，不再上传 Texture2D（由调用方统一刷新预览/贴图）
    /// </summary>
    public static class MaskPainterBrush
    {
        public static Vector2 UvToPixel(Vector2 uv, int width, int height)
        {
            float x = uv.x - Mathf.Floor(uv.x);
            float y = uv.y - Mathf.Floor(uv.y);
            return new Vector2(x * width, y * height);
        }

        /// <summary>
        /// 在图层像素上按 UV 绘制一个笔刷点或一段连续笔迹。
        /// 每个 stamp 用 source-over 混合到目标像素（支持彩色与半透明）；不接收 Texture2D，也不上传贴图。
        /// settings.selectionMask 非空且长度匹配时，每个像素的绘制 alpha 再乘以 selectionMask[idx]/255（0 跳过），实现“只在选区内绘制”。
        /// settings.erase=true 时改为橡皮擦：沿用同一软边/强度/硬度/插值/选区裁剪，但按 newA=round(oldA*(1-alpha)) 擦除；
        /// newA&lt;=0 置 (0,0,0,0)，否则保留旧 RGB 只改 alpha；颜色不参与；选区外像素不变。
        /// </summary>
        public static void PaintUV(Color32[] pixels, int width, int height, Vector2 uvA, Vector2 uvB, bool hasSegment, MaskBrushSettings settings)
        {
            PaintUV(pixels, width, height, 0, 0, width, height, uvA, uvB, hasSegment, settings);
        }

        /// <summary>
        /// v0.12.0：图层可变边界版本。width/height = 图层像素缓冲尺寸；originX/originY = 图层左下角在画布中的坐标；
        /// canvasWidth/canvasHeight = 画布尺寸（UV 与选区覆盖度都按画布坐标）；画笔只作用于画布范围内，保留画布外像素。
        /// </summary>
        public static void PaintUV(Color32[] pixels, int width, int height, int originX, int originY, int canvasWidth, int canvasHeight,
            Vector2 uvA, Vector2 uvB, bool hasSegment, MaskBrushSettings settings)
        {
            if (pixels == null || settings == null) return;
            if (width <= 0 || height <= 0 || pixels.Length != width * height) return;
            if (canvasWidth <= 0 || canvasHeight <= 0) return;
            if (settings.strength <= 0f || settings.radiusPixels <= 0f) return;

            Vector2 b = UvToPixel(uvB, canvasWidth, canvasHeight);

            if (hasSegment)
            {
                Vector2 a = UvToPixel(uvA, canvasWidth, canvasHeight);
                float dist = Vector2.Distance(a, b);
                if (dist > 0.01f)
                {
                    // v0.12.2：快速滑动时鼠标事件间距可达数百~上千画布像素。
                    // 取消旧版 dist>radius*6 直接单点落笔的截断（会造成明显断点/漏段）；
                    // 任意长跳跃都按 步距=radius*0.2 连续插值，上限 4096 步防止极端卡顿。
                    int steps = Mathf.CeilToInt(dist / Mathf.Max(1f, settings.radiusPixels * 0.2f));
                    steps = Mathf.Clamp(steps, 1, 4096);
                    for (int i = 1; i <= steps; i++)
                    {
                        float t = i / (float)steps;
                        StampAt(pixels, width, height, originX, originY, canvasWidth, canvasHeight, Vector2.Lerp(a, b, t), settings);
                    }
                    return;
                }
            }

            StampAt(pixels, width, height, originX, originY, canvasWidth, canvasHeight, b, settings);
        }

        // v0.12.2：按 (radius, hardness, strength) 缓存径向 alpha LUT；每个像素只做 d2→LUT 查表，避免逐像素 sqrt/smoothstep。
        private static float _profileRadius = -1f, _profileHardness = -1f, _profileStrength = -1f;
        private static float[] _profileAlpha;
        private static float _profileEdge = 1f;

        private static float[] GetAlphaProfile(float r, float hardness, float strength, out float edge)
        {
            edge = Mathf.Lerp(1f, 0.02f, Mathf.Clamp01(hardness));
            if (_profileAlpha != null && Mathf.Abs(_profileRadius - r) < 1e-4f && Mathf.Abs(_profileHardness - hardness) < 1e-4f &&
                Mathf.Abs(_profileStrength - strength) < 1e-4f)
            {
                edge = _profileEdge;
                return _profileAlpha;
            }
            int maxD2 = Mathf.CeilToInt(r * r);
            var lut = new float[maxD2 + 1];
            float invR = 1f / r;
            float invEdge = 1f / Mathf.Max(1e-5f, edge);
            for (int i = 0; i <= maxD2; i++)
            {
                float d = Mathf.Sqrt(i);
                if (d > r) { lut[i] = 0f; continue; }
                float t = Mathf.Clamp01(1f - d * invR);
                float f = Mathf.Clamp01(t * invEdge);
                f = f * f * (3f - 2f * f);
                lut[i] = Mathf.Clamp01(f * strength);
            }
            _profileRadius = r; _profileHardness = hardness; _profileStrength = strength;
            _profileAlpha = lut; _profileEdge = edge;
            return lut;
        }

        private static void StampAt(Color32[] pixels, int width, int height, int originX, int originY, int canvasWidth, int canvasHeight, Vector2 center, MaskBrushSettings s)
        {
            float r = Mathf.Max(0.5f, s.radiusPixels);
            // 先求画布范围内的包围盒，再与图层缓冲范围求交；画布外像素不受画笔影响。
            int cx0 = Mathf.Max(0, Mathf.FloorToInt(center.x - r));
            int cy0 = Mathf.Max(0, Mathf.FloorToInt(center.y - r));
            int cx1 = Mathf.Min(canvasWidth - 1, Mathf.CeilToInt(center.x + r));
            int cy1 = Mathf.Min(canvasHeight - 1, Mathf.CeilToInt(center.y + r));
            int x0 = Mathf.Max(0, cx0 - originX);
            int y0 = Mathf.Max(0, cy0 - originY);
            int x1 = Mathf.Min(width - 1, cx1 - originX);
            int y1 = Mathf.Min(height - 1, cy1 - originY);
            if (x0 > x1 || y0 > y1) return;

            float rr = r * r;
            float edge;
            float[] lut = GetAlphaProfile(r, s.hardness, s.strength, out edge);
            int lutMax = lut.Length - 1;
            byte[] selectionMask = s.selectionMask;
            bool clipSelection = selectionMask != null && selectionMask.Length == canvasWidth * canvasHeight;
            bool erase = s.erase;
            Color32 fullColor = new Color32(s.color.r, s.color.g, s.color.b, 255);
            const float kInv255 = 1f / 255f;
            float cr = s.color.r, cg = s.color.g, cb = s.color.b;
            byte crb = s.color.r, cgb = s.color.g, cbb = s.color.b;

            for (int y = y0; y <= y1; y++)
            {
                int canvasY = y + originY;
                float dy = (canvasY + 0.5f) - center.y;
                float dy2 = dy * dy;
                if (dy2 > rr) continue;
                int rowBase = y * width;
                int selRow = canvasY * canvasWidth;
                for (int x = x0; x <= x1; x++)
                {
                    int canvasX = x + originX;
                    float dx = (canvasX + 0.5f) - center.x;
                    float d2 = dx * dx + dy2;
                    if (d2 > rr) continue;
                    int di = (int)d2;
                    if (di > lutMax) continue;
                    float alpha = lut[di];
                    if (alpha <= 0f) continue;
                    int idx = rowBase + x;
                    if (clipSelection)
                    {
                        int cov = selectionMask[selRow + canvasX];
                        if (cov == 0) continue;
                        if (cov < 255) { alpha *= cov * kInv255; if (alpha <= 0f) continue; }
                    }
                    if (erase)
                    {
                        // 橡皮擦：与画笔共用同一 alpha（软边×强度×选区覆盖度），只把混合改为 alpha 擦除。
                        if (alpha >= 0.999f) { pixels[idx] = new Color32(0, 0, 0, 0); continue; }
                        Color32 old = pixels[idx];
                        int newAlpha = Mathf.RoundToInt(old.a * (1f - alpha));
                        if (newAlpha <= 0)
                        {
                            pixels[idx] = new Color32(0, 0, 0, 0);
                        }
                        else
                        {
                            old.a = (byte)Mathf.Clamp(newAlpha, 0, 255);
                            pixels[idx] = old;
                        }
                        continue;
                    }
                    if (alpha >= 0.999f) { pixels[idx] = fullColor; continue; }
                    Color32 dst = pixels[idx];
                    // 与 SourceOver 完全同结果的内联快速路径（透明底/同色不透明直接短路）。
                    if (dst.a == 0)
                    {
                        int outA0 = Mathf.RoundToInt(alpha * 255f);
                        pixels[idx] = new Color32(crb, cgb, cbb, (byte)(outA0 < 0 ? 0 : (outA0 > 255 ? 255 : outA0)));
                        continue;
                    }
                    if (dst.a == 255 && dst.r == crb && dst.g == cgb && dst.b == cbb) continue;
                    float da = dst.a * kInv255;
                    float keep = da * (1f - alpha);
                    float oa = alpha + keep;
                    if (oa <= 1e-6f) { pixels[idx] = new Color32(0, 0, 0, 0); continue; }
                    float inv = 1f / oa;
                    int outR = Mathf.RoundToInt((cr * alpha + dst.r * keep) * inv);
                    int outG = Mathf.RoundToInt((cg * alpha + dst.g * keep) * inv);
                    int outB = Mathf.RoundToInt((cb * alpha + dst.b * keep) * inv);
                    int outA = Mathf.RoundToInt(oa * 255f);
                    pixels[idx] = new Color32(
                        (byte)(outR < 0 ? 0 : (outR > 255 ? 255 : outR)),
                        (byte)(outG < 0 ? 0 : (outG > 255 ? 255 : outG)),
                        (byte)(outB < 0 ? 0 : (outB > 255 ? 255 : outB)),
                        (byte)(outA < 0 ? 0 : (outA > 255 ? 255 : outA)));
                }
            }
        }

        /// <summary>
        /// 单像素 source-over 混合（straight alpha）：
        /// oa = a + da*(1-a)；outRGB = (color*a + oldRGB*da*(1-a)) / oa；outA = round(oa*255)。
        /// 旧像素 alpha=0 时结果为 color、alpha=a。color 只取 RGB，覆盖度由 alpha 参数决定。
        /// </summary>
        internal static Color32 SourceOver(Color32 dst, Color32 color, float alpha)
        {
            alpha = Mathf.Clamp01(alpha);
            float da = dst.a / 255f;
            float keep = da * (1f - alpha);
            float oa = alpha + keep;
            if (oa <= 1e-6f) return new Color32(0, 0, 0, 0);
            float inv = 1f / oa;
            byte r = (byte)Mathf.Clamp(Mathf.RoundToInt((color.r * alpha + dst.r * keep) * inv), 0, 255);
            byte g = (byte)Mathf.Clamp(Mathf.RoundToInt((color.g * alpha + dst.g * keep) * inv), 0, 255);
            byte b = (byte)Mathf.Clamp(Mathf.RoundToInt((color.b * alpha + dst.b * keep) * inv), 0, 255);
            byte outA = (byte)Mathf.Clamp(Mathf.RoundToInt(oa * 255f), 0, 255);
            return new Color32(r, g, b, outA);
        }

        /// <summary>整层填充为指定颜色（alpha 固定 255）。</summary>
        public static void Fill(Color32[] pixels, Color32 color)
        {
            if (pixels == null) return;
            Color32 opaque = new Color32(color.r, color.g, color.b, 255);
            for (int i = 0; i < pixels.Length; i++) pixels[i] = opaque;
        }

        /// <summary>
        /// 清空：整层回到全透明（0,0,0,0）。
        /// 传入长度匹配的 selectionMask 时只清除选中区域：cov=0 不变；cov=255 置 (0,0,0,0)；
        /// 0&lt;cov&lt;255 时按 alpha*(1-cov/255) 衰减，alpha 归零则 RGB 一并归零。null 或长度不符 = 整层清空（旧行为）。
        /// </summary>
        public static void Clear(Color32[] pixels, byte[] selectionMask = null)
        {
            if (pixels == null) return;
            if (selectionMask == null || selectionMask.Length != pixels.Length)
            {
                System.Array.Clear(pixels, 0, pixels.Length);
                return;
            }
            for (int i = 0; i < pixels.Length; i++)
            {
                int cov = selectionMask[i];
                if (cov == 0) continue;
                if (cov >= 255)
                {
                    pixels[i] = new Color32(0, 0, 0, 0);
                    continue;
                }
                Color32 c = pixels[i];
                int newAlpha = Mathf.RoundToInt(c.a * (1f - cov / 255f));
                if (newAlpha <= 0)
                {
                    pixels[i] = new Color32(0, 0, 0, 0);
                }
                else
                {
                    c.a = (byte)Mathf.Clamp(newAlpha, 0, 255);
                    pixels[i] = c;
                }
            }
        }

        /// <summary>
        /// 反相：alpha&gt;0 的像素反转 RGB 并保持 alpha；alpha=0 的像素保持透明。
        /// 传入长度匹配的 selectionMask 时只处理选中区域：cov=0 跳过；cov=255 完全反相；
        /// 0&lt;cov&lt;255 时按 cov 把 RGB 向反相值混合（lerp(old, 255-old, cov)），alpha 不变。null 或长度不符 = 整层反相（旧行为）。
        /// </summary>
        public static void Invert(Color32[] pixels, byte[] selectionMask = null)
        {
            if (pixels == null) return;
            bool clipSelection = selectionMask != null && selectionMask.Length == pixels.Length;
            for (int i = 0; i < pixels.Length; i++)
            {
                Color32 c = pixels[i];
                if (c.a == 0) continue;
                if (clipSelection)
                {
                    int cov = selectionMask[i];
                    if (cov == 0) continue;
                    if (cov < 255)
                    {
                        float k = cov / 255f;
                        c.r = (byte)Mathf.Clamp(Mathf.RoundToInt(c.r + (255 - 2 * c.r) * k), 0, 255);
                        c.g = (byte)Mathf.Clamp(Mathf.RoundToInt(c.g + (255 - 2 * c.g) * k), 0, 255);
                        c.b = (byte)Mathf.Clamp(Mathf.RoundToInt(c.b + (255 - 2 * c.b) * k), 0, 255);
                        pixels[i] = c;
                        continue;
                    }
                }
                c.r = (byte)(255 - c.r);
                c.g = (byte)(255 - c.g);
                c.b = (byte)(255 - c.b);
                pixels[i] = c;
            }
        }
    }
}
