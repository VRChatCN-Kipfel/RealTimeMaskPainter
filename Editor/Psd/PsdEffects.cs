// Layer effects: parsing of lfx2/lmfx/lfxs object-based effects (and legacy lrFX fallback), plus
// CPU rendering of the common effect types (ColorOverlay, GradientOverlay, Stroke, DropShadow,
// OuterGlow, InnerGlow, InnerShadow). Unsupported enabled effects are reported to the caller.
// Algorithms are original C# implementations following Photoshop's documented effect model and
// the MIT psd-tools reference (see THIRD_PARTY_NOTICES.md).
using System;
using System.Collections.Generic;

namespace Yuwanovo.MaskPainter.Psd
{
    internal sealed class PsdGradientColorStop { public double Pos; public double R, G, B; }
    internal sealed class PsdGradientTransStop { public double Pos; public double Opacity; }

    internal sealed class PsdGradientSpec
    {
        public List<PsdGradientColorStop> Colors = new List<PsdGradientColorStop>();
        public List<PsdGradientTransStop> Trans = new List<PsdGradientTransStop>();
        public string Type = "Lnr "; // Lnr , Rdl , Angl, Rflc, Dmnd
        public double Angle;
        public bool Reverse;
        public bool Aligned = true;
        public double Scale = 100.0;
        public double OffsetX, OffsetY;
        public double Smoothness = 4096;

        public bool HasColors { get { return Colors != null && Colors.Count > 0; } }

        public void Sample(double t, out double r, out double g, out double b, out double a)
        {
            if (Colors == null || Colors.Count == 0) { r = g = b = 1; a = 1; return; }
            if (t < 0) t = 0; else if (t > 1) t = 1;
            r = Colors[0].R; g = Colors[0].G; b = Colors[0].B;
            if (Colors.Count > 1 && t > Colors[0].Pos)
            {
                r = Colors[Colors.Count - 1].R; g = Colors[Colors.Count - 1].G; b = Colors[Colors.Count - 1].B;
                for (int i = 0; i < Colors.Count - 1; i++)
                {
                    var s0 = Colors[i];
                    var s1 = Colors[i + 1];
                    if (t >= s0.Pos && t <= s1.Pos)
                    {
                        double span = s1.Pos - s0.Pos;
                        double u = span > 1e-9 ? (t - s0.Pos) / span : 0;
                        r = s0.R + (s1.R - s0.R) * u;
                        g = s0.G + (s1.G - s0.G) * u;
                        b = s0.B + (s1.B - s0.B) * u;
                        break;
                    }
                }
            }
            a = 1.0;
            if (Trans != null && Trans.Count > 0)
            {
                if (t <= Trans[0].Pos) a = Trans[0].Opacity;
                else if (t >= Trans[Trans.Count - 1].Pos) a = Trans[Trans.Count - 1].Opacity;
                else
                {
                    a = Trans[Trans.Count - 1].Opacity;
                    for (int i = 0; i < Trans.Count - 1; i++)
                    {
                        var t0 = Trans[i];
                        var t1 = Trans[i + 1];
                        if (t >= t0.Pos && t <= t1.Pos)
                        {
                            double span = t1.Pos - t0.Pos;
                            double u = span > 1e-9 ? (t - t0.Pos) / span : 0;
                            a = t0.Opacity + (t1.Opacity - t0.Opacity) * u;
                            break;
                        }
                    }
                }
            }
        }
    }

    internal sealed class PsdEffectSpec
    {
        public string Kind;      // ColorOverlay, GradientOverlay, Stroke, DropShadow, OuterGlow, InnerGlow, InnerShadow
        public string RawClass;
        public double Opacity = 1.0; // 0..1
        public string BlendKey = "norm";
        public double[] Color = { 0, 0, 0 }; // 0..1
        // Stroke
        public string StrokeStyle = "OutF"; // OutF / InsF / CtrF
        public string PaintType = "SClr";   // SClr / GrFl
        public double Size;
        // Gradient overlay / gradient stroke
        public PsdGradientSpec Gradient;
        // Shadows / glows
        public double Distance;
        public double Choke;       // percent 0..100 (spread / choke)
        public double Angle;
        public double Range = 50;  // outer glow quality range (percent)
        public string GlowType = "SfBL";
        public string GlowSource = "SrcE";
        public bool LayerConceals = true;
    }

    internal sealed class PsdEffectsSet
    {
        public bool MasterOn = true;
        public double Scale = 100;
        public List<PsdEffectSpec> Effects = new List<PsdEffectSpec>();
        public List<string> UnsupportedEnabled = new List<string>();
        public bool HasAnyEnabled { get { return Effects.Count > 0 || UnsupportedEnabled.Count > 0; } }
    }

    internal static class PsdEffectsParser
    {
        private static readonly Dictionary<string, string> BlendEnum = new Dictionary<string, string>
        {
            { "Nrml", "norm" }, { "Dslv", "diss" }, { "Drkn", "dark" }, { "Mltp", "mul " }, { "CBrn", "idiv" },
            { "LBrn", "lbrn" }, { "DKCl", "dkCl" }, { "Lghn", "lite" }, { "Scrn", "scrn" }, { "CDdg", "div " },
            { "LDdg", "lddg" }, { "LCCl", "lgCl" }, { "Ovrl", "over" }, { "SftL", "sLit" }, { "HrdL", "hLit" },
            { "VvLt", "vLit" }, { "LnLt", "lLit" }, { "PnLt", "pLit" }, { "HMx", "hMix" }, { "Dfrn", "diff" },
            { "Excl", "smud" }, { "Sbtr", "fsub" }, { "Dvdd", "fdiv" }, { "Hue", "hue " }, { "Strt", "sat " },
            { "Clr", "colr" }, { "Lmns", "lum " },
        };

        public static PsdEffectsSet Parse(RawLayer layer, double? globalAngle, Action<string> warn)
        {
            byte[] lfx = layer.Block("lfx2") ?? layer.Block("lmfx") ?? layer.Block("lfxs");
            if (lfx != null)
            {
                try
                {
                    var desc = PsdDescriptorParser.ParseBlock(lfx);
                    return ParseObjectEffects(desc, globalAngle, warn);
                }
                catch (Exception e)
                {
                    warn("解析图层效果块 lfx2 失败: " + e.Message);
                    // Fall through to legacy lrFX if present.
                }
            }
            byte[] lr = layer.Block("lrFX");
            if (lr != null)
            {
                try { return ParseLegacy(lr, globalAngle, warn); }
                catch (Exception e) { warn("解析旧版效果块 lrFX 失败: " + e.Message); }
            }
            return null;
        }

        private static string MapBlend(string enumVal, string fallback = "norm")
        {
            if (string.IsNullOrEmpty(enumVal)) return fallback;
            string k;
            return BlendEnum.TryGetValue(enumVal, out k) ? k : fallback;
        }

