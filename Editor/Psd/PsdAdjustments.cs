// Parsing and evaluation of Photoshop adjustment-layer parameter blocks.
// Algorithms follow the publicly documented Photoshop behavior and the MIT-licensed
// psd-tools reference implementation (see THIRD_PARTY_NOTICES.md); implemented here in C#.
using System;
using System.Collections.Generic;

namespace Yuwanovo.MaskPainter.Psd
{
    internal abstract class PsdAdjustmentOp
    {
        public string Key;
        public string Label;
        public abstract void Transform(ref double r, ref double g, ref double b);
        public virtual bool IsNoOp { get { return false; } }
    }

    internal static class PsdAdjustments
    {
        public static readonly string[] AllKeys = { "hue2", "hue ", "curv", "mixr", "grdm", "blnc", "expA", "levl", "vibA", "selc", "brit", "nvrt", "thrs", "post", "blwh", "phfl", "clrL" };

        public static string LabelForKey(string key)
        {
            switch (key)
            {
                case "hue2": case "hue ": return "色相/饱和度 (Hue/Saturation)";
                case "curv": return "曲线 (Curves)";
                case "mixr": return "通道混合器 (Channel Mixer)";
                case "grdm": return "渐变映射 (Gradient Map)";
                case "blnc": return "色彩平衡 (Color Balance)";
                case "expA": return "曝光 (Exposure)";
                case "levl": return "色阶 (Levels)";
                case "vibA": return "自然饱和度 (Vibrance)";
                case "selc": return "可选颜色 (Selective Color)";
                case "brit": return "亮度/对比度 (Brightness/Contrast)";
                case "nvrt": return "反相 (Invert)";
                case "thrs": return "阈值 (Threshold)";
                case "post": return "色调分离 (Posterize)";
                case "blwh": return "黑白 (Black & White)";
                case "phfl": return "照片滤镜 (Photo Filter)";
                case "clrL": return "颜色查找 (Color Lookup)";
                default: return key;
            }
        }

        /// <summary>Parse an adjustment block. Returns null (with warning) for unsupported/unsupported-version blocks.</summary>
        public static PsdAdjustmentOp Parse(string key, byte[] data, RawLayer layer, Action<string> warn)
        {
            if (data == null) { warn("调整层块 " + key + " 为空。"); return null; }
            try
            {
                switch (key)
                {
                    case "hue2":
                    case "hue ":
                        return ParseHueSat(data);
                    case "curv":
                        return ParseCurves(data, warn);
                    case "mixr":
                        return ParseChannelMixer(data);
                    case "grdm":
                        return ParseGradientMap(data, warn);
                    case "blnc":
                        return ParseColorBalance(data);
                    case "expA":
                        return ParseExposure(data);
                    case "levl":
                        return ParseLevels(data);
                    case "vibA":
                        return ParseVibrance(data, layer);
                    case "selc":
                        return ParseSelectiveColor(data);
                    case "brit":
                        return ParseBrightnessContrast(data, layer);
                    case "nvrt":
                        return new InvertAdjustment();
                    case "thrs":
                        if (data.Length >= 2) return new ThresholdAdjustment { Level = (data[0] << 8 | data[1]) };
                        warn("阈值调整层数据过短，已跳过。"); return null;
                    case "post":
                        if (data.Length >= 2) return new PosterizeAdjustment { Levels = ClampInt((data[0] << 8 | data[1]), 2, 255) };
                        warn("色调分离调整层数据过短，已跳过。"); return null;
                    case "blwh":
                        return ParseBlackWhite(data, warn);
                    case "clrL":
                        warn("颜色查找 (Color Lookup / clrL) 调整暂不支持，已跳过。");
                        return null;
                    case "phfl":
                        warn("照片滤镜 (Photo Filter / phfl) 调整暂不支持，已跳过。");
                        return null;
                    default:
                        warn("未知调整类型 '" + key + "'，已跳过。");
                        return null;
                }
            }
            catch (Exception e)
            {
                warn("解析调整层 " + key + " 失败: " + e.Message);
                return null;
            }
        }

        private static int ClampInt(int v, int lo, int hi) { return v < lo ? lo : (v > hi ? hi : v); }

        // ------------------------------------------------------------------ Hue / Saturation

        private static PsdAdjustmentOp ParseHueSat(byte[] d)
        {
            if (d.Length < 100) throw new PsdException("hue2 block too short (" + d.Length + ").");
            int version = (d[0] << 8) | d[1];
            bool colorize = d[2] != 0;
            short colorH = (short)((d[4] << 8) | d[5]);
            short colorS = (short)((d[6] << 8) | d[7]);
            short colorL = (short)((d[8] << 8) | d[9]);
            short masterH = (short)((d[10] << 8) | d[11]);
            short masterS = (short)((d[12] << 8) | d[13]);
            short masterL = (short)((d[14] << 8) | d[15]);
            var ranges = new HueRange[6];
            for (int i = 0; i < 6; i++)
            {
                int at = 16 + i * 14;
                short bl = (short)((d[at] << 8) | d[at + 1]);
                short tl = (short)((d[at + 2] << 8) | d[at + 3]);
                short tr = (short)((d[at + 4] << 8) | d[at + 5]);
                short br = (short)((d[at + 6] << 8) | d[at + 7]);
                short h = (short)((d[at + 8] << 8) | d[at + 9]);
                short s = (short)((d[at + 10] << 8) | d[at + 11]);
                short l = (short)((d[at + 12] << 8) | d[at + 13]);
                ranges[i] = new HueRange
                {
                    Hue = h, Saturation = s, Lightness = l,
                    Bounds = HueRange.CanonicalBounds(new[] { (double)bl, tl, tr, br }),
                };
            }
            return new HueSaturationAdjustment
            {
                Colorize = colorize,
                ColorHue = colorH, ColorSat = colorS, ColorLight = colorL,
                MasterHue = masterH, MasterSat = masterS, MasterLight = masterL,
                Ranges = ranges,
            };
        }

        private sealed class HueRange
        {
            public double Hue, Saturation, Lightness;
            public double[] Bounds; // [BL, TL, TR, BR]

            public bool IsNeutral { get { return Hue == 0 && Saturation == 0 && Lightness == 0; } }

