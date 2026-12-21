// RealTimeMaskPainter v0.12.0 - PSD codec (pure C#, no Unity/Python/third-party runtime dependencies)
// Namespace: Yuwanovo.MaskPainter.Psd
//
// Public data model for PSD import/export.
// Coordinates are PSD native: top-left origin, X right, Y down; bounds are Left/Top/Right/Bottom
// (Right/Bottom exclusive). Layer bounds may be negative and may extend beyond the canvas.
// Rgba arrays are top-down (row 0 = top), row-major, straight (non-premultiplied) RGBA.
// Roots / Children are top-to-bottom (same order as the Photoshop Layers panel).

using System;
using System.Collections.Generic;

namespace Yuwanovo.MaskPainter.Psd
{
    /// <summary>Exception thrown for malformed or unsupported PSD files.</summary>
    public sealed class PsdException : Exception
    {
        public PsdException(string message) : base(message) { }
        public PsdException(string message, Exception inner) : base(message, inner) { }
    }

    /// <summary>One "forced rasterization / baked feature" report entry.</summary>
    public sealed class ForcedRasterNote
    {
        public string LayerName { get; set; }
        /// <summary>Type, Shape, SmartObject, Adjustment, Fill, LayerEffects, UnsupportedEffect, Mask, Clipping, GroupMask, GroupOpacity, GroupEffects, GroupClip, EmptyLayer, ...</summary>
        public string Kind { get; set; }
        public string Reason { get; set; }

        public override string ToString()
        {
            return "[" + (Kind ?? "") + "] " + (LayerName ?? "") + ": " + (Reason ?? "");
        }
    }

    /// <summary>
    /// One layer of the imported document (already baked: adjustments, fills, layer effects,
    /// masks and clipping are folded into <see cref="Rgba"/> as documented per feature).
    /// Opacity/BlendModeKey/Clipping are preserved as layer attributes for the host compositor.
    /// </summary>
    public sealed class PsdLayer
    {
        public string Name { get; set; } = "";
        public bool IsGroup { get; set; }
        public List<PsdLayer> Children { get; set; } = new List<PsdLayer>();
        public bool Visible { get; set; } = true;
        /// <summary>0..255.</summary>
        public int Opacity { get; set; } = 255;
        /// <summary>Raw Photoshop 4-character blend key, e.g. "norm", "mul ", "scrn", "pass". Use PsdBlendModes for friendly names.</summary>
        public string BlendModeKey { get; set; } = "norm";
        /// <summary>True when this layer is clipped to the layer below it (the "base" of the clipping group).</summary>
        public bool Clipping { get; set; }
        /// <summary>Extension: true when the importer already cropped this layer's alpha by the clipping base's alpha.
        /// The host should NOT re-apply clipping when compositing such layers, and the exporter omits the PSD
        /// clipping flag for them (otherwise Photoshop would crop the alpha a second time). Layers constructed by
        /// the host with Clipping=true and this flag left false are written as native PSD clipping layers.</summary>
        public bool ClippingAlphaApplied { get; set; }
        public int Left { get; set; }
        public int Top { get; set; }
        public int Right { get; set; }
        public int Bottom { get; set; }
        /// <summary>Top-down straight RGBA, size = (Right-Left) x (Bottom-Top). Null = empty layer / group without pixels.</summary>
        public byte[] Rgba { get; set; }
        /// <summary>True when pixels were produced by rasterizing/baking something beyond a plain pixel layer (text, shape, smart object, fill, effects, mask, clip, adjustment...).</summary>
        public bool Rasterized { get; set; }
        public string RasterizationReason { get; set; }
        /// <summary>True for non-group, non-adjustment pixel-bearing layers that could serve as the document base image.</summary>
        public bool IsBaseCandidate { get; set; }
        /// <summary>Pixel / Type / Shape / SmartObject / Fill / Group.</summary>
        public string SourceKind { get; set; } = "Pixel";
        /// <summary>Photoshop layer id (lyid) when known, else 0.</summary>
        public int LayerId { get; set; }