        private static PsdEffectsSet ParseObjectEffects(PsdDescriptor desc, double? globalAngle, Action<string> warn)
        {
            var set = new PsdEffectsSet();
            set.MasterOn = desc.GetBool("masterFXSwitch", true);
            set.Scale = desc.GetDouble("Scl ", 100.0);
            if (set.Scale <= 0 || double.IsNaN(set.Scale)) set.Scale = 100;
            if (!set.MasterOn) return set;
            double scaleF = set.Scale / 100.0;

            // Color overlay
            foreach (var d in Items(desc, "solidFillMulti", "SoFi"))
            {
                if (!IsEnabled(d)) continue;
                var fx = new PsdEffectSpec { Kind = "ColorOverlay", RawClass = "SoFi" };
                fx.Opacity = Clamp01(d.GetDouble("Opct", 100) / 100.0);
                fx.BlendKey = MapBlend(d.GetEnum("Md  ", "Nrml"));
                fx.Color = PsdColorUtil.ReadColor(d.GetDesc("Clr "));
                set.Effects.Add(fx);
            }
            // Gradient overlay
            foreach (var d in Items(desc, "gradientFillMulti", "GrFl"))
            {
                if (!IsEnabled(d)) continue;
                var fx = ParseGradientOverlay(d);
                if (fx != null) set.Effects.Add(fx);
            }
            // Pattern overlay (unsupported)
            foreach (var d in Items(desc, null, "patternFill"))
            {
                if (IsEnabled(d)) set.UnsupportedEnabled.Add("PatternOverlay");
            }
            // Drop shadow
            foreach (var d in Items(desc, "dropShadowMulti", "DrSh"))
            {
                if (!IsEnabled(d)) continue;
                var fx = ParseShadow(d, "DropShadow", globalAngle, scaleF);
                set.Effects.Add(fx);
            }
            // Inner shadow
            foreach (var d in Items(desc, "innerShadowMulti", "IrSh"))
            {
                if (!IsEnabled(d)) continue;
                var fx = ParseShadow(d, "InnerShadow", globalAngle, scaleF);
                set.Effects.Add(fx);
            }
            // Outer glow
            foreach (var d in Items(desc, null, "OrGl"))
            {
                if (!IsEnabled(d)) continue;
                set.Effects.Add(ParseGlow(d, "OuterGlow", scaleF));
            }
            // Inner glow
            foreach (var d in Items(desc, null, "IrGl"))
            {
                if (!IsEnabled(d)) continue;
                set.Effects.Add(ParseGlow(d, "InnerGlow", scaleF));
            }
            // Stroke
            foreach (var d in Items(desc, "frameFXMulti", "FrFX"))
            {
                if (!IsEnabled(d)) continue;
                var fx = ParseStroke(d, scaleF, warn);
                if (fx != null) set.Effects.Add(fx);
            }
            // Bevel / Satin (unsupported)
            foreach (var d in Items(desc, null, "ebbl"))
            {
                if (IsEnabled(d)) set.UnsupportedEnabled.Add("BevelEmboss");
            }
            foreach (var d in Items(desc, null, "ChFX"))
            {
                if (IsEnabled(d)) set.UnsupportedEnabled.Add("Satin");
            }
            return set;
        }

        private static bool IsEnabled(PsdDescriptor d)
        {
            if (d == null) return false;
            return d.GetBool("enab", false);
        }

        private static IEnumerable<PsdDescriptor> Items(PsdDescriptor desc, string multiKey, string singleKey)
        {
            if (multiKey != null)
            {
                var multi = desc.Get(multiKey);
                if (multi != null && multi.Kind == PsdValueKind.List)
                {
                    foreach (var v in multi.List) if (v != null && v.Kind == PsdValueKind.Object && v.Desc != null) yield return v.Desc;
                    yield break;
                }
            }
            if (singleKey != null)
            {
                var single = desc.Get(singleKey);
                if (single == null) yield break;
                if (single.Kind == PsdValueKind.List)
                {
                    foreach (var v in single.List) if (v != null && v.Kind == PsdValueKind.Object && v.Desc != null) yield return v.Desc;
                }
                else if (single.Kind == PsdValueKind.Object && single.Desc != null)
                {
                    yield return single.Desc;
                }
            }
        }

        private static double ResolveAngle(PsdDescriptor d, double? globalAngle)
        {
            bool useGlobal = d.GetBool("uglg", false);
            if (useGlobal)
            {
                return globalAngle ?? 30.0;
            }
            return d.GetDouble("lagl", 0.0);
        }

        private static PsdEffectSpec ParseShadow(PsdDescriptor d, string kind, double? globalAngle, double scaleF)
        {
            var fx = new PsdEffectSpec { Kind = kind, RawClass = kind == "DropShadow" ? "DrSh" : "IrSh" };
            fx.Opacity = Clamp01(d.GetDouble("Opct", 100) / 100.0);
            fx.BlendKey = MapBlend(d.GetEnum("Md  ", "Mltp"), "mul ");
            fx.Color = PsdColorUtil.ReadColor(d.GetDesc("Clr "));
            fx.Distance = Math.Max(0, d.GetDouble("Dstn", 0) * scaleF);
            fx.Choke = Clamp(d.GetDouble("Ckmt", 0), 0, 100);
            fx.Size = Math.Max(0, d.GetDouble("blur", 0) * scaleF);
            fx.Angle = ResolveAngle(d, globalAngle);
            fx.LayerConceals = d.GetBool("layerConceals", true);
            return fx;
        }

        private static PsdEffectSpec ParseGlow(PsdDescriptor d, string kind, double scaleF)
        {
            var fx = new PsdEffectSpec { Kind = kind, RawClass = kind == "OuterGlow" ? "OrGl" : "IrGl" };
            fx.Opacity = Clamp01(d.GetDouble("Opct", 100) / 100.0);
            fx.BlendKey = MapBlend(d.GetEnum("Md  ", "Nrml"));
            fx.Color = PsdColorUtil.ReadColor(d.GetDesc("Clr "));
            fx.Size = Math.Max(0, d.GetDouble("blur", 0) * scaleF);
            fx.Choke = Clamp(d.GetDouble("Ckmt", 0), 0, 100);
            fx.Range = d.GetDouble("Inpr", 50);
            fx.GlowType = d.GetEnum("GlwT", "SfBL") ?? "SfBL";
            fx.GlowSource = d.GetEnum("glwS", "SrcE") ?? "SrcE";
            return fx;
        }

