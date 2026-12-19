using UnityEngine;

namespace Yuwanovo.MaskPainter
{
    /// <summary>
    /// 渐变工具算法层：5 种渐变类型（线性/径向/角度/反射/菱形）+ 4 种预设（前景→背景、前景→透明、背景→透明、黑→白），
    /// 支持反向、整体不透明度与选区裁剪。纯 CPU 计算，输出 RGBA straight 像素数组（alpha 为覆盖度），
    /// 由窗口层把结果写进新建图层（每次渐变新图层）。
    /// </summary>
    public static class MaskGradient
    {
        public const int TypeLinear = 0;
        public const int TypeRadial = 1;
        public const int TypeAngular = 2;
        public const int TypeReflected = 3;
        public const int TypeDiamond = 4;

        public const int PresetForegroundToBackground = 0;
        public const int PresetForegroundToTransparent = 1;
        public const int PresetBackgroundToTransparent = 2;
        public const int PresetBlackToWhite = 3;

        /// <summary>渐变参数。opacity 为 0..1 的整体不透明度（默认 0 = 全透明，调用方需显式设置）。</summary>
        public struct GradientSettings
        {
            public int type;
            public int preset;
            public bool reverse;
            public float opacity;
            public Color32 foreground;
            public Color32 background;
        }

        private const float MinLength = 1e-4f;
        private const float TwoPi = Mathf.PI * 2f;

        /// <summary>
        /// 按像素坐标（y 与蒙版像素一致）计算渐变颜色。
        /// t 计算：线性=dot(p-start,v)/|v|²；径向=dist(p,start)/|v|；角度=(atan2(p-start)-atan2(v)) mod 2π / 2π
        /// （从 start→end 方向开始逆时针扫一圈）；反射=|dot(p-start,v)|/|v|²；菱形=(|dot(p-start,vhat)|+|dot(p-start,perp)|)/|v|；
        /// 全部钳制到 0..1；len 过小回退 t=0。预设决定两端颜色，reverse 交换两端，RGBA straight 线性插值，alpha 再乘 opacity。
        /// 最终 alpha 四舍五入为 0 时返回 (0,0,0,0)。
        /// </summary>
        public static Color32 Evaluate(float px, float py, Vector2 startPx, Vector2 endPx, GradientSettings settings)
        {
            float vx = endPx.x - startPx.x;
            float vy = endPx.y - startPx.y;
            float lenSq = vx * vx + vy * vy;
            float len = Mathf.Sqrt(lenSq);
            float t = 0f;

            if (len >= MinLength)
            {
                float dx = px - startPx.x;
                float dy = py - startPx.y;
                switch (settings.type)
                {
                    case TypeRadial:
                        t = Mathf.Clamp01(Mathf.Sqrt(dx * dx + dy * dy) / len);
                        break;
                    case TypeAngular:
                    {
                        float angle = Mathf.Atan2(dy, dx) - Mathf.Atan2(vy, vx);
                        angle %= TwoPi;
                        if (angle < 0f) angle += TwoPi;
                        t = Mathf.Clamp01(angle / TwoPi);
                        break;
                    }
                    case TypeReflected:
                        t = Mathf.Clamp01(Mathf.Abs(dx * vx + dy * vy) / lenSq);
                        break;
                    case TypeDiamond:
                    {
                        float invLen = 1f / len;
                        float ux = vx * invLen;
                        float uy = vy * invLen;
                        // 垂直单位向量为 (-uy, ux)，取绝对值后方向符号不影响结果。
                        float along = Mathf.Abs(dx * ux + dy * uy);
                        float across = Mathf.Abs(dx * -uy + dy * ux);
                        t = Mathf.Clamp01((along + across) / len);
                        break;
                    }
                    case TypeLinear:
                    default:
                        t = Mathf.Clamp01((dx * vx + dy * vy) / lenSq);
                        break;
                }
            }

            GetEndColors(settings, out Color32 c0, out Color32 c1);
            if (settings.reverse)
            {
                Color32 swap = c0;
                c0 = c1;
                c1 = swap;
            }

            float opacity = Mathf.Clamp01(settings.opacity);
            byte r = (byte)Mathf.Clamp(Mathf.RoundToInt(Mathf.Lerp(c0.r, c1.r, t)), 0, 255);
            byte g = (byte)Mathf.Clamp(Mathf.RoundToInt(Mathf.Lerp(c0.g, c1.g, t)), 0, 255);
            byte b = (byte)Mathf.Clamp(Mathf.RoundToInt(Mathf.Lerp(c0.b, c1.b, t)), 0, 255);
            // 两端 alpha 已是 0..255，按 t 插值后直接乘 opacity 再取整（不再二次乘 255）。
            byte a = (byte)Mathf.Clamp(Mathf.RoundToInt(Mathf.Lerp(c0.a, c1.a, t) * opacity), 0, 255);
            if (a == 0) return new Color32(0, 0, 0, 0);
            return new Color32(r, g, b, a);
        }