        // Convenience helpers (not serialized by the host).
        public int Width { get { return Right - Left; } }
        public int Height { get { return Bottom - Top; } }
        public bool HasPixels { get { return Rgba != null && Rgba.Length > 0 && Width > 0 && Height > 0; } }

        public PsdLayer() { }

        public PsdLayer(string name, bool isGroup)
        {
            Name = name ?? "";
            IsGroup = isGroup;
            SourceKind = isGroup ? "Group" : "Pixel";
            if (isGroup) BlendModeKey = "pass";
        }

        /// <summary>Depth-first enumeration including this layer.</summary>
        public IEnumerable<PsdLayer> DescendantsAndSelf()
        {
            yield return this;
            if (Children != null)
            {
                foreach (var c in Children)
                {
                    if (c == null) continue;
                    foreach (var d in c.DescendantsAndSelf()) yield return d;
                }
            }
        }

        public override string ToString()
        {
            return (IsGroup ? "Group " : "") + "'" + Name + "' [" + SourceKind + "] " +
                   "(" + Left + "," + Top + "," + Right + "," + Bottom + ")";
        }
    }

    /// <summary>Options for <see cref="PsdCodec.Import"/>.</summary>
    public sealed class PsdImportOptions
    {
        /// <summary>When true, the document already has a base image: NO base is extracted (even when a RealTimeMaskPainter
        /// base marker 0x4D50 is present); Base is null and every layer is returned in Roots. HadBaseMarker/BaseLayerId still
        /// report the marker (and a warning is added). Use this for "append as layers" / documents that already have a base.</summary>
        public bool ExistingDocumentHasBase { get; set; }

        /// <summary>Source file name/path, reported in PsdImportResult.SourceName.</summary>
        public string SourcePath { get; set; }

        /// <summary>Optional progress callback: (fraction 0..1, stage description).</summary>
        public Action<float, string> Progress { get; set; }

        /// <summary>Optional cancellation callback: return true to abort (OperationCanceledException is thrown).</summary>
        public Func<bool> Cancel { get; set; }

        /// <summary>If false, hidden layers are skipped entirely (default true: kept as hidden output layers).</summary>
        public bool IncludeHiddenLayers { get; set; } = true;

        /// <summary>If false, enabled layer effects are not baked (they are still reported). Default true.</summary>
        public bool BakeLayerEffects { get; set; } = true;

        /// <summary>If false, no default base is auto-selected when no marker exists (Base stays null unless ExistingDocumentHasBase is false and this is true).</summary>
        public bool AutoDetectBase { get; set; } = true;
    }

    /// <summary>Result of <see cref="PsdCodec.Import"/>.</summary>
    public sealed class PsdImportResult
    {
        public int Width { get; set; }
        public int Height { get; set; }
        /// <summary>Top-to-bottom roots (base layer removed if it was selected as Base, unless ExistingDocumentHasBase forced all layers to remain).</summary>
        public List<PsdLayer> Roots { get; set; } = new List<PsdLayer>();
        /// <summary>Extracted base layer (null when none). Its Rgba is canvas-sized (0,0,Width,Height).</summary>
        public PsdLayer Base { get; set; }
        /// <summary>Canvas-sized top-down straight RGBA of the base image (same buffer as Base.Rgba).</summary>
        public byte[] BaseRgba { get; set; }
        public int BaseLeft { get; set; }
        public int BaseTop { get; set; }
        public int BaseRight { get; set; }
        public int BaseBottom { get; set; }
        /// <summary>True when the PSD contained a RealTimeMaskPainter base marker (Image Resource 0x4D50).</summary>
        public bool HadBaseMarker { get; set; }
        /// <summary>Layer id recorded in the base marker (when present).</summary>
        public int BaseLayerId { get; set; }
        public List<ForcedRasterNote> ForcedRasterizations { get; set; } = new List<ForcedRasterNote>();
        public List<string> Warnings { get; set; } = new List<string>();
        /// <summary>Canvas-sized top-down RGBA of the PSD merged composite (straight alpha; alpha=255 for RGB documents).</summary>
        public byte[] MergedCompositeRgba { get; set; }
        public bool MergedHasAlpha { get; set; }
        /// <summary>v0.12.13：源 PSD 位深（8/16/32）与颜色模式（1=Grayscale, 3=RGB）。</summary>
        public int SourceBitDepth { get; set; } = 8;
        public int SourceColorMode { get; set; } = 3;
        /// <summary>Raw JSON of the "meta" object stored in the base marker, or null.</summary>
        public string MetadataJson { get; set; }
        public string SourceName { get; set; }
        public bool IsPsb { get; set; }
        /// <summary>Number of layers (including groups) in the imported tree, excluding the extracted base.</summary>
        public int LayerCount { get; set; }
        /// <summary>All PSD Image Resources keyed by resource id (raw payload). Includes the custom 0x4D50 base marker, ICC profile, resolution info, etc.</summary>
        public Dictionary<int, byte[]> ImageResources { get; set; } = new Dictionary<int, byte[]>();