        private static PsdEffectSpec ParseStroke(PsdDescriptor d, double scaleF, Action<string> warn)
        {
            string paint = d.GetEnum("PntT", "SClr") ?? "SClr";
            if (paint == "Ptrn")
            {
                warn("描边效果使用图案填充，暂不支持，已跳过该效果。");
                return null;
            }
            var fx = new PsdEffectSpec { Kind = "Stroke", RawClass = "FrFX" };
            fx.StrokeStyle = d.GetEnum("Styl", "OutF") ?? "OutF";
            fx.PaintType = paint;
            fx.Opacity = Clamp01(d.GetDouble("Opct", 100) / 100.0);
            fx.BlendKey = MapBlend(d.GetEnum("Md  ", "Nrml"));
            fx.Size = Math.Max(0, d.GetDouble("Sz  ", 0) * scaleF);
            fx.Color = PsdColorUtil.ReadColor(d.GetDesc("Clr "));
            if (paint == "GrFl")
            {
                fx.Gradient = ParseGradient(d.GetDesc("Grad"));
                if (fx.Gradient == null)
                {
                    warn("渐变描边缺少渐变数据，已跳过该效果。");
                    return null;
                }
                fx.Gradient.Angle = d.GetDouble("Angl", 0);
                fx.Gradient.Reverse = d.GetBool("Rvrs", false);
            }
            return fx;
        }

        private static PsdEffectSpec ParseGradientOverlay(PsdDescriptor d)
        {
            var fx = new PsdEffectSpec { Kind = "GradientOverlay", RawClass = "GrFl" };
            fx.Opacity = Clamp01(d.GetDouble("Opct", 100) / 100.0);
            fx.BlendKey = MapBlend(d.GetEnum("Md  ", "Nrml"));
            fx.Gradient = ParseGradient(d.GetDesc("Grad"));
            if (fx.Gradient == null) return null;
            fx.Gradient.Angle = d.GetDouble("Angl", 0);
            fx.Gradient.Reverse = d.GetBool("Rvrs", false);
            fx.Gradient.Type = d.GetEnum("Type", "Lnr ") ?? "Lnr ";
            fx.Gradient.Aligned = d.GetBool("Algn", true);
            fx.Gradient.Scale = d.GetDouble("Scl ", 100);
            var ofst = d.GetDesc("Ofst");
            if (ofst != null)
            {
                fx.Gradient.OffsetX = ofst.GetDouble("Hrzn", 0);
                fx.Gradient.OffsetY = ofst.GetDouble("Vrtc", 0);
            }
            return fx;
        }

        internal static PsdGradientSpec ParseGradient(PsdDescriptor g)
        {
            if (g == null) return null;
            var spec = new PsdGradientSpec();
            spec.Smoothness = g.GetDouble("Intr", 4096);
            var clrs = g.GetList("Clrs");
            if (clrs != null)
            {
                foreach (var v in clrs)
                {
                    if (v == null || v.Kind != PsdValueKind.Object || v.Desc == null) continue;
                    var sd = v.Desc;
                    var c = PsdColorUtil.ReadColor(sd.GetDesc("Clr "));
                    double loc = sd.GetDouble("Lctn", 0) / 4096.0;
                    spec.Colors.Add(new PsdGradientColorStop { Pos = Clamp01(loc), R = c[0], G = c[1], B = c[2] });
                }
                spec.Colors.Sort((a, b) => a.Pos.CompareTo(b.Pos));
            }
            var trns = g.GetList("Trns");
            if (trns != null)
            {
                foreach (var v in trns)
                {
                    if (v == null || v.Kind != PsdValueKind.Object || v.Desc == null) continue;
                    var sd = v.Desc;
                    double op = clamp01(sd.GetDouble("Opct", 100) / 100.0);
                    double loc = sd.GetDouble("Lctn", 0) / 4096.0;
                    spec.Trans.Add(new PsdGradientTransStop { Pos = Clamp01(loc), Opacity = op });
                }
                spec.Trans.Sort((a, b) => a.Pos.CompareTo(b.Pos));
            }
            if (spec.Colors.Count == 0) return null;
            return spec;
        }

        private static double clamp01(double v) { return v < 0 ? 0 : (v > 1 ? 1 : v); }
        private static double Clamp01(double v) { return v < 0 ? 0 : (v > 1 ? 1 : v); }
        private static double Clamp(double v, double lo, double hi) { return v < lo ? lo : (v > hi ? hi : v); }

        // ---------------------------------------------------------------- legacy lrFX

        private static PsdEffectsSet ParseLegacy(byte[] data, double? globalAngle, Action<string> warn)
        {
            var r = new ByteReader(data);
            int version = r.ReadU16();
            int count = r.ReadU16();
            var set = new PsdEffectsSet();
            bool commonVisible = true;
            for (int i = 0; i < count; i++)
            {
                if (r.Remaining < 12) break;
                string sig = r.ReadAscii(4);
                string type = r.ReadAscii(4);
                uint len = r.ReadU32();
                if (len > r.Remaining) len = (uint)r.Remaining;
                var sub = r.Slice((int)len);
                switch (type)
                {
                    case "cmnS":
                        {
                            sub.Skip(4);
                            int vis = sub.ReadU8();
                            commonVisible = vis != 0;
                            break;
                        }
                    case "sofi":
                        {
                            sub.Skip(4);
                            string bsig = sub.ReadAscii(4);
                            string blend = sub.ReadAscii(4);
                            double[] color = ReadLegacyColor(sub);
                            int op = sub.ReadU8();
                            int en = sub.ReadU8();
                            if (en != 0)
                            {
                                set.Effects.Add(new PsdEffectSpec
                                {
                                    Kind = "ColorOverlay", RawClass = "SoFi", Opacity = op / 255.0,
                                    BlendKey = MapBlend(blend, "norm"), Color = color,
                                });
                            }
                            break;
                        }
                    case "dsdw":
                    case "isdw":
                        {
                            sub.Skip(4);
                            int blur = (int)sub.ReadU32();
                            int intensity = (int)sub.ReadU32();
                            int angle = sub.ReadS32();
                            int distance = (int)sub.ReadU32();
                            double[] color = ReadLegacyColor(sub);
                            string bsig = sub.ReadAscii(4);
                            string blend = sub.ReadAscii(4);
                            int en = sub.ReadU8();
                            int useGlobal = sub.ReadU8();
                            int op = sub.ReadU8();
                            if (en != 0)
                            {
                                set.Effects.Add(new PsdEffectSpec
                                {
                                    Kind = type == "dsdw" ? "DropShadow" : "InnerShadow", RawClass = type,
                                    Opacity = op / 255.0, BlendKey = MapBlend(blend, "mul "), Color = color,
                                    Size = blur, Choke = 0, Distance = distance,
                                    Angle = useGlobal != 0 ? (globalAngle ?? 30.0) : angle,
                                    LayerConceals = true,
                                });
                            }
                            break;
                        }
                    case "oglw":
                    case "iglw":
                        {
                            sub.Skip(4);
                            int blur = (int)sub.ReadU32();
                            int intensity = (int)sub.ReadU32();
                            double[] color = ReadLegacyColor(sub);
                            string bsig = sub.ReadAscii(4);
                            string blend = sub.ReadAscii(4);
                            int en = sub.ReadU8();
                            int op = sub.ReadU8();
                            if (en != 0)
                            {
                                set.Effects.Add(new PsdEffectSpec
                                {
                                    Kind = type == "oglw" ? "OuterGlow" : "InnerGlow", RawClass = type,
                                    Opacity = op / 255.0, BlendKey = MapBlend(blend, "norm"), Color = color,
                                    Size = blur, Choke = 0, Range = 50,
                                });
                            }
                            break;
                        }
                    default:
                        if (type == "bevl") set.UnsupportedEnabled.Add("BevelEmboss");
                        break;
                }
            }
            if (!commonVisible) { set.Effects.Clear(); set.UnsupportedEnabled.Clear(); }
            return set;
        }

