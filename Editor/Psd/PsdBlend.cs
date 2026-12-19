// Photoshop blend-mode math (separable and non-separable modes), double precision.
// Formulas follow the PDF/Photoshop blend-mode definitions and the MIT psd-tools reference.
using System;

namespace Yuwanovo.MaskPainter.Psd
{
    internal static class PsdBlend
    {
        private const double Eps = 1e-9;

        public static bool IsNormal(string key)
        {
            return string.IsNullOrEmpty(key) || key == "norm" || key == "pass" || key == "nrml";
        }

        /// <summary>Blend a single channel: backdrop cb, source cs, both 0..1. For non-separable modes this falls back to normal.</summary>
        public static double BlendChannel(double cb, double cs, string key)
        {
            switch (key)
            {
                case "mul ": return cb * cs;
                case "scrn": return cb + cs - cb * cs;
                case "over": return HardLight(cs, cb);
                case "dark": return Math.Min(cb, cs);
                case "lite": return Math.Max(cb, cs);
                case "div ": return ColorDodge(cb, cs);
                case "idiv": return ColorBurn(cb, cs);
                case "lddg": return Math.Min(1.0, cb + cs);
                case "lbrn": return Math.Max(0.0, cb + cs - 1.0);
                case "hLit": return HardLight(cb, cs);
                case "sLit": return SoftLight(cb, cs);
                case "vLit": return VividLight(cb, cs);
                case "lLit": return LinearLight(cb, cs);
                case "pLit": return PinLight(cb, cs);
                case "hMix": return HardMix(cb, cs);
                case "diff": return Math.Abs(cb - cs);
                case "smud": return cb + cs - 2.0 * cb * cs;
                case "fsub": return Math.Max(0.0, cb - cs);
                case "fdiv": return Math.Min(1.0, cb / (cs + Eps));
                case "dkCl": return cs < cb ? cs : cb;
                case "lgCl": return cs > cb ? cs : cb;
                default: return cs; // normal / unsupported fallback
            }
        }

        private static double ColorDodge(double cb, double cs)
        {
            if (cs >= 1.0 - Eps) return 1.0;
            if (cb <= Eps) return 0.0;
            return Math.Min(1.0, cb / (1.0 - cs + Eps));
        }

        private static double ColorBurn(double cb, double cs)
        {
            if (cb >= 1.0 - Eps) return 1.0;
            if (cs <= Eps) return 0.0;
            return 1.0 - Math.Min(1.0, (1.0 - cb) / (cs + Eps));
        }

        private static double HardLight(double cb, double cs)
        {
            if (cs > 0.5) return cb + (2.0 * cs - 1.0) - cb * (2.0 * cs - 1.0);
            return cb * (2.0 * cs);
        }

        private static double SoftLight(double cb, double cs)
        {
            double d;
            if (cb <= 0.25) d = ((16.0 * cb - 12.0) * cb + 4.0) * cb;
            else d = Math.Sqrt(cb);
            if (cs <= 0.5) return cb - (1.0 - 2.0 * cs) * cb * (1.0 - cb);
            return cb + (2.0 * cs - 1.0) * (d - cb);
        }

        private static double VividLight(double cb, double cs)
        {
            if (cs <= Eps) return 0.0;
            if (cs >= 1.0 - Eps) return 1.0;
            if (cs <= 0.5) return 1.0 - Math.Min(1.0, (1.0 - cb) / (2.0 * cs + Eps));
            return Math.Min(1.0, cb / (2.0 * (1.0 - cs) + Eps));
        }

        private static double LinearLight(double cb, double cs)
        {
            if (cs > 0.5) return Math.Min(1.0, cb + (2.0 * cs - 1.0));
            return Math.Max(0.0, cb + (2.0 * cs - 1.0));
        }

        private static double PinLight(double cb, double cs)
        {
            if (cs > 0.5) return Math.Max(cb, 2.0 * cs - 1.0);
            return Math.Min(cb, 2.0 * cs);
        }

        private static double HardMix(double cb, double cs)
        {
            double total = cb + cs;
            if (total > 1.0 || (Math.Abs(total - 1.0) < 1e-12 && cb > 0.5)) return 1.0;
            return 0.0;
        }

        private static double Lum(double r, double g, double b) { return 0.3 * r + 0.59 * g + 0.11 * b; }

