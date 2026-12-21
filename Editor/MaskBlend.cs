using System;

namespace Yuwanovo.MaskPainter
{
    /// <summary>
    /// v0.12.0：CPU 混合/合成参考实现（W3C/Photoshop 公式；premultiplied 累加）。
    /// 图层像素为 straight RGBA；合成时按 bottom→top 逐层 source-over + blendMode + opacity。
    /// 与 GPU shader（MaskPainterCompose.shader）保持同一公式，允许 ±1 量化误差。
    /// 支持：normal / multiply / screen / overlay / darken / lighten / color dodge / color burn /
    ///       hard light / soft light / difference / exclusion / linear dodge / linear burn /
    ///       linear light / vivid light / pin light / hard mix / subtract / divide。
    /// 非分离混合（hue/saturation/color/luminosity）与 pass-through 暂回退 normal（PSD 导入会报告）。
    /// </summary>
    public static class MaskBlend
    {
        public const string Normal = "norm";
        public const string Multiply = "mul ";
        public const string Screen = "scrn";
        public const string Overlay = "over";
        public const string Darken = "dark";
        public const string Lighten = "lite";
        public const string ColorDodge = "div ";
        public const string ColorBurn = "idiv";
        public const string HardLight = "hLit";
        public const string SoftLight = "sLit";
        public const string Difference = "diff";
        public const string Exclusion = "smud";
        public const string LinearDodge = "lddg";
        public const string LinearBurn = "lbrn";
        public const string LinearLight = "lLit";
        public const string VividLight = "vLit";
        public const string PinLight = "pLit";
        public const string HardMix = "hMix";
        public const string Subtract = "fsub";
        public const string Divide = "fdiv";
        public const string Hue = "hue ";
        public const string Saturation = "sat ";
        public const string Color = "colr";
        public const string Luminosity = "lum ";
        public const string DarkerColor = "dkCl";
        public const string LighterColor = "lgCl";

        public static readonly string[] SupportedKeys =
        {
            Normal, Multiply, Screen, Overlay, Darken, Lighten, ColorDodge, ColorBurn,
            HardLight, SoftLight, Difference, Exclusion, LinearDodge, LinearBurn,
            LinearLight, VividLight, PinLight, HardMix, Subtract, Divide
        };

        /// <summary>v0.12.9：图层面板“混合模式”下拉菜单（常用在前；前 20 项 GPU 直接支持，后 6 项非分离模式走 CPU 参考实现）。</summary>
        public static readonly string[] MenuKeys =
        {
            Normal, Multiply, Screen, Overlay, Darken, Lighten, ColorDodge, ColorBurn,
            HardLight, SoftLight, Difference, Exclusion, LinearDodge, LinearBurn,
            LinearLight, VividLight, PinLight, HardMix, Subtract, Divide,
            Hue, Saturation, Color, Luminosity, DarkerColor, LighterColor
        };

        public static readonly string[] MenuNames =
        {
            "正常", "正片叠底", "滤色", "叠加", "变暗", "变亮", "颜色减淡", "颜色加深",
            "强光", "柔光", "差值", "排除", "线性减淡", "线性加深",
            "线性光", "亮光", "点光", "实色混合", "减去", "划分",
            "色相", "饱和度", "颜色", "明度", "较暗颜色", "较亮颜色"
        };

        public static int MenuIndex(string key)
        {
            string k = NormalizeKey(key);
            for (int i = 0; i < MenuKeys.Length; i++) if (MenuKeys[i] == k) return i;
            return 0;
        }