        private static double[] ReadLegacyColor(ByteReader r)
        {
            int space = r.ReadU16();
            int c0 = r.ReadU16(), c1 = r.ReadU16(), c2 = r.ReadU16();
            r.ReadU16(); // 4th component
            double scale = (c0 > 255 || c1 > 255 || c2 > 255) ? 65535.0 : 255.0;
            return new[] { c0 / scale, c1 / scale, c2 / scale };
        }
    }

    /// <summary>CPU renderer for the supported layer effects. Effects are baked into the layer RGBA and may expand its bounds.</summary>
    internal static class PsdEffectsRenderer
    {
        public static void Apply(PsdEffectsSet set, ref byte[] rgba, ref int L, ref int T, ref int R, ref int B, Action<string> warn)
        {
            if (set == null || set.Effects == null || set.Effects.Count == 0) return;
            int origW = R - L, origH = B - T;
            if (origW <= 0 || origH <= 0 || rgba == null || rgba.Length != origW * origH * 4) return;

            // Compute expansion margins.
            int mL = 0, mT = 0, mR = 0, mB = 0;
            foreach (var fx in set.Effects)
            {
                if (fx.Kind == "DropShadow")
                {
                    double rad = Math.Ceiling(fx.Size) + 2;
                    double dx = -fx.Distance * Math.Cos(fx.Angle * Math.PI / 180.0);
                    double dy = fx.Distance * Math.Sin(fx.Angle * Math.PI / 180.0);
                    mL = Math.Max(mL, (int)Math.Ceiling(rad + Math.Max(0, -dx)));
                    mR = Math.Max(mR, (int)Math.Ceiling(rad + Math.Max(0, dx)));
                    mT = Math.Max(mT, (int)Math.Ceiling(rad + Math.Max(0, -dy)));
                    mB = Math.Max(mB, (int)Math.Ceiling(rad + Math.Max(0, dy)));
                }
                else if (fx.Kind == "OuterGlow")
                {
                    int m = (int)Math.Ceiling(fx.Size) + 2;
                    mL = Math.Max(mL, m); mR = Math.Max(mR, m); mT = Math.Max(mT, m); mB = Math.Max(mB, m);
                }
                else if (fx.Kind == "Stroke" && fx.StrokeStyle != "InsF")
                {
                    int m = (int)Math.Ceiling(fx.Size) + 2;
                    if (fx.StrokeStyle == "CtrF") m = (int)Math.Ceiling(fx.Size * 0.5) + 2;
                    mL = Math.Max(mL, m); mR = Math.Max(mR, m); mT = Math.Max(mT, m); mB = Math.Max(mB, m);
                }
            }
            mL = Math.Min(mL, 600); mR = Math.Min(mR, 600); mT = Math.Min(mT, 600); mB = Math.Min(mB, 600);
            int newL = L - mL, newT = T - mT, newW = origW + mL + mR, newH = origH + mT + mB;
            if ((long)newW * newH > 80_000_000L)
            {
                warn("图层效果扩展后的尺寸过大 (" + newW + "x" + newH + ")，已跳过效果烘焙。");
                return;
            }
            byte[] px;
            if (mL != 0 || mT != 0 || mR != 0 || mB != 0)
            {
                px = new byte[newW * newH * 4];
                for (int y = 0; y < origH; y++)
                {
                    Buffer.BlockCopy(rgba, y * origW * 4, px, ((y + mT) * newW + mL) * 4, origW * 4);
                }
            }
            else
            {
                px = (byte[])rgba.Clone();
            }
            int oL = L, oT = T, oR = R, oB = B; // original layer bounds in canvas coords
            L = newL; T = newT; R = newL + newW; B = newT + newH;

            int w = newW, h = newH;
            // Silhouette alpha (post-mask layer alpha) over the expanded canvas.
            float[] sil = new float[w * h];
            for (int i = 0, n = w * h; i < n; i++) sil[i] = px[i * 4 + 3] / 255f;

            // Under-layer accumulation (drop shadow / outer glow): premultiplied color + alpha.
            float[] uR = null, uG = null, uB = null, uA = null;
            bool hasUnder = false;

            // 1) inner effects on the layer paint: inner shadow / inner glow, then overlays.
            foreach (var fx in set.Effects)
            {
                switch (fx.Kind)
                {
                    case "InnerShadow": ApplyInnerShadow(px, sil, w, h, fx); break;
                    case "InnerGlow": ApplyInnerGlow(px, sil, w, h, fx); break;
                    case "ColorOverlay": ApplyColorOverlay(px, w, h, fx); break;
                    case "GradientOverlay": ApplyGradientOverlay(px, w, h, fx, oL, oT, oR, oB); break;
                }
            }

            // 2) strokes: bands from the layer silhouette; the inside part paints over the layer,
            //    the outside part is applied over the under-effects (before the layer goes on),
            //    and cuts the shadow/glow coverage underneath it (PS knockout).
            var outerStrokes = new List<StrokeBands>();
            float[] cut = null;
            foreach (var fx in set.Effects)
            {
                if (fx.Kind != "Stroke") continue;
                float[] insideCov, outsideCov, strokeR, strokeG, strokeB;
                BuildStroke(fx, sil, w, h, oL, oT, oR, oB, out insideCov, out outsideCov, out strokeR, out strokeG, out strokeB);
                ApplyInnerStroke(px, w, h, fx, insideCov, strokeR, strokeG, strokeB);
                if (outsideCov != null)
                {
                    outerStrokes.Add(new StrokeBands { Cov = outsideCov, R = strokeR, G = strokeG, B = strokeB, Opacity = fx.Opacity });
                    if (cut == null) cut = new float[w * h];
                    for (int i = 0, n = w * h; i < n; i++)
                    {
                        float band = outsideCov[i];
                        if (band <= 0f) continue;
                        float beside = band - Math.Min(insideCov[i], sil[i]);
                        if (beside < 0f) beside = 0f;
                        float room = 1f - sil[i];
                        if (beside > room) beside = room;
                        float v = cut[i] + beside;
                        cut[i] = v > 1f ? 1f : v;
                    }
                }
            }

            // 3) under effects: drop shadow / outer glow, coverage knocked out beneath the layer
            //    and beneath the outside part of strokes (PS "Layer Knocks Out Drop Shadow").
            foreach (var fx in set.Effects)
            {
                float[] cov;
                if (fx.Kind == "DropShadow") cov = BuildShadowCoverage(sil, w, h, fx.Size, fx.Choke, fx.Distance, fx.Angle, false);
                else if (fx.Kind == "OuterGlow") cov = BuildGlowCoverage(sil, w, h, fx);
                else continue;
                ApplyKnockout(cov, sil, cut, w * h);
                EnsureUnder(ref uR, ref uG, ref uB, ref uA, w * h);
                AccumulateUnder(uR, uG, uB, uA, w * h, cov, fx.Opacity, fx.Color[0], fx.Color[1], fx.Color[2]);
                hasUnder = true;
            }

            // 4) composite: under (shadow / glow) -> outer strokes -> layer on top.
            bool hasOuter = outerStrokes.Count > 0;
            if (hasUnder || hasOuter)
            {
                for (int i = 0, n = w * h; i < n; i++)
                {
                    float la = px[i * 4 + 3] / 255f;
                    float ua = uA != null ? uA[i] : 0f;
                    float pr = uR != null ? uR[i] : 0f, pg = uG != null ? uG[i] : 0f, pb = uB != null ? uB[i] : 0f;
                    if (hasOuter)
                    {
                        float room = 1f - la;
                        for (int s = 0; s < outerStrokes.Count; s++)
                        {
                            var st = outerStrokes[s];
                            float band = st.Cov[i];
                            if (band <= 0f) continue;
                            float e = room > 1e-6f ? (float)(band * st.Opacity / room) : 0f;
                            if (e > 1f) e = 1f;
                            if (e <= 0f) continue;
                            float k = 1f - e;
                            pr = pr * k + st.R[i] * e;
                            pg = pg * k + st.G[i] * e;
                            pb = pb * k + st.B[i] * e;
                            ua = ua * k + e;
                        }
                    }
                    if (la >= 0.9999f && ua <= 0f) continue;
                    float outA = la + ua * (1f - la);
                    if (outA <= 1e-6f) { px[i * 4] = 0; px[i * 4 + 1] = 0; px[i * 4 + 2] = 0; px[i * 4 + 3] = 0; continue; }
                    float lr = px[i * 4] / 255f, lg = px[i * 4 + 1] / 255f, lb = px[i * 4 + 2] / 255f;
                    float rr = (lr * la + pr * (1f - la)) / outA;
                    float rg = (lg * la + pg * (1f - la)) / outA;
                    float rb = (lb * la + pb * (1f - la)) / outA;
                    px[i * 4] = PsdCheck.ToByte(rr);
                    px[i * 4 + 1] = PsdCheck.ToByte(rg);
                    px[i * 4 + 2] = PsdCheck.ToByte(rb);
                    px[i * 4 + 3] = PsdCheck.ToByte(outA);
                }
            }
            rgba = px;
        }