            public static double[] CanonicalBounds(double[] b)
            {
                if (b == null || b.Length < 4) return new double[] { -45, -15, 15, 45 };
                var o = new double[4];
                o[0] = b[0];
                for (int k = 1; k < 4; k++)
                {
                    double diff = b[k] - o[k - 1];
                    diff = diff - Math.Floor(diff / 360.0) * 360.0;
                    o[k] = Math.Min(o[k - 1] + diff, o[0] + 359.0);
                }
                double centre = (o[1] + o[2]) / 2.0;
                double shift = ((centre + 30.0) - Math.Floor((centre + 30.0) / 360.0) * 360.0) - 30.0 - centre;
                for (int k = 0; k < 4; k++) o[k] += shift;
                return o;
            }

            public double Weight(double deg)
            {
                double a = Bounds[0];
                double Rel(double x)
                {
                    double r = x - a;
                    r = r - Math.Floor(r / 360.0) * 360.0;
                    return r;
                }
                double b = Rel(Bounds[1]);
                double c = Math.Max(Rel(Bounds[2]), b);
                double dd = Math.Max(Rel(Bounds[3]), c);
                double h = Rel(deg);
                if (h <= b) return b <= 0 ? 1.0 : h / b;
                if (h <= c) return 1.0;
                if (h <= dd) return dd <= c ? 1.0 : (dd - h) / (dd - c);
                return 0.0;
            }
        }

        private sealed class HueSaturationAdjustment : PsdAdjustmentOp
        {
            public bool Colorize;
            public double ColorHue, ColorSat, ColorLight;
            public double MasterHue, MasterSat, MasterLight;
            public HueRange[] Ranges;

            public override void Transform(ref double r, ref double g, ref double b)
            {
                if (Colorize)
                {
                    double h, s, l;
                    RgbToHsl(r, g, b, out h, out s, out l);
                    h = ColorHue / 360.0;
                    h = h - Math.Floor(h);
                    s = ColorSat / 100.0;
                    l = ApplyLightnessScalar(l, ColorLight / 100.0);
                    HslToRgb(h, s, l, out r, out g, out b);
                    return;
                }
                double mh = MasterHue / 360.0, ms = MasterSat / 100.0, ml = MasterLight / 100.0;
                bool anyRange = false;
                if (Ranges != null)
                {
                    foreach (var rg in Ranges) if (rg != null && !rg.IsNeutral) { anyRange = true; break; }
                }
                if (ms == 0 && mh == 0 && ml == 0 && !anyRange) return;
                // master lightness is applied on RGB before HSL conversion
                if (ml != 0)
                {
                    r = ApplyLightnessScalar(r, ml);
                    g = ApplyLightnessScalar(g, ml);
                    b = ApplyLightnessScalar(b, ml);
                }
                double H, S, L;
                RgbToHsl(r, g, b, out H, out S, out L);
                double crHue = 0, crSat = 0, crLight = 0;
                if (anyRange)
                {
                    double baseHue = H;
                    foreach (var rg in Ranges)
                    {
                        if (rg == null || rg.IsNeutral) continue;
                        double mask = rg.Weight(baseHue * 360.0);
                        if (mask <= 0) continue;
                        crHue += (rg.Hue / 360.0) * mask;
                        crLight += (rg.Lightness / 100.0) * mask;
                        crLight = Clamp(crLight, -1, 1);
                        double satN = rg.Saturation / 100.0;
                        if (satN == 0) continue;
                        double contribution;
                        if (satN > 0)
                        {
                            double exp = 1.5 / (1.0 - Math.Pow(satN, 4.0) + 0.05);
                            contribution = satN * (1.0 - Math.Pow(1.0 - mask, exp));
                        }
                        else
                        {
                            contribution = satN * mask;
                        }
                        crSat = Clamp(crSat + contribution, -1, 1);
                    }
                }
                // color-range lightness in HSV space
                double v = L + S * Math.Min(L, 1.0 - L);
                double sv = v > 1e-9 ? 2.0 * (1.0 - L / v) : 0.0;
                if (sv < 0) sv = 0;
                if (sv > 1) sv = 1;
                double value2 = crLight >= 0 ? v : v * (1.0 + crLight * sv);
                value2 = Clamp(value2, 0, 1);
                double sat2;
                if (crLight >= 0) sat2 = sv * (1.0 - crLight);
                else
                {
                    double div = 1.0 / (sv + 1e-3);
                    sat2 = 1.0 + (div - 1.0) / (Math.Abs(crLight) - div + 1e-3);
                }
                sat2 = Clamp(sat2, 0, 1);
                // back to HSL
                double L2 = value2 * (1.0 - sat2 * 0.5);
                double S2 = 0;
                double denom = Math.Min(L2, 1.0 - L2);
                if (denom > 1e-9) S2 = (value2 - L2) / denom;
                S2 = Clamp(S2, 0, 1);
                // hue and saturation
                double H2 = H + crHue + mh;
                H2 = H2 - Math.Floor(H2);
                S2 = ApplySaturation(S2, ms);
                S2 = ApplySaturation(S2, crSat);
                HslToRgb(H2, S2, L2, out r, out g, out b);
            }
        }

        private static double ApplyLightnessScalar(double c, double light)
        {
            if (light > 0) return Clamp(c * (1.0 - light) + light, 0, 1);
            if (light < 0) return Clamp(c * (1.0 + light), 0, 1);
            return c;
        }

        private static double ApplySaturation(double s, double sat)
        {
            double o = sat > 0 ? s / (1.0 - sat + 0.01) : s * (1.0 + sat);
            return Clamp(o, 0, 1);
        }

        private static double Clamp(double v, double lo, double hi) { return v < lo ? lo : (v > hi ? hi : v); }

        // HSL conversions matching the reference implementation.
        internal static void RgbToHsl(double r, double g, double b, out double h, out double s, out double l)
        {
            double mn = Math.Min(r, Math.Min(g, b));
            double mx = Math.Max(r, Math.Max(g, b));
            double delta = mx - mn;
            l = 0.5 * (mx + mn);
            s = 0;
            if (delta > 1e-9)
            {
                double den = 1.0 - Math.Abs(2.0 * l - 1.0);
                s = den > 1e-12 ? delta / den : 0;
            }
            h = 0;
            if (delta > 1e-9)
            {
                if (mx == r) h = Mod6((g - b) / delta);
                else if (mx == g) h = ((b - r) / delta) + 2.0;
                else h = ((r - g) / delta) + 4.0;
                h *= 1.0 / 6.0;
            }
            h = h - Math.Floor(h);
        }