        /// <summary>预设决定渐变两端颜色（FG→BG / FG→透明 两端 alpha 255；FG→透明、BG→透明 起端 alpha 255、末端 0；黑→白）。</summary>
        private static void GetEndColors(GradientSettings settings, out Color32 c0, out Color32 c1)
        {
            Color32 fg = settings.foreground;
            Color32 bg = settings.background;
            switch (settings.preset)
            {
                case PresetForegroundToTransparent:
                    c0 = new Color32(fg.r, fg.g, fg.b, 255);
                    c1 = new Color32(fg.r, fg.g, fg.b, 0);
                    break;
                case PresetBackgroundToTransparent:
                    c0 = new Color32(bg.r, bg.g, bg.b, 255);
                    c1 = new Color32(bg.r, bg.g, bg.b, 0);
                    break;
                case PresetBlackToWhite:
                    c0 = new Color32(0, 0, 0, 255);
                    c1 = new Color32(255, 255, 255, 255);
                    break;
                case PresetForegroundToBackground:
                default:
                    c0 = new Color32(fg.r, fg.g, fg.b, 255);
                    c1 = new Color32(bg.r, bg.g, bg.b, 255);
                    break;
            }
        }

        /// <summary>
        /// 生成整层渐变像素（RGBA straight，alpha 为覆盖度）。startUv/endUv 映射到像素坐标（x=u*w, y=v*h），
        /// 逐像素在 (x+0.5, y+0.5) 处求值；selectionMask 非空且长度匹配时 alpha 再乘 selectionMask[i]/255
        /// （选区外输出全 0 且不计入 nonZeroCount）。
        /// alpha 四舍五入后为 0 的像素输出 (0,0,0,0)；否则保留 RGB + round(alpha) 并计入 nonZeroCount。
        /// 全透明返回长度 w*h 的零数组；尺寸无效返回长度 0 的数组。
        /// </summary>
        public static Color32[] BuildLayerPixels(int width, int height, Vector2 startUv, Vector2 endUv, GradientSettings settings, byte[] selectionMask, out int nonZeroCount)
        {
            nonZeroCount = 0;
            if (width <= 0 || height <= 0) return new Color32[0];
            int total = width * height;
            var pixels = new Color32[total];
            if (!(settings.opacity > 0f)) return pixels;

            Vector2 startPx = new Vector2(startUv.x * width, startUv.y * height);
            Vector2 endPx = new Vector2(endUv.x * width, endUv.y * height);
            bool clipSelection = selectionMask != null && selectionMask.Length == total;
            int count = 0;
            for (int y = 0; y < height; y++)
            {
                int row = y * width;
                float py = y + 0.5f;
                for (int x = 0; x < width; x++)
                {
                    int index = row + x;
                    Color32 c = Evaluate(x + 0.5f, py, startPx, endPx, settings);
                    if (c.a == 0) continue;
                    if (clipSelection)
                    {
                        int cov = selectionMask[index];
                        if (cov == 0) continue;
                        if (cov < 255)
                        {
                            int a = Mathf.RoundToInt(c.a * (cov / 255f));
                            if (a <= 0) continue;
                            c.a = (byte)Mathf.Clamp(a, 0, 255);
                        }
                    }
                    pixels[index] = c;
                    count++;
                }
            }
            nonZeroCount = count;
            return pixels;
        }
    }
}