        /// <summary>
        /// Optional "merged composite fallback" for a layer: crops MergedCompositeRgba to the layer's
        /// bounds (canvas-clipped). For layers with unsupported effects the host may offer these
        /// pixels instead of the baked layer (window: "skip this layer / use composite fallback").
        /// </summary>
        public byte[] CropMergedToLayer(PsdLayer layer)
        {
            if (layer == null || MergedCompositeRgba == null || Width <= 0 || Height <= 0) return null;
            if (layer.IsGroup) return null;
            int l = Math.Max(layer.Left, 0), t = Math.Max(layer.Top, 0);
            int r = Math.Min(layer.Right, Width), b = Math.Min(layer.Bottom, Height);
            int w = layer.Right - layer.Left, h = layer.Bottom - layer.Top;
            if (w <= 0 || h <= 0) return null;
            var dst = new byte[w * h * 4];
            for (int y = 0; y < h; y++)
            {
                int cy = layer.Top + y;
                if (cy < 0 || cy >= Height) continue;
                for (int x = 0; x < w; x++)
                {
                    int cx = layer.Left + x;
                    if (cx < 0 || cx >= Width) continue;
                    int si = (cy * Width + cx) * 4;
                    int di = (y * w + x) * 4;
                    dst[di] = MergedCompositeRgba[si];
                    dst[di + 1] = MergedCompositeRgba[si + 1];
                    dst[di + 2] = MergedCompositeRgba[si + 2];
                    dst[di + 3] = MergedCompositeRgba[si + 3];
                }
            }
            return dst;
        }

        public PsdLayer FindLayer(string name)
        {
            if (Roots == null) return null;
            foreach (var r in Roots)
            {
                if (r == null) continue;
                foreach (var l in r.DescendantsAndSelf())
                    if (l.Name == name) return l;
            }
            return null;
        }
    }

    /// <summary>Request for <see cref="PsdCodec.Export"/>.</summary>
    public sealed class PsdExportRequest
    {
        public int Width { get; set; }
        public int Height { get; set; }
        /// <summary>Top-to-bottom roots (pixel layers and groups; groups must have IsGroup=true and no Rgba).</summary>
        public List<PsdLayer> Roots { get; set; } = new List<PsdLayer>();
        /// <summary>Base layer: written as a normal pixel layer marked by Image Resource 0x4D50 when IncludeBase is true. Rgba must match its bounds (or, if bounds are empty, full canvas).</summary>
        public PsdLayer Base { get; set; }
        public bool IncludeBase { get; set; } = true;
        public bool IncludeHidden { get; set; } = true;
        /// <summary>Canvas-sized top-down RGBA used for the PSD merged composite (cropped to canvas). If null, a simple composite of the written layers is used.</summary>
        public byte[] MergedCompositeRgba { get; set; }
        public bool MergedHasAlpha { get; set; }
        /// <summary>Metadata JSON stored under "meta" in the 0x4D50 base-marker resource (null/empty = none).</summary>
        public string MetadataJson { get; set; }
        /// <summary>Layer id written into the base marker; defaults to Base.LayerId when > 0, else 1.</summary>
        public int? BaseLayerId { get; set; }
        /// <summary>Write RLE-compressed layer channels (default true; false = raw).</summary>
        public bool UseRle { get; set; } = true;
        /// <summary>Optional progress callback: (fraction 0..1, stage description).</summary>
        public Action<float, string> Progress { get; set; }
        /// <summary>Optional cancellation callback: return true to abort (OperationCanceledException is thrown).</summary>
        public Func<bool> Cancel { get; set; }
    }