        private static double Mod6(double x)
        {
            double m = x % 6.0;
            return m < 0 ? m + 6.0 : m;
        }

        internal static void HslToRgb(double h, double s, double l, out double r, out double g, out double b)
        {
            double c = (1.0 - Math.Abs(2.0 * l - 1.0)) * s;
            double hh = h * 6.0;
            double x = c * (1.0 - Math.Abs((hh % 2.0) - 1.0));
            double r1 = 0, g1 = 0, b1 = 0;
            if (hh < 1) { r1 = c; g1 = x; b1 = 0; }
            else if (hh < 2) { r1 = x; g1 = c; b1 = 0; }
            else if (hh < 3) { r1 = 0; g1 = c; b1 = x; }
            else if (hh < 4) { r1 = 0; g1 = x; b1 = c; }
            else if (hh < 5) { r1 = x; g1 = 0; b1 = c; }
            else { r1 = c; g1 = 0; b1 = x; }
            double m = l - c * 0.5;
            r = Clamp(r1 + m, 0, 1);
            g = Clamp(g1 + m, 0, 1);
            b = Clamp(b1 + m, 0, 1);
        }

        // ------------------------------------------------------------------ Curves

        private static PsdAdjustmentOp ParseCurves(byte[] d, Action<string> warn)
        {
            if (d.Length < 7) throw new PsdException("curv block too short.");
            var r = new ByteReader(d);
            bool isMap = r.ReadU8() != 0;
            int version = r.ReadU16();
            uint countMap = r.ReadU32();
            if (version != 1 && version != 4) throw new PsdException("Unsupported curves version " + version + ".");
            int count = version == 1 ? PopCount(countMap) : (int)Math.Min(countMap, 32);
            // Main curve records
            var mainMaps = new List<byte[]>();
            var mainPoints = new List<List<double[]>>();
            for (int i = 0; i < count; i++)
            {
                if (isMap)
                {
                    if (r.Remaining < 256) break;
                    mainMaps.Add(r.ReadBytes(256));
                }
                else
                {
                    if (r.Remaining < 2) break;
                    int n = r.ReadU16();
                    if (n < 0 || n > 64 || r.Remaining < n * 4) break;
                    var pts = new List<double[]>(n);
                    for (int k = 0; k < n; k++)
                    {
                        int outv = r.ReadU16();
                        int inv = r.ReadU16();
                        pts.Add(new[] { (double)outv, (double)inv }); // (output, input) as stored
                    }
                    mainPoints.Add(pts);
                }
            }
            // Optional "Crv " extra records (authoritative channel mapping)
            var channelCurves = new Dictionary<int, CurveData>();
            bool hasExtra = false;
            if (r.Remaining >= 12)
            {
                int save = r.Pos;
                string sig = r.ReadAscii(4);
                if (sig == "Crv ")
                {
                    int ev = r.ReadU16();
                    uint ec = r.ReadU32();
                    if (ec <= 32)
                    {
                        bool ok = true;
                        for (uint i = 0; i < ec; i++)
                        {
                            if (r.Remaining < 4) { ok = false; break; }
                            int ch = r.ReadU16();
                            if (isMap)
                            {
                                if (r.Remaining < 256) { ok = false; break; }
                                var map = r.ReadBytes(256);
                                channelCurves[ch] = CurveData.FromMap(map);
                            }
                            else
                            {
                                int n = r.ReadU16();
                                if (n < 0 || n > 64 || r.Remaining < n * 4) { ok = false; break; }
                                var pts = new List<double[]>(n);
                                for (int k = 0; k < n; k++)
                                {
                                    int outv = r.ReadU16();
                                    int inv = r.ReadU16();
                                    pts.Add(new[] { (double)outv, (double)inv });
                                }
                                channelCurves[ch] = CurveData.FromPoints(pts);
                            }
                        }
                        hasExtra = ok && channelCurves.Count > 0;
                        if (!ok) r.Pos = save;
                    }
                }
                else r.Pos = save;
            }
            if (!hasExtra)
            {
                // Fallback: assign the main records to channels (master, R, G, B, ...).
                for (int i = 0; i < count; i++)
                {
                    if (isMap) channelCurves[i] = CurveData.FromMap(mainMaps[i]);
                    else channelCurves[i] = CurveData.FromPoints(mainPoints[i]);
                }
                if (version == 4) warn("曲线调整层 (curv v4) 缺少 Crv 通道映射，已按 [主通道, R, G, B] 顺序推断。");
            }
            var adj = new CurvesAdjustment();
            CurveData cd;
            if (channelCurves.TryGetValue(1, out cd)) adj.ChannelLut[0] = cd.BuildLut();
            if (channelCurves.TryGetValue(2, out cd)) adj.ChannelLut[1] = cd.BuildLut();
            if (channelCurves.TryGetValue(3, out cd)) adj.ChannelLut[2] = cd.BuildLut();
            if (channelCurves.TryGetValue(0, out cd)) adj.MasterLut = cd.BuildLut();
            return adj;
        }

        private static int PopCount(uint v)
        {
            int c = 0;
            while (v != 0) { c += (int)(v & 1); v >>= 1; }
            return c;
        }

        private sealed class CurveData
        {
            public byte[] Map;             // 256-entry direct map (0..255) when pencil/map
            public List<double[]> Points;  // (output, input) pairs
            public bool IsIdentity;

            public static CurveData FromMap(byte[] map)
            {
                return new CurveData { Map = map, IsIdentity = false };
            }

            public static CurveData FromPoints(List<double[]> pts)
            {
                var cd = new CurveData { Points = pts };
                if (pts == null || pts.Count < 2) cd.IsIdentity = true;
                return cd;
            }