        public static string NormalizeKey(string key)
        {
            if (string.IsNullOrEmpty(key)) return Normal;
            if (key.Length == 4)
            {
                switch (key)
                {
                    case "excl": return Exclusion;
                    case "burn": return ColorBurn;
                    default: return key;
                }
            }
            switch (key.Trim().ToLowerInvariant())
            {
                case "normal": return Normal;
                case "multiply": return Multiply;
                case "mul": return Multiply;
                case "screen": return Screen;
                case "scrn": return Screen;
                case "overlay": return Overlay;
                case "darken": return Darken;
                case "lighten": return Lighten;
                case "colordodge": case "dodge": case "div": return ColorDodge;
                case "colorburn": case "burn": return ColorBurn;
                case "hardlight": return HardLight;
                case "softlight": return SoftLight;
                case "difference": return Difference;
                case "exclusion": case "excl": case "smud": return Exclusion;
                case "lineardodge": return LinearDodge;
                case "linearburn": return LinearBurn;
                case "linearlight": return LinearLight;
                case "vividlight": return VividLight;
                case "pinlight": return PinLight;
                case "hardmix": return HardMix;
                case "hue": return Hue;
                case "saturation": case "sat": return Saturation;
                case "color": return Color;
                case "luminosity": case "lum": return Luminosity;
                case "darkercolor": case "dkcl": return DarkerColor;
                case "lightercolor": case "lgcl": return LighterColor;
                case "subtract": return Subtract;
                case "divide": return Divide;
                default: return Normal;
            }
        }

        public static bool IsSupported(string key)
        {
            string k = NormalizeKey(key);
            switch (k)
            {
                case "pass":
                case "diss":
                    return false;
                default:
                    for (int i = 0; i < SupportedKeys.Length; i++)
                        if (SupportedKeys[i] == k) return true;
                    return k == Normal;
            }
        }

        public static string DisplayName(string key)
        {
            switch (NormalizeKey(key))
            {
                case Normal: return "正常";
                case Multiply: return "正片叠底";
                case Screen: return "滤色";
                case Overlay: return "叠加";
                case Darken: return "变暗";
                case Lighten: return "变亮";
                case ColorDodge: return "颜色减淡";
                case ColorBurn: return "颜色加深";
                case HardLight: return "强光";
                case SoftLight: return "柔光";
                case Difference: return "差值";
                case Exclusion: return "排除";
                case LinearDodge: return "线性减淡";
                case LinearBurn: return "线性加深";
                case LinearLight: return "线性光";
                case VividLight: return "亮光";
                case PinLight: return "点光";
                case HardMix: return "实色混合";
                case Subtract: return "减去";
                case Divide: return "划分";
                case "hue ": return "色相";
                case "sat ": return "饱和度";
                case "colr": return "颜色";
                case "lum ": return "明度";
                case "dkCl": return "较暗颜色";
                case "lgCl": return "较亮颜色";
                default: return "正常";
            }
        }

        public static string PsfBlendKey(string key)
        {
            return NormalizeKey(key);
        }

        private static float Clamp01(float v)
        {
            return v < 0f ? 0f : (v > 1f ? 1f : v);
        }