        private sealed class StrokeBands
        {
            public float[] Cov, R, G, B;
            public double Opacity;
        }

        // ------------------------------------------------------------------ helpers

        /// <summary>Multiply shadow/glow coverage by the knockout survival factor: cut under the
        /// layer silhouette and under the outside part of stroke bands.</summary>
        private static void ApplyKnockout(float[] cov, float[] sil, float[] cut, int n)
        {
            for (int i = 0; i < n; i++)
            {
                if (cov[i] <= 0f) continue;
                float s = sil[i];
                float remaining = 1f - s;
                if (remaining <= 1e-6f) { cov[i] = 0f; continue; }
                float s2 = s + (cut != null ? cut[i] : 0f);
                if (s2 > 1f) s2 = 1f;
                float survival = (1f - s2) / remaining;
                if (survival < 0f) survival = 0f;
                if (survival > 1f) survival = 1f;
                cov[i] *= survival;
            }
        }

        private static void EnsureUnder(ref float[] uR, ref float[] uG, ref float[] uB, ref float[] uA, int n)
        {
            if (uR == null) { uR = new float[n]; uG = new float[n]; uB = new float[n]; uA = new float[n]; }
        }

        private static void AccumulateUnder(float[] uR, float[] uG, float[] uB, float[] uA, int n, float[] cov, double opacity, float[] cr, float[] cg, float[] cb)
        {
            float op = (float)opacity;
            for (int i = 0; i < n; i++)
            {
                float c = cov[i];
                if (c <= 0f) continue;
                float e = c * op;
                if (e > 1f) e = 1f;
                float k = 1f - e;
                uR[i] = uR[i] * k + cr[i] * e;
                uG[i] = uG[i] * k + cg[i] * e;
                uB[i] = uB[i] * k + cb[i] * e;
                uA[i] = uA[i] * k + e;
            }
        }

        private static void AccumulateUnder(float[] uR, float[] uG, float[] uB, float[] uA, int n, float[] cov, double opacity, double cr, double cg, double cb)
        {
            float op = (float)opacity;
            float fr = (float)cr, fg = (float)cg, fb = (float)cb;
            for (int i = 0; i < n; i++)
            {
                float c = cov[i];
                if (c <= 0f) continue;
                float e = c * op;
                if (e > 1f) e = 1f;
                float k = 1f - e;
                uR[i] = uR[i] * k + fr * e;
                uG[i] = uG[i] * k + fg * e;
                uB[i] = uB[i] * k + fb * e;
                uA[i] = uA[i] * k + e;
            }
        }

        private static void ApplyColorOverlay(byte[] px, int w, int h, PsdEffectSpec fx)
        {
            double op = fx.Opacity;
            if (op <= 0) return;
            for (int i = 0, n = w * h; i < n; i++)
            {
                if (px[i * 4 + 3] == 0) continue;
                double r = px[i * 4] / 255.0, g = px[i * 4 + 1] / 255.0, b = px[i * 4 + 2] / 255.0;
                double br, bg, bb;
                PsdBlend.BlendRgb(r, g, b, fx.Color[0], fx.Color[1], fx.Color[2], fx.BlendKey, out br, out bg, out bb);
                r = r + op * (br - r); g = g + op * (bg - g); b = b + op * (bb - b);
                px[i * 4] = PsdCheck.ToByte(r); px[i * 4 + 1] = PsdCheck.ToByte(g); px[i * 4 + 2] = PsdCheck.ToByte(b);
            }
        }