            public byte[] BuildLut()
            {
                // Returns 256 entries mapping input 0..255 -> output 0..255.
                var lut = new byte[256];
                if (Map != null)
                {
                    for (int i = 0; i < 256; i++) lut[i] = Map[i];
                    return lut;
                }
                if (IsIdentity || Points == null || Points.Count < 2)
                {
                    for (int i = 0; i < 256; i++) lut[i] = (byte)i;
                    return lut;
                }
                var xs = new List<double>();
                var ys = new List<double>();
                foreach (var p in Points)
                {
                    double x = p[1] / 255.0;
                    double y = p[0] / 255.0;
                    xs.Add(x); ys.Add(y);
                }
                // Sort by input; drop duplicate inputs (keep last).
                var order = new List<int>();
                for (int i = 0; i < xs.Count; i++) order.Add(i);
                order.Sort((a, b) => xs[a].CompareTo(xs[b]));
                var sx = new List<double>();
                var sy = new List<double>();
                for (int k = 0; k < order.Count; k++)
                {
                    int idx = order[k];
                    if (sx.Count > 0 && Math.Abs(xs[idx] - sx[sx.Count - 1]) < 1e-9)
                    {
                        sy[sy.Count - 1] = ys[idx];
                        continue;
                    }
                    sx.Add(xs[idx]); sy.Add(ys[idx]);
                }
                if (sx.Count < 2)
                {
                    for (int i = 0; i < 256; i++) lut[i] = (byte)PsdCheck.Clamp((int)Math.Round(sy.Count > 0 ? sy[0] * 255.0 : i), 0, 255);
                    return lut;
                }
                var spline = new NaturalCubicSpline(sx.ToArray(), sy.ToArray());
                double xmin = sx[0], xmax = sx[sx.Count - 1];
                for (int i = 0; i < 256; i++)
                {
                    double t = i / 255.0;
                    double tc = t < xmin ? xmin : (t > xmax ? xmax : t);
                    double y = spline.Evaluate(tc);
                    lut[i] = PsdCheck.ToByte(Clamp(y, 0, 1));
                }
                return lut;
            }
        }

        private sealed class CurvesAdjustment : PsdAdjustmentOp
        {
            public byte[][] ChannelLut = new byte[3][]; // R, G, B
            public byte[] MasterLut;

            public override bool IsNoOp
            {
                get { return ChannelLut[0] == null && ChannelLut[1] == null && ChannelLut[2] == null && MasterLut == null; }
            }

            public override void Transform(ref double r, ref double g, ref double b)
            {
                int ri = (int)(r * 255.0 + 0.5), gi = (int)(g * 255.0 + 0.5), bi = (int)(b * 255.0 + 0.5);
                ri = ri < 0 ? 0 : (ri > 255 ? 255 : ri);
                gi = gi < 0 ? 0 : (gi > 255 ? 255 : gi);
                bi = bi < 0 ? 0 : (bi > 255 ? 255 : bi);
                if (ChannelLut[0] != null) ri = ChannelLut[0][ri];
                if (ChannelLut[1] != null) gi = ChannelLut[1][gi];
                if (ChannelLut[2] != null) bi = ChannelLut[2][bi];
                if (MasterLut != null) { ri = MasterLut[ri]; gi = MasterLut[gi]; bi = MasterLut[bi]; }
                r = ri / 255.0; g = gi / 255.0; b = bi / 255.0;
            }
        }

        // ------------------------------------------------------------------ Channel Mixer

        private static PsdAdjustmentOp ParseChannelMixer(byte[] d)
        {
            if (d.Length < 44) throw new PsdException("mixr block too short (" + d.Length + ").");
            var r = new ByteReader(d);
            int version = r.ReadU16();
            int mono = r.ReadU16();
            if (version != 1) throw new PsdException("Unsupported channel mixer version " + version + ".");
            var recs = new double[4][];
            for (int i = 0; i < 4; i++)
            {
                recs[i] = new double[5];
                for (int k = 0; k < 5; k++) recs[i][k] = r.ReadS16() / 100.0;
            }
            return new ChannelMixerAdjustment { Monochrome = mono != 0, Rows = recs };
        }

        private sealed class ChannelMixerAdjustment : PsdAdjustmentOp
        {
            public bool Monochrome;
            public double[][] Rows; // 4 x [R,G,B,black,const]

            public override void Transform(ref double r, ref double g, ref double b)
            {
                if (Monochrome)
                {
                    var m = Rows[0];
                    double gray = m[0] * r + m[1] * g + m[2] * b + m[4];
                    gray = Clamp(gray, 0, 1);
                    r = g = b = gray;
                    return;
                }
                double nr = Rows[0][0] * r + Rows[0][1] * g + Rows[0][2] * b + Rows[0][4];
                double ng = Rows[1][0] * r + Rows[1][1] * g + Rows[1][2] * b + Rows[1][4];
                double nb = Rows[2][0] * r + Rows[2][1] * g + Rows[2][2] * b + Rows[2][4];
                r = Clamp(nr, 0, 1); g = Clamp(ng, 0, 1); b = Clamp(nb, 0, 1);
            }
        }

        // ------------------------------------------------------------------ Gradient Map

        private static PsdAdjustmentOp ParseGradientMap(byte[] d, Action<string> warn)
        {
            if (d.Length < 12) throw new PsdException("grdm block too short.");
            var r = new ByteReader(d);
            int version = r.ReadU16();
            bool reverse = r.ReadU8() != 0;
            bool dither = r.ReadU8() != 0;
            if (version == 3) r.Skip(4); // interpolation method ("Gcls"/"Perc"/"Smlt"/"Lnr ")
            if (version != 1 && version != 3) throw new PsdException("Unsupported gradient map version " + version + ".");
            ReadUnicodeString(r); // gradient name
            int nStops = r.ReadU16();
            if (nStops > 128) throw new PsdException("Too many gradient stops.");
            var stops = new List<GradientStop>();
            bool anyCompBig = false;
            for (int i = 0; i < nStops; i++)
            {
                if (r.Remaining < 20) break;
                uint loc = r.ReadU32();
                uint mid = r.ReadU32();
                int space = r.ReadU16();
                int c0 = r.ReadU16(), c1 = r.ReadU16(), c2 = r.ReadU16(), c3 = r.ReadU16();
                if (c0 > 255 || c1 > 255 || c2 > 255 || c3 > 255) anyCompBig = true;
                r.Skip(2);
                if (space != 0 && space != 8)
                {
                    warn("渐变映射 (grdm) 使用非 RGB 颜色空间 " + space + "，已按 RGB 处理。");
                }
                double r0 = c0, g0 = c1, b0 = c2;
                stops.Add(new GradientStop { Pos = loc / 4096.0, R = r0, G = g0, B = b0 });
            }
            // Normalize component scale: 0..65535 or 0..255.
            double scale = anyCompBig ? 65535.0 : 255.0;
            foreach (var s in stops) { s.R /= scale; s.G /= scale; s.B /= scale; }
            if (stops.Count < 2)
            {
                warn("渐变映射 (grdm) 色标不足 2 个，已跳过。");
                return null;
            }
            stops.Sort((a, b) => a.Pos.CompareTo(b.Pos));
            return new GradientMapAdjustment { Stops = stops.ToArray(), Reverse = reverse };
        }