    /// <summary>Photoshop blend-mode key helpers.</summary>
    public static class PsdBlendModes
    {
        public const string Normal = "norm";
        public const string PassThrough = "pass";
        public const string Multiply = "mul ";
        public const string Screen = "scrn";
        public const string Overlay = "over";
        public const string Darken = "dark";
        public const string Lighten = "lite";
        public const string ColorDodge = "div ";
        public const string ColorBurn = "idiv";
        public const string LinearDodge = "lddg";
        public const string LinearBurn = "lbrn";
        public const string HardLight = "hLit";
        public const string SoftLight = "sLit";
        public const string VividLight = "vLit";
        public const string LinearLight = "lLit";
        public const string PinLight = "pLit";
        public const string HardMix = "hMix";
        public const string Difference = "diff";
        public const string Exclusion = "smud";
        public const string Subtract = "fsub";
        public const string Divide = "fdiv";
        public const string Hue = "hue ";
        public const string Saturation = "sat ";
        public const string Color = "colr";
        public const string Luminosity = "lum ";
        public const string DarkerColor = "dkCl";
        public const string LighterColor = "lgCl";
        public const string Dissolve = "diss";

        private static readonly Dictionary<string, string> Aliases = BuildAliases();

        private static Dictionary<string, string> BuildAliases()
        {
            var d = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
            void Add(string key, string canonical, params string[] names)
            {
                d[key] = canonical;
                foreach (var n in names) d[n] = canonical;
            }
            Add("norm", Normal, "normal", "nrml", "nrml");
            Add("pass", PassThrough, "passthrough", "pass through", "pass through");
            Add("mul ", Multiply, "mul", "multiply", "mltp");
            Add("scrn", Screen, "screen", "scrn");
            Add("over", Overlay, "overlay");
            Add("dark", Darken, "darken");
            Add("lite", Lighten, "lighten");
            Add("div ", ColorDodge, "div", "dodge", "colordodge", "color dodge");
            Add("idiv", ColorBurn, "burn", "colorburn", "color burn");
            Add("lddg", LinearDodge, "lineardodge", "linear dodge", "add");
            Add("lbrn", LinearBurn, "linearburn", "linear burn");
            Add("hLit", HardLight, "hardlight", "hard light");
            Add("sLit", SoftLight, "softlight", "soft light");
            Add("vLit", VividLight, "vividlight", "vivid light");
            Add("lLit", LinearLight, "linearlight", "linear light");
            Add("pLit", PinLight, "pinlight", "pin light");
            Add("hMix", HardMix, "hardmix", "hard mix");
            Add("diff", Difference, "difference");
            Add("smud", Exclusion, "excl", "exclusion");
            Add("fsub", Subtract, "subtract");
            Add("fdiv", Divide, "divide");
            Add("hue ", Hue, "hue");
            Add("sat ", Saturation, "saturation", "sat");
            Add("colr", Color, "color");
            Add("lum ", Luminosity, "luminosity", "lum");
            Add("dkCl", DarkerColor, "darkercolor", "darker color");
            Add("lgCl", LighterColor, "lightercolor", "lighter color");
            Add("diss", Dissolve, "dissolve");
            return d;
        }

        /// <summary>Normalize a friendly or raw blend key to the raw 4-character PSD key (e.g. "dodge" -> "div "). Unknown keys are returned unchanged (padded/truncated to 4 chars).</summary>
        public static string ToPsdKey(string key)
        {
            if (string.IsNullOrEmpty(key)) return Normal;
            if (Aliases.TryGetValue(key, out var k)) return k;
            if (key.Length == 4) return key;
            if (key.Length < 4) return key.PadRight(4, ' ');
            return key.Substring(0, 4);
        }