        private static void ClipColor(ref double r, ref double g, ref double b)
        {
            double l = Lum(r, g, b);
            double mn = Math.Min(r, Math.Min(g, b));
            double mx = Math.Max(r, Math.Max(g, b));
            if (mn < 0.0)
            {
                double den = l - mn;
                if (den > Eps) { r = l + (r - l) * l / den; g = l + (g - l) * l / den; b = l + (b - l) * l / den; }
            }
            if (mx > 1.0)
            {
                double den = mx - l;
                if (den > Eps) { r = l + (r - l) * (1.0 - l) / den; g = l + (g - l) * (1.0 - l) / den; b = l + (b - l) * (1.0 - l) / den; }
            }
            r = Clamp01(r); g = Clamp01(g); b = Clamp01(b);
        }

        private static void SetLum(double r, double g, double b, double lum, out double or, out double og, out double ob)
        {
            double d = lum - Lum(r, g, b);
            or = r + d; og = g + d; ob = b + d;
            ClipColor(ref or, ref og, ref ob);
        }

        private static double Sat(double r, double g, double b)
        {
            return Math.Max(r, Math.Max(g, b)) - Math.Min(r, Math.Min(g, b));
        }

        private static void SetSat(double r, double g, double b, double s, out double or, out double og, out double ob)
        {
            // Sort channels: min, mid, max
            double cmin = r, cmid = g, cmax = b;
            // determine order by sorting values
            double[] v = { r, g, b };
            Array.Sort(v);
            cmin = v[0]; cmid = v[1]; cmax = v[2];
            double diff = cmax - cmin;
            double nmin, nmid, nmax;
            if (diff > Eps)
            {
                nmid = (cmid - cmin) * s / diff;
                nmax = s;
                nmin = 0;
            }
            else
            {
                nmid = nmax = nmin = 0;
            }
            // Map back: channel equal to min -> nmin; max -> nmax; middle -> nmid.
            double rr, gg, bb;
            MapChannel(r, cmin, cmid, cmax, nmin, nmid, nmax, diff, out rr);
            MapChannel(g, cmin, cmid, cmax, nmin, nmid, nmax, diff, out gg);
            MapChannel(b, cmin, cmid, cmax, nmin, nmid, nmax, diff, out bb);
            or = rr; og = gg; ob = bb;
        }

        private static void MapChannel(double c, double cmin, double cmid, double cmax, double nmin, double nmid, double nmax, double diff, out double result)
        {
            if (diff <= Eps) { result = 0; return; }
            if (Math.Abs(c - cmax) < 1e-12) result = nmax;
            else if (Math.Abs(c - cmin) < 1e-12) result = nmin;
            else result = nmid;
        }

        /// <summary>RGB (0..1) blend. Non-separable modes are fully supported.</summary>
        public static void BlendRgb(double br, double bg, double bb, double sr, double sg, double sb, string key, out double rr, out double rg, out double rb)
        {
            switch (key)
            {
                case "hue ":
                    {
                        // SetLum(SetSat(Cs, Sat(Cb)), Lum(Cb))
                        SetSat(sr, sg, sb, Sat(br, bg, bb), out double hr, out double hg, out double hb);
                        SetLum(hr, hg, hb, Lum(br, bg, bb), out rr, out rg, out rb);
                        return;
                    }
                case "sat ":
                    {
                        SetSat(br, bg, bb, Sat(sr, sg, sb), out double hr, out double hg, out double hb);
                        SetLum(hr, hg, hb, Lum(br, bg, bb), out rr, out rg, out rb);
                        return;
                    }
                case "colr":
                    SetLum(sr, sg, sb, Lum(br, bg, bb), out rr, out rg, out rb);
                    return;
                case "lum ":
                    SetLum(br, bg, bb, Lum(sr, sg, sb), out rr, out rg, out rb);
                    return;
                case "dkCl":
                    {
                        double sl = Lum(sr, sg, sb), bl = Lum(br, bg, bb);
                        if (sl < bl) { rr = sr; rg = sg; rb = sb; } else { rr = br; rg = bg; rb = bb; }
                        return;
                    }
                case "lgCl":
                    {
                        double sl = Lum(sr, sg, sb), bl = Lum(br, bg, bb);
                        if (sl > bl) { rr = sr; rg = sg; rb = sb; } else { rr = br; rg = bg; rb = bb; }
                        return;
                    }
                default:
                    rr = BlendChannel(br, sr, key);
                    rg = BlendChannel(bg, sg, key);
                    rb = BlendChannel(bb, sb, key);
                    return;
            }
        }

        private static double Clamp01(double v) { return v < 0 ? 0 : (v > 1 ? 1 : v); }
    }
}