        /// <summary>分离型混合函数：cb=backdrop 颜色通道，cs=source 颜色通道（均 0..1 straight）。</summary>
        public static float BlendChannel(float cb, float cs, string key)
        {
            cb = Clamp01(cb);
            cs = Clamp01(cs);
            switch (NormalizeKey(key))
            {
                case Multiply: return cb * cs;
                case Screen: return cb + cs - cb * cs;
                case Overlay: return cb <= 0.5f ? 2f * cb * cs : 1f - 2f * (1f - cb) * (1f - cs);
                case Darken: return cb < cs ? cb : cs;
                case Lighten: return cb > cs ? cb : cs;
                case ColorDodge:
                    if (cb <= 0f) return 0f;
                    if (cs >= 1f) return 1f;
                    return Math.Min(1f, cb / (1f - cs));
                case ColorBurn:
                    if (cb >= 1f) return 1f;
                    if (cs <= 0f) return 0f;
                    return 1f - Math.Min(1f, (1f - cb) / cs);
                case HardLight: return cs <= 0.5f ? 2f * cb * cs : 1f - 2f * (1f - cb) * (1f - cs);
                case SoftLight:
                    if (cs <= 0.5f)
                    {
                        return cb - (1f - 2f * cs) * cb * (1f - cb);
                    }
                    else
                    {
                        float d = cb <= 0.25f ? ((16f * cb - 12f) * cb + 4f) * cb : (float)Math.Sqrt(cb);
                        return cb + (2f * cs - 1f) * (d - cb);
                    }
                case Difference: return Math.Abs(cb - cs);
                case Exclusion: return cb + cs - 2f * cb * cs;
                case LinearDodge: return Math.Min(1f, cb + cs);
                case LinearBurn: return Math.Max(0f, cb + cs - 1f);
                case LinearLight: return Clamp01(cb + 2f * cs - 1f);
                case VividLight:
                    if (cs <= 0f) return 0f;
                    if (cs >= 1f) return 1f;
                    if (cs < 0.5f) return 1f - Math.Min(1f, (1f - cb) / (2f * cs));
                    return Math.Min(1f, cb / (2f * (1f - cs)));
                case PinLight:
                    return cs < 0.5f ? Math.Min(cb, 2f * cs) : Math.Max(cb, 2f * cs - 1f);
                case HardMix:
                    return (cb + cs >= 1f) ? 1f : 0f;
                case Subtract: return Math.Max(0f, cb - cs);
                case Divide:
                    if (cs <= 0f) return cb <= 0f ? 0f : 1f;
                    return Clamp01(cb / cs);
                case Normal:
                default:
                    return cs;
            }
        }

        private static bool IsNonSeparable(string key)
        {
            return key == Hue || key == Saturation || key == Color || key == Luminosity || key == DarkerColor || key == LighterColor;
        }

        private static float Lum(float r, float g, float b)
        {
            return 0.3f * r + 0.59f * g + 0.11f * b;
        }

        private static void ClipColor(ref float r, ref float g, ref float b)
        {
            float l = Lum(r, g, b);
            float n = Math.Min(r, Math.Min(g, b));
            float x = Math.Max(r, Math.Max(g, b));
            if (n < 0f)
            {
                float d = l - n;
                if (d > 1e-6f)
                {
                    r = l + (r - l) * l / d;
                    g = l + (g - l) * l / d;
                    b = l + (b - l) * l / d;
                }
            }
            if (x > 1f)
            {
                float d = x - l;
                if (d > 1e-6f)
                {
                    r = l + (r - l) * (1f - l) / d;
                    g = l + (g - l) * (1f - l) / d;
                    b = l + (b - l) * (1f - l) / d;
                }
            }
            r = Clamp01(r); g = Clamp01(g); b = Clamp01(b);
        }

        private static void SetLum(ref float r, ref float g, ref float b, float l)
        {
            float d = l - Lum(r, g, b);
            r += d; g += d; b += d;
            ClipColor(ref r, ref g, ref b);
        }

        private static float Sat(float r, float g, float b)
        {
            return Math.Max(r, Math.Max(g, b)) - Math.Min(r, Math.Min(g, b));
        }

        private static void SetSat(ref float r, ref float g, ref float b, float s)
        {
            float[] c = { r, g, b };
            Array.Sort(c);
            float min = c[0], mid = c[1], max = c[2];
            if (max > min)
            {
                c[1] = (mid - min) * s / (max - min);
                c[2] = s;
            }
            else
            {
                c[1] = 0f;
                c[2] = 0f;
            }
            c[0] = 0f;
            r = c[0]; g = c[1]; b = c[2];
        }