        private static void ApplyGradientOverlay(byte[] px, int w, int h, PsdEffectSpec fx, int oL, int oT, int oR, int oB)
        {
            if (fx.Gradient == null || fx.Opacity <= 0) return;
            double op = fx.Opacity;
            for (int y = 0; y < h; y++)
            {
                int cy = oT + y;
                for (int x = 0; x < w; x++)
                {
                    int i = y * w + x;
                    if (px[i * 4 + 3] == 0) continue;
                    int cx = oL + x;
                    double r, g, b, ga;
                    EvaluateGradient(fx.Gradient, cx, cy, oL, oT, oR, oB, out r, out g, out b, out ga);
                    double wt = op * ga;
                    if (wt <= 0) continue;
                    double lr = px[i * 4] / 255.0, lg = px[i * 4 + 1] / 255.0, lb = px[i * 4 + 2] / 255.0;
                    double br, bg, bb;
                    PsdBlend.BlendRgb(lr, lg, lb, r, g, b, fx.BlendKey, out br, out bg, out bb);
                    lr += wt * (br - lr); lg += wt * (bg - lg); lb += wt * (bb - lb);
                    px[i * 4] = PsdCheck.ToByte(lr); px[i * 4 + 1] = PsdCheck.ToByte(lg); px[i * 4 + 2] = PsdCheck.ToByte(lb);
                }
            }
        }

        internal static void EvaluateGradient(PsdGradientSpec g, int cx, int cy, int bL, int bT, int bR, int bB, out double r, out double gg, out double b, out double a)
        {
            double W = Math.Max(1, bR - bL), H = Math.Max(1, bB - bT);
            double scale = g.Scale > 0 ? g.Scale / 100.0 : 1.0;
            double angle = g.Angle % 360.0;
            if (angle < 0) angle += 360.0;
            double theta = angle * Math.PI / 180.0;
            double cos = Math.Cos(theta), sin = Math.Sin(theta);
            // Pixel centre relative to the layer box centre; y axis runs down.
            double dxp = (cx + 0.5) - (bL + bR) * 0.5;
            double dyp = (cy + 0.5) - (bT + bB) * 0.5;
            // Gradient "Offset" moves the gradient centre by a percentage of the box.
            double offX = g.OffsetX / 100.0 * W;
            double offY = g.OffsetY / 100.0 * H;
            double z;
            if (g.Type == "Lnr " || string.IsNullOrEmpty(g.Type))
            {
                // PS linear gradient: angle 0 = left->right; angle 90 = bottom->top; the gradient
                // spans the box projected onto the gradient direction (scale 100% = full box).
                double ux = cos, uy = -sin; // direction in image coordinates (y down)
                double halfExtent = (Math.Abs(ux) * W + Math.Abs(uy) * H) * 0.5;
                double q = (dxp - offX) * ux + (dyp - offY) * uy;
                z = 0.5 + q / (2.0 * Math.Max(1e-6, halfExtent * scale));
            }
            else
            {
                // Radial / angle / reflected / diamond: normalized to the box (PS-style: radius
                // reference is the box width for radial).
                double X = dxp / (W * 0.5) / scale;
                double Y = dyp / (W * 0.5) / scale;
                if (g.Type == "Rdl ")
                {
                    z = Math.Sqrt(X * X + Y * Y);
                }
                else if (g.Type == "Angl")
                {
                    z = (((180.0 * Math.Atan2(dyp / (H * 0.5), dxp / (W * 0.5)) / Math.PI) + angle) % 360.0) / 360.0;
                }
                else if (g.Type == "Rflc")
                {
                    double Xl = dxp / (W * 0.5) / scale, Yl = dyp / (H * 0.5) / scale;
                    z = Math.Abs(cos * Xl - sin * Yl);
                }
                else // Dmnd
                {
                    double Xl = dxp / (W * 0.5) / scale, Yl = dyp / (H * 0.5) / scale;
                    z = Math.Abs(cos * Xl - sin * Yl) + Math.Abs(sin * Xl + cos * Yl);
                }
            }
            z = z < 0 ? 0 : (z > 1 ? 1 : z);
            if (g.Reverse) z = 1.0 - z;
            g.Sample(z, out r, out gg, out b, out a);
        }

        private static void ApplyInnerShadow(byte[] px, float[] sil, int w, int h, PsdEffectSpec fx)
        {
            if (fx.Opacity <= 0) return;
            int n = w * h;
            float[] inv = new float[n];
            for (int i = 0; i < n; i++) inv[i] = 1f - sil[i];
            float[] cov = BlurAndShift(inv, w, h, fx.Size, fx.Choke, fx.Distance, fx.Angle);
            ApplyInnerCoverage(px, sil, cov, w, h, fx);
        }

        private static void ApplyInnerGlow(byte[] px, float[] sil, int w, int h, PsdEffectSpec fx)
        {
            if (fx.Opacity <= 0) return;
            int n = w * h;
            float[] src = new float[n];
            bool fromCenter = fx.GlowSource == "SrcC";
            for (int i = 0; i < n; i++) src[i] = fromCenter ? sil[i] : 1f - sil[i];
            float[] cov = BlurOnly(src, w, h, fx.Size, fx.Choke);
            if (fromCenter)
            {
                // From center: glow is the complement of the edge glow, confined to the layer.
                for (int i = 0; i < n; i++)
                {
                    float edge = cov[i] * sil[i];
                    cov[i] = Math.Max(0f, sil[i] - edge);
                }
            }
            else
            {
                for (int i = 0; i < n; i++) cov[i] *= sil[i];
            }
            ApplyInnerCoverage(px, sil, cov, w, h, fx);
        }

        private static void ApplyInnerCoverage(byte[] px, float[] sil, float[] cov, int w, int h, PsdEffectSpec fx)
        {
            float op = (float)fx.Opacity;
            for (int i = 0, n = w * h; i < n; i++)
            {
                float c = cov[i] * op;
                if (c <= 0f) continue;
                if (c > 1f) c = 1f;
                double r = px[i * 4] / 255.0, g = px[i * 4 + 1] / 255.0, b = px[i * 4 + 2] / 255.0;
                double br, bg, bb;
                PsdBlend.BlendRgb(r, g, b, fx.Color[0], fx.Color[1], fx.Color[2], fx.BlendKey, out br, out bg, out bb);
                r += c * (br - r); g += c * (bg - g); b += c * (bb - b);
                px[i * 4] = PsdCheck.ToByte(r); px[i * 4 + 1] = PsdCheck.ToByte(g); px[i * 4 + 2] = PsdCheck.ToByte(b);
            }
        }