        /// <summary>Friendly short name for a raw PSD key (norm, mul, scrn, over, dark, lite, dodge, burn, hLit, sLit, diff, excl, ...). Unknown keys are returned trimmed.</summary>
        public static string ToFriendlyKey(string psdKey)
        {
            if (string.IsNullOrEmpty(psdKey)) return "norm";
            if (psdKey.Length < 4) psdKey = psdKey.PadRight(4, ' ');
            switch (psdKey)
            {
                case "norm": return "norm";
                case "pass": return "pass";
                case "mul ": return "mul";
                case "scrn": return "scrn";
                case "over": return "over";
                case "dark": return "dark";
                case "lite": return "lite";
                case "div ": return "dodge";
                case "idiv": return "burn";
                case "lddg": return "lddg";
                case "lbrn": return "lbrn";
                case "hLit": return "hLit";
                case "sLit": return "sLit";
                case "vLit": return "vLit";
                case "lLit": return "lLit";
                case "pLit": return "pLit";
                case "hMix": return "hMix";
                case "diff": return "diff";
                case "smud": return "excl";
                case "fsub": return "fsub";
                case "fdiv": return "fdiv";
                case "hue ": return "hue";
                case "sat ": return "sat";
                case "colr": return "colr";
                case "lum ": return "lum";
                case "dkCl": return "dkCl";
                case "lgCl": return "lgCl";
                case "diss": return "diss";
                default: return psdKey.Trim();
            }
        }

        /// <summary>True when the key is one of the common separable modes supported by most host compositors.</summary>
        public static bool IsCommon(string psdKey)
        {
            string k = ToPsdKey(psdKey);
            switch (k)
            {
                case "norm": case "pass": case "mul ": case "scrn": case "over": case "dark": case "lite":
                case "div ": case "idiv": case "hLit": case "sLit": case "diff": case "smud":
                case "lddg": case "lbrn": case "vLit": case "lLit": case "pLit": case "hMix":
                case "fsub": case "fdiv": case "hue ": case "sat ": case "colr": case "lum ":
                case "dkCl": case "lgCl":
                    return true;
                default:
                    return false;
            }
        }
    }

    /// <summary>Kinds used in <see cref="ForcedRasterNote.Kind"/>.</summary>
    public static class PsdForcedKinds
    {
        public const string Type = "Type";
        public const string Shape = "Shape";
        public const string SmartObject = "SmartObject";
        public const string Adjustment = "Adjustment";
        public const string Fill = "Fill";
        public const string LayerEffects = "LayerEffects";
        public const string UnsupportedEffect = "UnsupportedEffect";
        public const string Mask = "Mask";
        public const string Clipping = "Clipping";
        public const string GroupMask = "GroupMask";
        public const string GroupOpacity = "GroupOpacity";
        public const string GroupEffects = "GroupEffects";
        public const string GroupClip = "GroupClip";
        public const string GroupBlend = "GroupBlend";
        public const string EmptyLayer = "EmptyLayer";
        public const string BaseFallback = "BaseFallback";
    }

    /// <summary>Small internal helpers shared across the codec.</summary>
    internal static class PsdCheck
    {
        public static void Progress(Action<float, string> cb, float fraction, string stage)
        {
            if (cb == null) return;
            try { cb(fraction, stage); } catch { /* progress callbacks must never break import/export */ }
        }

        public static void Cancelled(Func<bool> cancel)
        {
            if (cancel != null && cancel())
                throw new OperationCanceledException("PSD operation cancelled by caller.");
        }

        public static int Clamp(int v, int lo, int hi) { return v < lo ? lo : (v > hi ? hi : v); }
        public static double Clamp(double v, double lo, double hi) { return v < lo ? lo : (v > hi ? hi : v); }
        public static byte ToByte(double v01)
        {
            double v = v01 * 255.0;
            if (v <= 0.0) return 0;
            if (v >= 255.0) return 255;
            return (byte)(v + 0.5);
        }
    }
}