        private static void ReadUnicodeString(ByteReader r)
        {
            uint chars = r.ReadU32();
            if (chars > 100000) throw new PsdException("Unicode string too long.");
            r.Skip((int)chars * 2);
        }

        private sealed class GradientStop { public double Pos, R, G, B; }

        private sealed class GradientMapAdjustment : PsdAdjustmentOp
        {
            public GradientStop[] Stops;
            public bool Reverse;

            private void Lookup(double t, out double r, out double g, out double b)
            {
                if (t <= Stops[0].Pos) { r = Stops[0].R; g = Stops[0].G; b = Stops[0].B; return; }
                int last = Stops.Length - 1;
                if (t >= Stops[last].Pos) { r = Stops[last].R; g = Stops[last].G; b = Stops[last].B; return; }
                for (int i = 0; i < last; i++)
                {
                    if (t >= Stops[i].Pos && t <= Stops[i + 1].Pos)
                    {
                        double span = Stops[i + 1].Pos - Stops[i].Pos;
                        double u = span > 1e-9 ? (t - Stops[i].Pos) / span : 0;
                        r = Stops[i].R + (Stops[i + 1].R - Stops[i].R) * u;
                        g = Stops[i].G + (Stops[i + 1].G - Stops[i].G) * u;
                        b = Stops[i].B + (Stops[i + 1].B - Stops[i].B) * u;
                        return;
                    }
                }
                r = Stops[last].R; g = Stops[last].G; b = Stops[last].B;
            }

            public override void Transform(ref double r, ref double g, ref double b)
            {
                // Photoshop maps the luminance of the pixel through the gradient.
                double lum = 0.3 * r + 0.59 * g + 0.11 * b;
                double t = Reverse ? 1.0 - lum : lum;
                Lookup(Clamp(t, 0, 1), out r, out g, out b);
            }
        }

        // ------------------------------------------------------------------ Levels

        private struct LevelRecord
        {
            public int InFloor, InCeil, OutFloor, OutCeil, Gamma;
        }

        private static PsdAdjustmentOp ParseLevels(byte[] d)
        {
            if (d.Length < 2 + 29 * 10) throw new PsdException("levl block too short.");
            var r = new ByteReader(d);
            int version = r.ReadU16();
            if (version != 2) throw new PsdException("Unsupported levels version " + version + ".");
            var recs = new LevelRecord[29];
            for (int i = 0; i < 29; i++)
            {
                recs[i] = new LevelRecord
                {
                    InFloor = r.ReadU16(), InCeil = r.ReadU16(), OutFloor = r.ReadU16(), OutCeil = r.ReadU16(), Gamma = r.ReadU16(),
                };
            }
            var adj = new LevelsAdjustment();
            adj.MasterLut = BuildLevelsLut(recs[0]);
            for (int c = 0; c < 3; c++) adj.ChannelLut[c] = BuildLevelsLut(recs[1 + c]);
            return adj;
        }

        private static byte[] BuildLevelsLut(LevelRecord rec)
        {
            var lut = new byte[256];
            double inBlack = rec.InFloor / 255.0;
            double inWhite = rec.InCeil / 255.0;
            double gamma = Clamp(rec.Gamma / 100.0, 0.01, 9.99);
            double outBlack = rec.OutFloor / 255.0;
            double outWhite = rec.OutCeil / 255.0;
            double scale = Math.Abs(inWhite - inBlack) > 1e-9 ? (inWhite - inBlack) : 1.0;
            for (int i = 0; i < 256; i++)
            {
                double t = i / 255.0;
                double v = (t - inBlack) / scale;
                v = Clamp(v, 0, 1);
                v = Math.Pow(v, 1.0 / gamma);
                v = Clamp(v, 0, 1);
                v = v * (outWhite - outBlack) + outBlack;
                lut[i] = PsdCheck.ToByte(Clamp(v, 0, 1));
            }
            return lut;
        }

        private sealed class LevelsAdjustment : PsdAdjustmentOp
        {
            public byte[] MasterLut;
            public byte[][] ChannelLut = new byte[3][];
            public override void Transform(ref double r, ref double g, ref double b)
            {
                int ri = (int)(r * 255.0 + 0.5), gi = (int)(g * 255.0 + 0.5), bi = (int)(b * 255.0 + 0.5);
                ri = ri < 0 ? 0 : (ri > 255 ? 255 : ri); gi = gi < 0 ? 0 : (gi > 255 ? 255 : gi); bi = bi < 0 ? 0 : (bi > 255 ? 255 : bi);
                if (ChannelLut[0] != null) ri = ChannelLut[0][ri];
                if (ChannelLut[1] != null) gi = ChannelLut[1][gi];
                if (ChannelLut[2] != null) bi = ChannelLut[2][bi];
                if (MasterLut != null) { ri = MasterLut[ri]; gi = MasterLut[gi]; bi = MasterLut[bi]; }
                r = ri / 255.0; g = gi / 255.0; b = bi / 255.0;
            }
        }

        // ------------------------------------------------------------------ Exposure

        private static PsdAdjustmentOp ParseExposure(byte[] d)
        {
            if (d.Length < 14) throw new PsdException("expA block too short.");
            var r = new ByteReader(d);
            int version = r.ReadU16();
            double exposure = r.ReadF32();
            double offset = r.ReadF32();
            double gamma = r.ReadF32();
            if (double.IsNaN(exposure) || double.IsInfinity(exposure)) exposure = 0;
            if (double.IsNaN(offset) || double.IsInfinity(offset)) offset = 0;
            if (double.IsNaN(gamma) || double.IsInfinity(gamma) || gamma <= 0) gamma = 1.0;
            gamma = Clamp(gamma, 0.01, 9.99);
            const double colorGamma = 2.2;
            var lut = new byte[256];
            double mult = Math.Pow(2.0, exposure);
            for (int i = 0; i < 256; i++)
            {
                double t = i / 255.0;
                double v = Math.Pow(t, colorGamma);
                v *= mult;
                v = Clamp(v + offset, 0, 1);
                v = Math.Pow(v, 1.0 / gamma);
                v = Math.Pow(v, 1.0 / colorGamma);
                lut[i] = PsdCheck.ToByte(Clamp(v, 0, 1));
            }
            return new LutAdjustment { Lut = lut };
        }