        private static void BuildStroke(PsdEffectSpec fx, float[] sil, int w, int h, int oL, int oT, int oR, int oB,
            out float[] insideCov, out float[] outsideCov, out float[] cr, out float[] cg, out float[] cb)
        {
            int n = w * h;
            bool[] inside = new bool[n];
            for (int i = 0; i < n; i++) inside[i] = sil[i] >= 0.5f;
            float[] dOut = DistanceTransform(inside, w, h);      // distance to nearest inside pixel
            bool[] outside = new bool[n];
            for (int i = 0; i < n; i++) outside[i] = !inside[i];
            float[] dIn = DistanceTransform(outside, w, h);      // distance to nearest outside pixel
            float[] d = new float[n];
            for (int i = 0; i < n; i++) d[i] = inside[i] ? -(dIn[i] - 0.5f) : (dOut[i] - 0.5f);
            double size = fx.Size;
            double lo, hi;
            if (fx.StrokeStyle == "InsF") { lo = -size; hi = 0; }
            else if (fx.StrokeStyle == "CtrF") { lo = -size * 0.5; hi = size * 0.5; }
            else { lo = 0; hi = size; }
            insideCov = new float[n];
            outsideCov = fx.StrokeStyle == "InsF" ? null : new float[n];
            cr = null; cg = null; cb = null;
            bool gradient = fx.PaintType == "GrFl" && fx.Gradient != null;
            if (gradient) { cr = new float[n]; cg = new float[n]; cb = new float[n]; }
            for (int y = 0; y < h; y++)
            {
                int cy = oT + y;
                for (int x = 0; x < w; x++)
                {
                    int i = y * w + x;
                    // Partial-coverage pixels state their boundary at (0.5 - alpha) from the centre
                    // (matches psd-tools' coverage-based signed distance on anti-aliased edges).
                    float a = sil[i];
                    float di = (a > 0f && a < 1f) ? (0.5f - a) : d[i];
                    float hiCov = (float)Math.Min(1.0, Math.Max(0.0, hi - di + 0.5));
                    float loCov = (float)Math.Min(1.0, Math.Max(0.0, di - lo + 0.5));
                    float cov = hiCov * loCov;
                    if (cov <= 0f) continue;
                    float inShare;
                    if (fx.StrokeStyle == "InsF") inShare = 1f;
                    else if (fx.StrokeStyle == "CtrF") inShare = (float)Math.Min(1.0, Math.Max(0.0, 0.5 - di));
                    else inShare = 0f;
                    insideCov[i] = cov * inShare;
                    if (outsideCov != null) outsideCov[i] = cov * (1f - inShare);
                    if (gradient)
                    {
                        int cx = oL + x;
                        double gr, gg, gb, ga;
                        EvaluateGradient(fx.Gradient, cx, cy, oL, oT, oR, oB, out gr, out gg, out gb, out ga);
                        cr[i] = (float)gr; cg[i] = (float)gg; cb[i] = (float)gb;
                    }
                }
            }
            if (!gradient)
            {
                cr = new float[n]; cg = new float[n]; cb = new float[n];
                float r = (float)fx.Color[0], g = (float)fx.Color[1], b = (float)fx.Color[2];
                for (int i = 0; i < n; i++) { cr[i] = r; cg[i] = g; cb[i] = b; }
            }
        }

        private static void ApplyInnerStroke(byte[] px, int w, int h, PsdEffectSpec fx, float[] insideCov, float[] cr, float[] cg, float[] cb)
        {
            if (insideCov == null || fx.Opacity <= 0) return;
            float op = (float)fx.Opacity;
            for (int i = 0, n = w * h; i < n; i++)
            {
                float c = insideCov[i];
                if (c <= 0f) continue;
                if (px[i * 4 + 3] == 0) continue;
                float wt = c * op;
                if (wt > 1f) wt = 1f;
                double r = px[i * 4] / 255.0, g = px[i * 4 + 1] / 255.0, b = px[i * 4 + 2] / 255.0;
                double br, bg, bb;
                PsdBlend.BlendRgb(r, g, b, cr[i], cg[i], cb[i], fx.BlendKey, out br, out bg, out bb);
                r += wt * (br - r); g += wt * (bg - g); b += wt * (bb - b);
                px[i * 4] = PsdCheck.ToByte(r); px[i * 4 + 1] = PsdCheck.ToByte(g); px[i * 4 + 2] = PsdCheck.ToByte(b);
            }
        }

        // ------------------------------------------------------------------ coverage builders

        private static float[] BuildShadowCoverage(float[] sil, int w, int h, double size, double chokePct, double distance, double angle, bool glow)
        {
            int n = w * h;
            double grow = size * Clamp(chokePct, 0, 100) / 100.0;
            float[] src = sil;
            if (grow > 0.05)
            {
                src = new float[n];
                bool[] inside = new bool[n];
                for (int i = 0; i < n; i++) inside[i] = sil[i] >= 0.5f;
                float[] dist = DistanceTransform(inside, w, h);
                for (int i = 0; i < n; i++)
                {
                    float reach = (float)Math.Min(1.0, Math.Max(0.0, grow + 1.0 - dist[i]));
                    src[i] = Math.Max(sil[i], reach);
                }
            }
            double radius = Math.Max(0.0, size - grow);
            float[] blurred;
            if (radius > 0.05)
            {
                float sigma = (float)(radius * 0.45);
                int kr = (int)Math.Ceiling(radius);
                blurred = GaussianBlur(src, w, h, sigma, kr);
            }
            else
            {
                blurred = (float[])src.Clone();
            }
            if (distance > 0.001 || Math.Abs(angle) > 1e-9)
            {
                double dx = -distance * Math.Cos(angle * Math.PI / 180.0);
                double dy = distance * Math.Sin(angle * Math.PI / 180.0);
                if (Math.Abs(dx) > 1e-6 || Math.Abs(dy) > 1e-6)
                    blurred = ShiftBilinear(blurred, w, h, (float)dx, (float)dy);
            }
            return blurred;
        }

        private static float[] BuildGlowCoverage(float[] sil, int w, int h, PsdEffectSpec fx)
        {
            int n = w * h;
            double size = fx.Size;
            double grow = size * Clamp(fx.Choke, 0, 100) / 100.0;
            double range = fx.Range;
            if (range < 1) range = 1;
            double gain = 100.0 / Math.Min(range, 100.0);
            if (fx.GlowType == "PcBL")
            {
                bool[] inside = new bool[n];
                for (int i = 0; i < n; i++) inside[i] = sil[i] >= 0.5f;
                float[] dist = DistanceTransform(inside, w, h); // distance to nearest silhouette pixel
                float[] cov = new float[n];
                double denom = Math.Max(1e-6, size - grow + 1.0);
                for (int i = 0; i < n; i++)
                {
                    double ramp = 1.0 - Math.Max(0.0, dist[i] - grow) / denom;
                    double c = Math.Min(1.0, Math.Max(0.0, ramp)) * 0.5;
                    c *= gain;
                    cov[i] = (float)Math.Min(1.0, c);
                }
                return cov;
            }
            float[] baseCov = BuildShadowCoverage(sil, w, h, size, fx.Choke, 0, 0, true);
            for (int i = 0; i < n; i++)
            {
                double c = baseCov[i] * gain;
                baseCov[i] = (float)Math.Min(1.0, c);
            }
            return baseCov;
        }