        /// <summary>W3C 非分离混合（hue/saturation/color/luminosity/darker color/lighter color）。</summary>
        public static void BlendNonSeparable(float cbr, float cbg, float cbb, float csr, float csg, float csb, string key,
            out float or, out float og, out float ob)
        {
            or = csr; og = csg; ob = csb;
            switch (NormalizeKey(key))
            {
                case Hue:
                    {
                        float r = csr, g = csg, b = csb;
                        SetSat(ref r, ref g, ref b, Sat(cbr, cbg, cbb));
                        SetLum(ref r, ref g, ref b, Lum(cbr, cbg, cbb));
                        or = r; og = g; ob = b;
                        break;
                    }
                case Saturation:
                    {
                        float r = cbr, g = cbg, b = cbb;
                        SetSat(ref r, ref g, ref b, Sat(csr, csg, csb));
                        SetLum(ref r, ref g, ref b, Lum(cbr, cbg, cbb));
                        or = r; og = g; ob = b;
                        break;
                    }
                case Color:
                    {
                        float r = csr, g = csg, b = csb;
                        SetLum(ref r, ref g, ref b, Lum(cbr, cbg, cbb));
                        or = r; og = g; ob = b;
                        break;
                    }
                case Luminosity:
                    {
                        float r = cbr, g = cbg, b = cbb;
                        SetLum(ref r, ref g, ref b, Lum(csr, csg, csb));
                        or = r; og = g; ob = b;
                        break;
                    }
                case DarkerColor:
                    if (Lum(cbr, cbg, cbb) <= Lum(csr, csg, csb)) { or = cbr; og = cbg; ob = cbb; }
                    else { or = csr; og = csg; ob = csb; }
                    break;
                case LighterColor:
                    if (Lum(cbr, cbg, cbb) >= Lum(csr, csg, csb)) { or = cbr; og = cbg; ob = cbb; }
                    else { or = csr; og = csg; ob = csb; }
                    break;
            }
        }

        /// <summary>
        /// 将一层 straight RGBA 源像素按 blendMode + opacity 合成到 premultiplied 目标上。
        /// pr/pg/pb/pa 为目标 premultiplied（0..1）；sr/sg/sb 为源 straight（0..1），sa 为源 alpha（0..1）。
        /// </summary>
        public static void CompositePremul(ref float pr, ref float pg, ref float pb, ref float pa,
            float sr, float sg, float sb, float sa, float opacity, string blendKey)
        {
            float sa2 = Clamp01(sa) * Clamp01(opacity);
            if (sa2 <= 0f) return;

            float da = pa;
            if (da <= 1e-6f)
            {
                pr = sr * sa2;
                pg = sg * sa2;
                pb = sb * sa2;
                pa = sa2;
                return;
            }

            float invDa = 1f / da;
            float cbR = Clamp01(pr * invDa);
            float cbG = Clamp01(pg * invDa);
            float cbB = Clamp01(pb * invDa);

            string key = NormalizeKey(blendKey);
            float bR, bG, bB;
            if (IsNonSeparable(key))
            {
                BlendNonSeparable(cbR, cbG, cbB, sr, sg, sb, key, out bR, out bG, out bB);
            }
            else
            {
                bR = BlendChannel(cbR, sr, key);
                bG = BlendChannel(cbG, sg, key);
                bB = BlendChannel(cbB, sb, key);
            }

            // W3C compositing：Cs' = (1 - αb) * Cs + αb * B(Cb, Cs)
            float csR = (1f - da) * sr + da * bR;
            float csG = (1f - da) * sg + da * bG;
            float csB = (1f - da) * sb + da * bB;

            float keep = 1f - sa2;
            pr = csR * sa2 + pr * keep;
            pg = csG * sa2 + pg * keep;
            pb = csB * sa2 + pb * keep;
            pa = sa2 + da * keep;
        }

        /// <summary>premultiplied → straight RGBA（0..255），alpha&lt;=0 时输出全透明。</summary>
        public static void ToStraightBytes(float pr, float pg, float pb, float pa, out byte r, out byte g, out byte b, out byte a)
        {
            pa = Clamp01(pa);
            if (pa <= 1e-5f)
            {
                r = g = b = a = 0;
                return;
            }
            float inv = 1f / pa;
            r = (byte)Math.Round(Clamp01(pr * inv) * 255f);
            g = (byte)Math.Round(Clamp01(pg * inv) * 255f);
            b = (byte)Math.Round(Clamp01(pb * inv) * 255f);
            a = (byte)Math.Round(pa * 255f);
        }
    }
}