        private sealed class LutAdjustment : PsdAdjustmentOp
        {
            public byte[] Lut;
            public override void Transform(ref double r, ref double g, ref double b)
            {
                r = Lut[ToIndex(r)] / 255.0;
                g = Lut[ToIndex(g)] / 255.0;
                b = Lut[ToIndex(b)] / 255.0;
            }
            private static int ToIndex(double v)
            {
                int i = (int)(v * 255.0 + 0.5);
                return i < 0 ? 0 : (i > 255 ? 255 : i);
            }
        }

        // ------------------------------------------------------------------ Vibrance

        private static PsdAdjustmentOp ParseVibrance(byte[] d, RawLayer layer)
        {
            PsdDescriptor desc = null;
            try
            {
                byte[] cged = layer != null ? layer.Block("vibA") : d;
                desc = PsdDescriptorParser.ParseBlock(d);
            }
            catch (Exception e)
            {
                throw new PsdException("vibA descriptor parse failed: " + e.Message);
            }
            double vibrance = desc.GetDouble("vibrance", 0);
            double saturation = desc.GetDouble("Strt", 0);
            return new VibranceAdjustment { Vibrance = Clamp(vibrance, -100, 100), Saturation = Clamp(saturation, -100, 100) };
        }

        private sealed class VibranceAdjustment : PsdAdjustmentOp
        {
            public double Vibrance, Saturation;

            public override bool IsNoOp { get { return Vibrance == 0 && Saturation == 0; } }

            public override void Transform(ref double r, ref double g, ref double b)
            {
                // Approximation of Photoshop Vibrance: saturation is scaled in HSL space;
                // vibrance boosts low-saturation pixels more than already-saturated ones.
                double h, s, l;
                PsdAdjustments.RgbToHsl(r, g, b, out h, out s, out l);
                if (Saturation != 0)
                {
                    double sat = Saturation / 100.0;
                    s = sat > 0 ? s / (1.0 - sat + 0.01) : s * (1.0 + sat);
                    s = Clamp(s, 0, 1);
                }
                if (Vibrance != 0)
                {
                    double vib = Vibrance / 100.0;
                    if (vib > 0) s = Clamp(s + vib * (1.0 - s) * 0.5, 0, 1);
                    else s = Clamp(s * (1.0 + vib * 0.5), 0, 1);
                }
                PsdAdjustments.HslToRgb(h, s, l, out r, out g, out b);
            }
        }

        // ------------------------------------------------------------------ Color Balance

        private static PsdAdjustmentOp ParseColorBalance(byte[] d)
        {
            if (d.Length < 19) throw new PsdException("blnc block too short.");
            var r = new ByteReader(d);
            var adj = new ColorBalanceAdjustment();
            adj.Shadows = new double[] { r.ReadS16(), r.ReadS16(), r.ReadS16() };
            adj.Midtones = new double[] { r.ReadS16(), r.ReadS16(), r.ReadS16() };
            adj.Highlights = new double[] { r.ReadS16(), r.ReadS16(), r.ReadS16() };
            adj.PreserveLuminosity = r.ReadU8() != 0;
            return adj;
        }

        private sealed class ColorBalanceAdjustment : PsdAdjustmentOp
        {
            public double[] Shadows, Midtones, Highlights;
            public bool PreserveLuminosity;

            public override bool IsNoOp
            {
                get
                {
                    foreach (var v in Shadows) if (v != 0) return false;
                    foreach (var v in Midtones) if (v != 0) return false;
                    foreach (var v in Highlights) if (v != 0) return false;
                    return true;
                }
            }

            public override void Transform(ref double r, ref double g, ref double b)
            {
                // GIMP-style color balance: weights for shadows / midtones / highlights derived from
                // lightness, then a per-channel shift in [-1, 1] scaled by 0.5.
                double lightness = (Math.Max(r, Math.Max(g, b)) + Math.Min(r, Math.Min(g, b))) * 0.5;
                double a = 0.25, bb = 0.333, c = 0.333;
                double sw = Clamp((lightness - bb) / -a + 0.5, 0, 1);
                double mw = Clamp((lightness - c) / bb + 0.5, 0, 1);
                double hw = Clamp((lightness + bb - 1.0) / -c + 0.5, 0, 1);
                double[] shift = new double[3];
                for (int i = 0; i < 3; i++)
                {
                    shift[i] = (Shadows[i] * sw + Midtones[i] * mw + Highlights[i] * hw) / 100.0 * 0.5;
                }
                double nr = Clamp(r + shift[0], 0, 1);
                double ng = Clamp(g + shift[1], 0, 1);
                double nb = Clamp(b + shift[2], 0, 1);
                if (PreserveLuminosity)
                {
                    double oldL = 0.3 * r + 0.59 * g + 0.11 * b;
                    double newL = 0.3 * nr + 0.59 * ng + 0.11 * nb;
                    double d = newL > 1e-9 ? oldL / newL : 0;
                    nr = Clamp(nr * d, 0, 1); ng = Clamp(ng * d, 0, 1); nb = Clamp(nb * d, 0, 1);
                }
                r = nr; g = ng; b = nb;
            }
        }

        // ------------------------------------------------------------------ Selective Color

        private static PsdAdjustmentOp ParseSelectiveColor(byte[] d)
        {
            if (d.Length < 84) throw new PsdException("selc block too short.");
            var r = new ByteReader(d);
            int version = r.ReadU16();
            int method = r.ReadU16();
            var adj = new SelectiveColorAdjustment { Relative = method == 0 };
            for (int i = 0; i < 10; i++)
            {
                short c = r.ReadS16(), m = r.ReadS16(), y = r.ReadS16(), k = r.ReadS16();
                if (i >= 1 && i <= 9)
                {
                    adj.Adjust[i - 1, 0] = c; adj.Adjust[i - 1, 1] = m; adj.Adjust[i - 1, 2] = y; adj.Adjust[i - 1, 3] = k;
                }
            }
            return adj;
        }

        private sealed class SelectiveColorAdjustment : PsdAdjustmentOp
        {
            public bool Relative;
            public double[,] Adjust = new double[9, 4]; // reds, yellows, greens, cyans, blues, magentas, whites, neutrals, blacks

            private static readonly double[] HueCenters = { 0, 60, 120, 180, 240, 300 };

            public override bool IsNoOp
            {
                get { for (int i = 0; i < 9; i++) for (int k = 0; k < 4; k++) if (Adjust[i, k] != 0) return false; return true; }
            }