        private static float[] BlurAndShift(float[] src, int w, int h, double size, double chokePct, double distance, double angle)
        {
            double grow = size * Clamp(chokePct, 0, 100) / 100.0;
            double radius = Math.Max(0, size - grow);
            float[] blurred = radius > 0.05 ? GaussianBlur(src, w, h, (float)(radius * 0.45), (int)Math.Ceiling(radius)) : (float[])src.Clone();
            double dx = -distance * Math.Cos(angle * Math.PI / 180.0);
            double dy = distance * Math.Sin(angle * Math.PI / 180.0);
            if (Math.Abs(dx) > 1e-6 || Math.Abs(dy) > 1e-6) blurred = ShiftBilinear(blurred, w, h, (float)dx, (float)dy);
            return blurred;
        }

        private static float[] BlurOnly(float[] src, int w, int h, double size, double chokePct)
        {
            double grow = size * Clamp(chokePct, 0, 100) / 100.0;
            double radius = Math.Max(0, size - grow);
            if (radius <= 0.05) return (float[])src.Clone();
            return GaussianBlur(src, w, h, (float)(radius * 0.45), (int)Math.Ceiling(radius));
        }

        internal static float[] GaussianBlur(float[] src, int w, int h, float sigma, int radius)
        {
            if (radius <= 0 || sigma <= 1e-4f) return (float[])src.Clone();
            if (radius > 512) radius = 512;
            int k = radius * 2 + 1;
            float[] kernel = new float[k];
            double sum = 0;
            for (int i = -radius; i <= radius; i++)
            {
                double v = Math.Exp(-(i * i) / (2.0 * sigma * sigma));
                kernel[i + radius] = (float)v;
                sum += v;
            }
            for (int i = 0; i < k; i++) kernel[i] = (float)(kernel[i] / sum);
            float[] tmp = new float[w * h];
            float[] dst = new float[w * h];
            // horizontal (zero outside)
            for (int y = 0; y < h; y++)
            {
                int row = y * w;
                for (int x = 0; x < w; x++)
                {
                    float acc = 0;
                    int kmin = Math.Max(-radius, -x);
                    int kmax = Math.Min(radius, w - 1 - x);
                    for (int d = kmin; d <= kmax; d++) acc += src[row + x + d] * kernel[d + radius];
                    tmp[row + x] = acc;
                }
            }
            // vertical
            for (int y = 0; y < h; y++)
            {
                for (int x = 0; x < w; x++)
                {
                    float acc = 0;
                    int kmin = Math.Max(-radius, -y);
                    int kmax = Math.Min(radius, h - 1 - y);
                    for (int d = kmin; d <= kmax; d++) acc += tmp[(y + d) * w + x] * kernel[d + radius];
                    dst[y * w + x] = acc;
                }
            }
            return dst;
        }

        private static float[] ShiftBilinear(float[] src, int w, int h, float dx, float dy)
        {
            var dst = new float[w * h];
            for (int y = 0; y < h; y++)
            {
                float sy = y - dy;
                int y0 = (int)Math.Floor(sy);
                float fy = sy - y0;
                int y1 = y0 + 1;
                bool y0ok = y0 >= 0 && y0 < h, y1ok = y1 >= 0 && y1 < h;
                if (!y0ok && !y1ok) continue;
                for (int x = 0; x < w; x++)
                {
                    float sx = x - dx;
                    int x0 = (int)Math.Floor(sx);
                    float fx = sx - x0;
                    int x1 = x0 + 1;
                    bool x0ok = x0 >= 0 && x0 < w, x1ok = x1 >= 0 && x1 < w;
                    if (!x0ok && !x1ok) continue;
                    float v = 0;
                    if (y0ok)
                    {
                        if (x0ok) v += src[y0 * w + x0] * (1 - fx) * (1 - fy);
                        if (x1ok) v += src[y0 * w + x1] * fx * (1 - fy);
                    }
                    if (y1ok)
                    {
                        if (x0ok) v += src[y1 * w + x0] * (1 - fx) * fy;
                        if (x1ok) v += src[y1 * w + x1] * fx * fy;
                    }
                    dst[y * w + x] = v;
                }
            }
            return dst;
        }

        // ------------------------------------------------------------------ Euclidean distance transform (Felzenszwalb & Huttenlocher)

        /// <summary>Euclidean distance from each pixel to the nearest feature pixel (0 at feature pixels).</summary>
        internal static float[] DistanceTransform(bool[] feature, int w, int h)
        {
            int n = w * h;
            float[] grid = new float[n];
            const float INF = 1e20f;
            for (int i = 0; i < n; i++) grid[i] = feature[i] ? 0f : INF;
            int maxDim = Math.Max(w, h);
            float[] f = new float[maxDim];
            float[] d = new float[maxDim];
            int[] v = new int[maxDim];
            float[] z = new float[maxDim + 1];
            // columns
            for (int x = 0; x < w; x++)
            {
                for (int y = 0; y < h; y++) f[y] = grid[y * w + x];
                Edt1D(f, d, v, z, h);
                for (int y = 0; y < h; y++) grid[y * w + x] = d[y];
            }
            // rows
            for (int y = 0; y < h; y++)
            {
                int row = y * w;
                for (int x = 0; x < w; x++) f[x] = grid[row + x];
                Edt1D(f, d, v, z, w);
                for (int x = 0; x < w; x++) grid[row + x] = d[x];
            }
            for (int i = 0; i < n; i++) grid[i] = (float)Math.Sqrt(Math.Max(0.0, grid[i]));
            return grid;
        }

        private static void Edt1D(float[] f, float[] d, int[] v, float[] z, int n)
        {
            if (n <= 0) return;
            if (n == 1) { d[0] = f[0]; return; }
            int k = 0;
            v[0] = 0;
            z[0] = float.NegativeInfinity;
            z[1] = float.PositiveInfinity;
            for (int q = 1; q < n; q++)
            {
                float s;
                while (true)
                {
                    int p = v[k];
                    s = ((f[q] + (float)q * q) - (f[p] + (float)p * p)) / (2f * q - 2f * p);
                    if (s <= z[k] && k > 0) { k--; continue; }
                    break;
                }
                k++;
                v[k] = q;
                z[k] = s;
                z[k + 1] = float.PositiveInfinity;
            }
            k = 0;
            for (int q = 0; q < n; q++)
            {
                while (z[k + 1] < q) k++;
                int p = v[k];
                float dq = q - p;
                d[q] = dq * dq + f[p];
            }
        }

        private static double Clamp(double v, double lo, double hi) { return v < lo ? lo : (v > hi ? hi : v); }
    }
}