            public override void Transform(ref double r, ref double g, ref double b)
            {
                // Convert to CMY (ink) space, weight the pixel into the 6 hue ranges + whites/neutrals/blacks,
                // apply the CMYK deltas, convert back.
                double c = 1.0 - r, m = 1.0 - g, y = 1.0 - b;
                double h = 0, s = 0, l = 0;
                PsdAdjustments.RgbToHsl(r, g, b, out h, out s, out l);
                double deg = h * 360.0;
                double[] w = new double[9];
                for (int i = 0; i < 6; i++)
                {
                    double d = Math.Abs(deg - HueCenters[i]);
                    if (d > 180) d = 360 - d;
                    w[i] = d <= 30 ? 1.0 : (d >= 60 ? 0.0 : (60 - d) / 30.0);
                }
                // whites / neutrals / blacks by lightness
                double wN = Clamp(1.0 - Math.Abs(l - 0.5) * 4.0, 0, 1) * (1.0 - s * 0.5);
                double wW = Clamp((l - 0.75) * 4.0, 0, 1) * (1.0 - s);
                double wB = Clamp((0.25 - l) * 4.0, 0, 1);
                w[6] = wW; w[7] = wN; w[8] = wB;
                double dc = 0, dm = 0, dy = 0, dk = 0;
                for (int i = 0; i < 9; i++)
                {
                    if (w[i] <= 0) continue;
                    dc += Adjust[i, 0] * w[i];
                    dm += Adjust[i, 1] * w[i];
                    dy += Adjust[i, 2] * w[i];
                    dk += Adjust[i, 3] * w[i];
                }
                dc /= 100.0; dm /= 100.0; dy /= 100.0; dk /= 100.0;
                if (Relative)
                {
                    c = Clamp(c + c * dc, 0, 1);
                    m = Clamp(m + m * dm, 0, 1);
                    y = Clamp(y + y * dy, 0, 1);
                    double kk = 1.0 - dk;
                    c *= kk; m *= kk; y *= kk;
                }
                else
                {
                    double kk = 1.0 - dk;
                    c = Clamp((c + dc) * kk, 0, 1);
                    m = Clamp((m + dm) * kk, 0, 1);
                    y = Clamp((y + dy) * kk, 0, 1);
                }
                r = Clamp(1.0 - c, 0, 1);
                g = Clamp(1.0 - m, 0, 1);
                b = Clamp(1.0 - y, 0, 1);
            }
        }

        // ------------------------------------------------------------------ Brightness / Contrast

        private static PsdAdjustmentOp ParseBrightnessContrast(byte[] d, RawLayer layer)
        {
            double brightness = 0, contrast = 0;
            bool legacy = true;
            byte[] cged = layer != null ? layer.Block("CgEd") : null;
            bool haveModern = false;
            if (cged != null)
            {
                try
                {
                    var desc = PsdDescriptorParser.ParseBlock(cged);
                    if (desc != null && (desc.Has("Brgh") || desc.Has("Cntr")))
                    {
                        brightness = desc.GetDouble("Brgh", 0);
                        contrast = desc.GetDouble("Cntr", 0);
                        legacy = desc.GetBool("useLegacy", false);
                        haveModern = true;
                    }
                }
                catch { }
            }
            if (!haveModern)
            {
                if (d.Length < 4) throw new PsdException("brit block too short.");
                brightness = (short)((d[0] << 8) | d[1]);
                contrast = (short)((d[2] << 8) | d[3]);
                legacy = true;
            }
            // Legacy algorithm (also used as approximation for the modern one).
            var lut = new byte[256];
            double shift = brightness / 255.0;
            const double pivot = 127.0 / 255.0;
            double slope;
            if (contrast > 0) slope = 100.0 / Math.Max(100.0 - contrast, 1e-9);
            else slope = (100.0 + contrast) / 100.0;
            for (int i = 0; i < 256; i++)
            {
                double t = i / 255.0;
                double v;
                if (contrast > 0) v = (t + shift - pivot) * slope + pivot;
                else v = (t - pivot) * slope + pivot + shift;
                lut[i] = PsdCheck.ToByte(Clamp(v, 0, 1));
            }
            return new LutAdjustment { Lut = lut, Label = legacy ? null : "近似(非传统亮度/对比度)" };
        }

        // ------------------------------------------------------------------ Black & White

        private static PsdAdjustmentOp ParseBlackWhite(byte[] d, Action<string> warn)
        {
            try
            {
                var desc = PsdDescriptorParser.ParseBlock(d);
                double[] w = { desc.GetDouble("Rd  ", 40), desc.GetDouble("Yllw", 60), desc.GetDouble("Grn ", 40), desc.GetDouble("Cyn ", 60), desc.GetDouble("Bl  ", 20), desc.GetDouble("Mgnt", 80) };
                bool useTint = desc.GetBool("useTint", false);
                double[] tint = null;
                if (useTint)
                {
                    var td = desc.GetDesc("tintColor");
                    tint = PsdColorUtil.ReadColor(td, 0.85, 0.80, 0.70);
                }
                return new BlackWhiteAdjustment { Weights = w, Tint = tint };
            }
            catch (Exception e)
            {
                throw new PsdException("blwh descriptor parse failed: " + e.Message);
            }
        }

        private sealed class BlackWhiteAdjustment : PsdAdjustmentOp
        {
            public double[] Weights; // reds, yellows, greens, cyans, blues, magentas (percent)
            public double[] Tint;    // null = grayscale

            public override void Transform(ref double r, ref double g, ref double b)
            {
                // Standard Photoshop B&W mix: weights applied to hue range membership.
                double h, s, l;
                PsdAdjustments.RgbToHsl(r, g, b, out h, out s, out l);
                double deg = h * 360.0;
                double[] centers = { 0, 60, 120, 180, 240, 300 };
                double gray;
                if (s < 1e-6)
                {
                    gray = r; // neutral stays as is
                }
                else
                {
                    double sum = 0, wsum = 0;
                    for (int i = 0; i < 6; i++)
                    {
                        double dd = Math.Abs(deg - centers[i]);
                        if (dd > 180) dd = 360 - dd;
                        double w = dd <= 30 ? 1.0 : (dd >= 60 ? 0.0 : (60 - dd) / 30.0);
                        sum += w * Weights[i];
                        wsum += w;
                    }
                    double weight = wsum > 1e-9 ? sum / wsum : 40.0;
                    // convert weight percent (default 40..80) into a blend of luminance and channel emphasis
                    double lum = 0.3 * r + 0.59 * g + 0.11 * b;
                    gray = Clamp(lum * (weight / 60.0), 0, 1);
                }
                if (Tint != null)
                {
                    r = Clamp(gray * Tint[0] / 0.85, 0, 1);
                    g = Clamp(gray * Tint[1] / 0.85, 0, 1);
                    b = Clamp(gray * Tint[2] / 0.85, 0, 1);
                }
                else
                {
                    r = g = b = gray;
                }
            }
        }

        // ------------------------------------------------------------------ simple ones

        private sealed class InvertAdjustment : PsdAdjustmentOp
        {
            public override void Transform(ref double r, ref double g, ref double b) { r = 1.0 - r; g = 1.0 - g; b = 1.0 - b; }
        }

        private sealed class ThresholdAdjustment : PsdAdjustmentOp
        {
            public int Level = 128;
            public override void Transform(ref double r, ref double g, ref double b)
            {
                double lum = 0.3 * r + 0.59 * g + 0.11 * b;
                double v = (lum * 255.0 > Level - 0.5) ? 1.0 : 0.0;
                r = g = b = v;
            }
        }

        private sealed class PosterizeAdjustment : PsdAdjustmentOp
        {
            public int Levels = 4;
            public override void Transform(ref double r, ref double g, ref double b)
            {
                r = Posterize(r); g = Posterize(g); b = Posterize(b);
            }
            private double Posterize(double v)
            {
                int n = Levels < 2 ? 2 : (Levels > 255 ? 255 : Levels);
                double vi = Clamp(v, 0, 1);
                double outv = Math.Floor((255.0 / 256.0) * vi * n * 255.0 / 255.0) / (n - 1);
                // Equivalent to psd-tools: floor(correction_factor * img * levels) / (levels - 1)
                return Clamp(outv, 0, 1);
            }
        }
    }

    /// <summary>Natural cubic spline interpolation (used for Curves; same boundary condition as scipy's CubicSpline(bc_type="natural")).</summary>
    internal sealed class NaturalCubicSpline
    {
        private readonly double[] _x;
        private readonly double[] _a;
        private readonly double[] _b;
        private readonly double[] _c;
        private readonly double[] _d;
        private readonly int _n;

        public NaturalCubicSpline(double[] x, double[] y)
        {
            if (x == null || y == null || x.Length != y.Length || x.Length < 2) throw new ArgumentException("Invalid spline data.");
            _n = x.Length;
            _x = x;
            _a = new double[_n];
            _b = new double[_n];
            _c = new double[_n];
            _d = new double[_n];
            for (int i = 0; i < _n; i++) _a[i] = y[i];
            int n = _n - 1;
            var h = new double[n];
            for (int i = 0; i < n; i++) h[i] = x[i + 1] - x[i];
            // Solve tridiagonal for second derivatives (natural: c[0] = c[n] = 0).
            var alpha = new double[_n];
            for (int i = 1; i < n; i++)
            {
                alpha[i] = 3.0 * ((y[i + 1] - y[i]) / h[i] - (y[i] - y[i - 1]) / h[i - 1]);
            }
            var l = new double[_n];
            var mu = new double[_n];
            var z = new double[_n];
            l[0] = 1.0;
            for (int i = 1; i < n; i++)
            {
                l[i] = 2.0 * (x[i + 1] - x[i - 1]) - h[i - 1] * mu[i - 1];
                mu[i] = h[i] / l[i];
                z[i] = (alpha[i] - h[i - 1] * z[i - 1]) / l[i];
            }
            l[n] = 1.0;
            z[n] = 0.0;
            _c[n] = 0.0;
            for (int j = n - 1; j >= 0; j--)
            {
                _c[j] = z[j] - mu[j] * _c[j + 1];
                _b[j] = (y[j + 1] - y[j]) / h[j] - h[j] * (_c[j + 1] + 2.0 * _c[j]) / 3.0;
                _d[j] = (_c[j + 1] - _c[j]) / (3.0 * h[j]);
            }
        }

        public double Evaluate(double t)
        {
            if (_n == 1) return _a[0];
            int lo = 0, hi = _n - 1;
            if (t <= _x[0]) return _a[0];
            if (t >= _x[_n - 1]) return _a[_n - 1];
            // binary search
            while (hi - lo > 1)
            {
                int mid = (lo + hi) >> 1;
                if (_x[mid] <= t) lo = mid; else hi = mid;
            }
            double dx = t - _x[lo];
            return _a[lo] + dx * (_b[lo] + dx * (_c[lo] + dx * _d[lo]));
        }
    }

    /// <summary>Color descriptor helper used by fills/effects/adjustments (RGBC / Rd-Grn-Bl doubles or redFloat..).</summary>
    internal static class PsdColorUtil
    {
        /// <summary>Read a descriptor color as RGB 0..1 (accepts RGBC/Rd-Grn-Bl 0..255 and redFloat/greenFloat/blueFloat 0..1).</summary>
        public static double[] ReadColor(PsdDescriptor desc, double fr = 0, double fg = 0, double fb = 0)
        {
            if (desc == null) return new[] { fr, fg, fb };
            if (desc.Has("redFloat") || desc.Has("greenFloat") || desc.Has("blueFloat"))
            {
                return new[]
                {
                    Clamp01(desc.GetDouble("redFloat", fr)),
                    Clamp01(desc.GetDouble("greenFloat", fg)),
                    Clamp01(desc.GetDouble("blueFloat", fb)),
                };
            }
            double r = desc.GetDouble("Rd  ", double.NaN), g = desc.GetDouble("Grn ", double.NaN), b = desc.GetDouble("Bl  ", double.NaN);
            if (double.IsNaN(r) && double.IsNaN(g) && double.IsNaN(b)) return new[] { fr, fg, fb };
            return new[] { Clamp01(r / 255.0), Clamp01(g / 255.0), Clamp01(b / 255.0) };
        }

        public static double[] ReadColor(PsdValue value, double fr = 0, double fg = 0, double fb = 0)
        {
            if (value != null && value.Kind == PsdValueKind.Object) return ReadColor(value.Desc, fr, fg, fb);
            return new[] { fr, fg, fb };
        }

        private static double Clamp01(double v) { return v < 0 ? 0 : (v > 1 ? 1 : v); }
    }
}
