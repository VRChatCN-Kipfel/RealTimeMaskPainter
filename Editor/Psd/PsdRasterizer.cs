// Layer rasterizer / baker: turns the raw PSD layer tree into the public PsdLayer tree.
// - Cached pixels are used for pixel/text/shape/smart-object layers (never re-rendered).
// - Layer masks are baked into alpha; fill layers (SoCo/GdFl) are evaluated to pixel layers.
// - Adjustment layers are baked into their target layers (clipped: the clipping base / chain;
//   unclipped: all layers below in the same group/root).
// - Clipping pixel layers stay as layers with Clipping=true and alpha cropped by the base alpha
//   (or are baked into the base when the base has non-default opacity/blend, for exactness).
// - Layer effects (ColorOverlay/GradientOverlay/Stroke/DropShadow/OuterGlow/InnerGlow/InnerShadow)
//   are baked into the layer and may expand its bounds; unsupported enabled effects are reported.
// - Group masks/opacity are pushed down into descendant pixels; group blend/clipping is preserved
//   and reported. The base layer is extracted from the processed tree (canvas-cropped, opacity baked).
using System;
using System.Collections.Generic;
using System.Linq;

namespace Yuwanovo.MaskPainter.Psd
{
    internal sealed class WorkLayer
    {
        public RawLayer Raw;
        public PsdLayer Out;
        public bool IsGroup;
        public bool IsAdjustment;
        public bool IsBase;
        public bool Removed;
        public WorkLayer Parent;
        public List<WorkLayer> Children = new List<WorkLayer>();
        public string Name { get { return Raw != null ? Raw.Name : (Out != null ? Out.Name : ""); } }
        public bool IsPixelLike { get { return !IsGroup && !IsAdjustment; } }
        public bool Clipping { get { return Raw != null ? Raw.Clipping : (Out != null && Out.Clipping); } }
    }

    internal sealed class MaskSampler
    {
        public int L, T, R, B;         // coordinates where Gray/Blurred is defined
        public byte[] Gray;            // raw mask values, null if no pixel data
        public int Bg;                 // 0..255
        public bool Invert;
        public int Density = 255;
        public int ChannelW, ChannelH;
        public bool HasRaw;
        private float[] _blurred;
        private int _bl, _bt, _br, _bb;
        private float _blurBg;

        public bool HasArea { get { return (R - L) > 0 && (B - T) > 0; } }

        public static MaskSampler Build(RawDocument doc, RawMask mask, Action<string> warn)
        {
            if (mask == null) return null;
            if (mask.Disabled) return null;
            var s = new MaskSampler();
            s.Bg = mask.Background;
            s.Invert = mask.Invert;
            s.Density = mask.UserDensity;
            if (s.Density < 0) s.Density = 255;
            s.L = mask.ChannelLeft; s.T = mask.ChannelTop; s.R = mask.ChannelRight; s.B = mask.ChannelBottom;
            s.ChannelW = Math.Max(0, s.R - s.L);
            s.ChannelH = Math.Max(0, s.B - s.T);
            if (mask.Channel != null && s.ChannelW > 0 && s.ChannelH > 0 && mask.Channel.DataOffset >= 0 && mask.Channel.Length >= 2)
            {
                try
                {
                    s.Gray = RasterizerUtil.DecodeRawChannel(doc.Data, mask.Channel.DataOffset, mask.Channel.Length, s.ChannelW, s.ChannelH, doc.LayerDataDepth);
                    s.HasRaw = s.Gray != null;
                }
                catch (Exception e)
                {
                    warn("蒙版通道解码失败: " + e.Message);
                    s.Gray = null;
                }
            }
            if (mask.UserFeather > 0.01 && s.HasRaw)
            {
                try
                {
                    double sigma = mask.UserFeather * 0.5;
                    int pad = (int)Math.Ceiling(3.0 * sigma);
                    int bl = s.L - pad, bt = s.T - pad, br = s.R + pad, bb = s.B + pad;
                    int w = br - bl, h = bb - bt;
                    if ((long)w * h < 40_000_000L)
                    {
                        float[] buf = new float[w * h];
                        float bgf = s.Bg / 255f;
                        for (int i = 0; i < buf.Length; i++) buf[i] = bgf;
                        for (int y = 0; y < s.ChannelH; y++)
                        {
                            int dy = s.T + y - bt;
                            for (int x = 0; x < s.ChannelW; x++)
                            {
                                int dx = s.L + x - bl;
                                float v = s.Gray[y * s.ChannelW + x] / 255f;
                                if (s.Invert) v = 1f - v;
                                buf[dy * w + dx] = v;
                            }
                        }
                        int kr = (int)Math.Ceiling(3.0 * sigma);
                        var blurred = PsdEffectsRenderer.GaussianBlur(buf, w, h, (float)sigma, kr);
                        float d = s.Density / 255f;
                        for (int i = 0; i < blurred.Length; i++)
                        {
                            float v = blurred[i];
                            blurred[i] = 1f - (1f - v) * d;
                        }
                        s._blurred = blurred; s._bl = bl; s._bt = bt; s._br = br; s._bb = bb;
                        s._blurBg = 1f - (1f - (s.Invert ? 1f - bgf : bgf)) * d;
                    }
                }
                catch { s._blurred = null; }
            }
            return s;
        }

        private float ApplyDensity(float v)
        {
            return 1f - (1f - v) * (Density / 255f);
        }

        /// <summary>Mask coverage 0..1 at canvas coordinates (outside the mask rectangle: background color).</summary>
        public float At(int cx, int cy)
        {
            if (_blurred != null)
            {
                if (cx >= _bl && cx < _br && cy >= _bt && cy < _bb) return _blurred[(cy - _bt) * (_br - _bl) + (cx - _bl)];
                return _blurBg;
            }
            float v = Bg / 255f;
            if (Gray != null && cx >= L && cx < R && cy >= T && cy < B)
            {
                v = Gray[(cy - T) * (R - L) + (cx - L)] / 255f;
            }
            if (Invert) v = 1f - v;
            return ApplyDensity(v);
        }
    }

    internal static class RasterizerUtil
    {
        public static byte[] DecodeRawChannel(byte[] data, int dataOffset, int channelLength, int width, int height, int depth = 8)
        {
            int bps = PsdDepth.BytesPerSample(depth);
            int expected = checked(width * height * bps);
            if (channelLength < 2) return null;
            if (dataOffset < 0 || dataOffset + 2 > data.Length) return null;
            int compression = (data[dataOffset] << 8) | data[dataOffset + 1];
            int payloadOff = dataOffset + 2;
            int payloadLen = channelLength - 2;
            if (payloadLen < 0) payloadLen = 0;
            if (payloadOff + payloadLen > data.Length) payloadLen = data.Length - payloadOff;
            switch (compression)
            {
                case 0:
                    {
                        var dst = new byte[expected];
                        int n = Math.Min(expected, payloadLen);
                        if (n > 0) Buffer.BlockCopy(data, payloadOff, dst, 0, n);
                        return PsdDepth.To8Bit(dst, width, height, depth);
                    }
                case 1:
                    {
                        int rowSize = width * bps;
                        bool large = PsdDepth.LargeRleCounts(data, payloadOff, payloadLen, height, rowSize, depth);
                        byte[] raw = PsdRle.DecodeStream(data, payloadOff, payloadLen, height, rowSize, large);
                        return PsdDepth.To8Bit(raw, width, height, depth);
                    }
                case 2:
                case 3:
                    {
                        byte[] raw = PsdZip.Decompress(data, payloadOff, payloadLen, expected, compression == 3, width, height, depth);
                        return PsdDepth.To8Bit(raw, width, height, depth);
                    }
                default:
                    throw new PsdException("Unknown channel compression type " + compression + ".");
            }
        }
    }

    internal static class PsdRasterizer
    {
        private sealed class Ctx
        {
            public RawDocument Doc;
            public PsdImportOptions Options;
            public PsdImportResult Result;
            public int W, H;
            public double? GlobalAngle;
            public int TotalLayers;
            public int DoneLayers;
            public int LastProgressBucket = -1;
            public WorkLayer BaseWork;
            public bool MarkerBase;
            public Dictionary<RawLayer, MaskSampler> MaskSamplers = new Dictionary<RawLayer, MaskSampler>();
            public Dictionary<WorkLayer, MaskSampler> Samplers = new Dictionary<WorkLayer, MaskSampler>();
            public Dictionary<WorkLayer, PsdAdjustmentOp> ParsedAdjustments = new Dictionary<WorkLayer, PsdAdjustmentOp>();
            public Dictionary<WorkLayer, bool> AdjustmentParsed = new Dictionary<WorkLayer, bool>();

            public void Warn(string msg)
            {
                if (!string.IsNullOrEmpty(msg)) Result.Warnings.Add(msg);
            }

            public void Forced(string layerName, string kind, string reason)
            {
                Result.ForcedRasterizations.Add(new ForcedRasterNote { LayerName = layerName ?? "", Kind = kind, Reason = reason ?? "" });
            }

            public void Mark(PsdLayer layer, string reason)
            {
                if (layer == null) return;
                layer.Rasterized = true;
                if (string.IsNullOrEmpty(layer.RasterizationReason)) layer.RasterizationReason = reason;
                else if (!layer.RasterizationReason.Contains(reason)) layer.RasterizationReason += "; " + reason;
            }

            public void Tick(int layers, float baseFraction, float span)
            {
                DoneLayers += layers;
                if (TotalLayers <= 0) return;
                float frac = baseFraction + span * Math.Min(1f, DoneLayers / (float)TotalLayers);
                int bucket = (int)(frac * 20f);
                if (bucket != LastProgressBucket)
                {
                    LastProgressBucket = bucket;
                    PsdCheck.Progress(Options.Progress, frac, "烘焙图层");
                }
                PsdCheck.Cancelled(Options.Cancel);
            }
        }

        public static PsdImportResult Run(RawDocument doc, PsdImportOptions options, string sourceName)
        {
            options = options ?? new PsdImportOptions();
            var result = new PsdImportResult
            {
                Width = doc.Width,
                Height = doc.Height,
                SourceName = sourceName ?? options.SourcePath,
                IsPsb = false,
                MergedCompositeRgba = doc.MergedRgba,
                MergedHasAlpha = doc.MergedHasAlpha,
                MetadataJson = doc.BaseMarkerMetaJson,
                BaseLayerId = doc.HasBaseMarker ? doc.BaseMarkerLayerId : 0,
                BaseLeft = 0,
                BaseTop = 0,
                BaseRight = doc.Width,
                BaseBottom = doc.Height,
                SourceBitDepth = doc.Depth,
                SourceColorMode = doc.ColorMode,
            };
            // Reader warnings are collected in doc.Warnings; merge them first.
            if (doc.Warnings != null) result.Warnings.AddRange(doc.Warnings);
            if (doc.Depth == 16)
                result.Warnings.Add("PSD 位深 16-bit：已按 (v+128)/257 四舍五入转换为 8-bit RGBA（全分辨率与图层保留；内部文档/导出为 8-bit，高 8 位精度不可恢复）。");
            else if (doc.Depth == 32)
                result.Warnings.Add("PSD 位深 32-bit 浮点：已按 clamp(0..1)×255 四舍五入量化到 8-bit RGBA（不做 HDR 色调映射/额外 gamma 转换；全分辨率与图层保留）。");
            result.ImageResources = new Dictionary<int, byte[]>(doc.Resources);

            var ctx = new Ctx
            {
                Doc = doc,
                Options = options,
                Result = result,
                W = doc.Width,
                H = doc.Height,
            };
            byte[] ga;
            // Image Resource 0x040D (1037) = Global Angle (4-byte integer; default 30 degrees).
            if (doc.Resources.TryGetValue(0x040D, out ga) && ga != null && ga.Length >= 4)
            {
                int ang = (ga[0] << 24) | (ga[1] << 16) | (ga[2] << 8) | ga[3];
                ctx.GlobalAngle = ang;
            }

            PsdCheck.Progress(options.Progress, 0.02f, "解析 PSD 结构完成");

            // --- Choose the base layer -------------------------------------------------
            RawLayer baseRaw = null;
            bool markerUsed = false;
            if (doc.HasBaseMarker && options.ExistingDocumentHasBase)
            {
                // The caller already has a base image ("import as layers / append"): do NOT extract the
                // marked base layer; keep every layer in Roots. The marker info is still reported.
                ctx.Warn("ExistingDocumentHasBase=true：保留全部图层（不提取底图标记指向的图层 '" + "(lyid=" + doc.BaseMarkerLayerId + ")" + "'）。");
            }
            else if (doc.HasBaseMarker)
            {
                RawLayer found = null;
                RawLayer foundAny = null;
                foreach (var l in doc.AllLayers)
                {
                    if (l.LayerId == doc.BaseMarkerLayerId)
                    {
                        if (foundAny == null) foundAny = l;
                        if (l.IsPixelLike) { found = l; break; }
                    }
                }
                if (found == null) found = foundAny;
                if (found != null && !found.IsGroup)
                {
                    baseRaw = found;
                    markerUsed = true;
                }
                else
                {
                    ctx.Warn("底图标记指向的图层 (lyid=" + doc.BaseMarkerLayerId + ") 未找到或不是像素层；回退为默认底图规则。");
                }
            }
            if (baseRaw == null && !options.ExistingDocumentHasBase && options.AutoDetectBase && !doc.HasBaseMarker)
            {
                // Bottom-most visible pixel-like root layer (fallback: bottom-most pixel-like root).
                RawLayer hiddenCandidate = null;
                for (int i = doc.Roots.Count - 1; i >= 0; i--)
                {
                    var l = doc.Roots[i];
                    if (l.IsGroup || !l.IsPixelLike || l.Clipping) continue;
                    if (l.Right <= 0 || l.Bottom <= 0 || l.Left >= doc.Width || l.Top >= doc.Height) continue;
                    if (l.FillKey == "PtFl") continue;
                    if (hiddenCandidate == null) hiddenCandidate = l;
                    if (l.Visible)
                    {
                        baseRaw = l;
                        break;
                    }
                }
                if (baseRaw == null) baseRaw = hiddenCandidate;
                if (baseRaw != null && !baseRaw.Visible)
                    ctx.Warn("默认底图候选图层 '" + baseRaw.Name + "' 为隐藏层（最底层可见像素层不存在）。");
            }
            if (baseRaw != null) baseRaw.IsBase = true;
            result.HadBaseMarker = doc.HasBaseMarker;
            result.BaseLayerId = doc.HasBaseMarker ? doc.BaseMarkerLayerId : 0;

            // --- Build the work tree ---------------------------------------------------
            var workRoots = new List<WorkLayer>();
            foreach (var r in doc.Roots) workRoots.Add(BuildWork(r, null, ctx));
            ctx.TotalLayers = Math.Max(1, doc.AllLayers.Count + doc.Roots.Count);
            ctx.BaseWork = FindBase(workRoots, baseRaw);

            // --- Rasterize -------------------------------------------------------------
            ProcessContainer(workRoots, null, ctx);
            PsdCheck.Progress(options.Progress, 0.9f, "整理输出图层");

            // --- Extract the base layer ------------------------------------------------
            if (ctx.BaseWork != null)
            {
                ExtractBase(ctx);
            }
            else if (doc.HasBaseMarker && !options.ExistingDocumentHasBase)
            {
                ctx.Warn("底图标记未匹配到图层，Base 为空。");
            }

            // --- Build output tree -----------------------------------------------------
            var outputs = new List<PsdLayer>();
            foreach (var w in workRoots)
            {
                var o = BuildOutput(w, options);
                if (o != null) outputs.Add(o);
            }
            result.Roots = outputs;
            result.LayerCount = CountLayers(outputs);
            // Finalize IsBaseCandidate flags.
            foreach (var o in outputs) FinalizeCandidates(o);

            PsdCheck.Progress(options.Progress, 1.0f, "导入完成");
            return result;
        }

        private static int CountLayers(List<PsdLayer> layers)
        {
            int n = 0;
            foreach (var l in layers)
            {
                n++;
                if (l.IsGroup && l.Children != null) n += CountLayers(l.Children);
            }
            return n;
        }

        private static void FinalizeCandidates(PsdLayer l)
        {
            if (l.IsGroup)
            {
                l.IsBaseCandidate = false;
                l.Rgba = null;
                l.Left = l.Top = l.Right = l.Bottom = 0;
                if (l.Children != null) foreach (var c in l.Children) FinalizeCandidates(c);
            }
            else
            {
                l.IsBaseCandidate = l.Rgba != null && l.Right > l.Left && l.Bottom > l.Top;
                if (l.Rgba == null) { l.Left = l.Top = l.Right = l.Bottom = 0; }
            }
        }

        private static WorkLayer BuildWork(RawLayer raw, WorkLayer parent, Ctx ctx)
        {
            var w = new WorkLayer { Raw = raw, Parent = parent };
            if (raw.IsGroup)
            {
                w.IsGroup = true;
                w.Out = new PsdLayer(raw.Name, true)
                {
                    Visible = raw.Visible,
                    Opacity = raw.Opacity,
                    BlendModeKey = string.IsNullOrEmpty(raw.BlendKey) ? "pass" : raw.BlendKey,
                    Clipping = raw.Clipping,
                    LayerId = raw.LayerId,
                    SourceKind = "Group",
                    IsGroup = true,
                };
                foreach (var c in raw.Children) w.Children.Add(BuildWork(c, w, ctx));
            }
            else if (raw.Kind == "Adjustment")
            {
                w.IsAdjustment = true;
            }
            else
            {
                w.Out = new PsdLayer(raw.Name, false)
                {
                    Visible = raw.Visible,
                    Opacity = raw.Opacity,
                    BlendModeKey = string.IsNullOrEmpty(raw.BlendKey) ? "norm" : raw.BlendKey,
                    Clipping = raw.Clipping,
                    Left = raw.Left,
                    Top = raw.Top,
                    Right = raw.Right,
                    Bottom = raw.Bottom,
                    LayerId = raw.LayerId,
                    SourceKind = raw.Kind == "Pixel" ? "Pixel" : raw.Kind,
                    IsBaseCandidate = raw.IsPixelLike,
                };
                w.IsBase = raw.IsBase;
            }
            return w;
        }

        private static WorkLayer FindBase(List<WorkLayer> roots, RawLayer baseRaw)
        {
            if (baseRaw == null) return null;
            foreach (var w in roots)
            {
                var f = FindByRaw(w, baseRaw);
                if (f != null) return f;
            }
            return null;
        }

        private static WorkLayer FindByRaw(WorkLayer w, RawLayer raw)
        {
            if (w.Raw == raw) return w;
            if (w.Children != null)
                foreach (var c in w.Children) { var f = FindByRaw(c, raw); if (f != null) return f; }
            return null;
        }

        private static IEnumerable<WorkLayer> PixelDescendants(WorkLayer w)
        {
            if (w.IsPixelLike && w.Out != null) { yield return w; yield break; }
            if (w.Children != null)
                foreach (var c in w.Children)
                    foreach (var d in PixelDescendants(c)) yield return d;
        }

        private static bool IsNormalOrPass(string key)
        {
            return string.IsNullOrEmpty(key) || key == "norm" || key == "pass";
        }

        // ================================================================== container processing

        private static void ProcessContainer(List<WorkLayer> children, WorkLayer parent, Ctx ctx)
        {
            if (children == null || children.Count == 0) return;
            var processed = new List<WorkLayer>();
            int i = children.Count - 1; // bottom-to-top
            while (i >= 0)
            {
                var item = children[i];
                if (item.IsGroup)
                {
                    ProcessGroup(item, ctx);
                    processed.AddRange(PixelDescendants(item));
                    i--;
                    continue;
                }
                if (item.IsAdjustment)
                {
                    item.Removed = true;
                    if (!item.Raw.Visible)
                    {
                        ctx.Forced(item.Raw.Name, PsdForcedKinds.Adjustment, "调整层处于隐藏状态，未烘焙（无效果）。");
                        ctx.Tick(1, 0.05f, 0.8f);
                        i--;
                        continue;
                    }
                    if (parent != null && parent.IsGroup && parent.Raw.BlendKey == "pass")
                        ctx.Warn("调整层 '" + item.Raw.Name + "' 位于穿透组内：仅烘焙到组内下层（穿透组影响组外下层的语义未实现）。");
                    ApplyUnclippedAdjustment(item, processed, ctx);
                    ctx.Tick(1, 0.05f, 0.8f);
                    i--;
                    continue;
                }
                // pixel-like base of a chain
                var chain = new List<WorkLayer> { item };
                int j = i - 1;
                while (j >= 0 && children[j].Clipping)
                {
                    chain.Add(children[j]);
                    j--;
                }
                ProcessPixelChain(chain, ctx);
                // Unclipped adjustments above apply to every pixel layer produced by this chain
                // (base, kept clipping layers, and descendants of a clipping group). Absorbed
                // clipping layers (Removed) were baked into the base and need no further adjustment.
                foreach (var c in chain)
                {
                    if (c.IsGroup) processed.AddRange(PixelDescendants(c));
                    else if (c.IsPixelLike && c.Out != null && !c.Removed) processed.Add(c);
                }
                ctx.Tick(chain.Count, 0.05f, 0.8f);
                i = j;
            }
        }

        private static void ProcessGroup(WorkLayer g, Ctx ctx)
        {
            ProcessContainer(g.Children, g, ctx);
            var raw = g.Raw;
            var desc = PixelDescendants(g).ToList();

            // Group effects: bake by flattening the group into one pixel child layer (the group node
            // itself is kept, so visibility/name/structure of the group survives). This preserves the
            // appearance (gradient overlay / drop shadow / stroke on a group) at the cost of merging
            // the group's children; it is reported in ForcedRasterizations.
            var fx = PsdEffectsParser.Parse(raw, ctx.GlobalAngle, ctx.Warn);
            bool hasEffects = fx != null && fx.HasAnyEnabled;
            bool hasBaseDesc = false;
            bool hasPixels = false;
            foreach (var p in desc)
            {
                if (p.IsBase) hasBaseDesc = true;
                if (!p.Removed && p.Out != null && p.Out.Rgba != null) hasPixels = true;
            }
            if (hasEffects && !hasBaseDesc && hasPixels)
            {
                FlattenGroupWithEffects(g, desc, fx, ctx);
                return;
            }
            if (hasEffects)
            {
                var names0 = new List<string>();
                foreach (var e in fx.Effects) names0.Add(e.Kind);
                foreach (var u in fx.UnsupportedEnabled) names0.Add(u);
                if (hasBaseDesc)
                {
                    ctx.Warn("组 '" + raw.Name + "' 含底图子层，无法扁平化烘焙组效果 [" + string.Join(", ", names0.ToArray()) + "]，已跳过（可用合成图兜底）。");
                    ctx.Forced(raw.Name, PsdForcedKinds.GroupEffects, "组效果 [" + string.Join(", ", names0.ToArray()) + "] 未烘焙（组内含底图子层）。");
                }
                else
                {
                    ctx.Warn("组 '" + raw.Name + "' 的图层效果 [" + string.Join(", ", names0.ToArray()) + "] 无可见像素可烘焙，已跳过。");
                    ctx.Forced(raw.Name, PsdForcedKinds.GroupEffects, "组效果 [" + string.Join(", ", names0.ToArray()) + "] 未烘焙（组内无可见像素）。");
                }
            }

            // Group mask -> bake into descendants' alpha.
            if (raw.Mask != null && !raw.Mask.Disabled)
            {
                var sampler = MaskSampler.Build(ctx.Doc, raw.Mask, ctx.Warn);
                if (sampler != null)
                {
                    foreach (var p in desc)
                    {
                        if (p.Removed || p.Out == null || p.Out.Rgba == null) continue;
                        MultiplyAlpha(p, sampler);
                    }
                    ctx.Warn("组 '" + raw.Name + "' 的蒙版已烘焙到子层 alpha（近似 PS 组蒙版）。");
                    ctx.Forced(raw.Name, PsdForcedKinds.GroupMask, "组蒙版已下推/烘焙到子层 alpha。");
                }
            }
            // Group opacity -> bake into descendants' alpha, group opacity becomes 255.
            if (g.Out.Opacity != 255)
            {
                int op = g.Out.Opacity;
                foreach (var p in desc)
                {
                    if (p.Removed || p.Out == null || p.Out.Rgba == null) continue;
                    MultiplyAlphaScalar(p, op / 255.0);
                }
                ctx.Warn("组 '" + raw.Name + "' 的不透明度 " + op + " 已烘焙到子层 alpha（组不透明度置为 255）。");
                ctx.Forced(raw.Name, PsdForcedKinds.GroupOpacity, "组不透明度 " + op + " 已下推/烘焙到子层 alpha。");
                g.Out.Opacity = 255;
            }
            // Group blend mode notes.
            string bk = raw.BlendKey;
            if (bk != "pass" && bk != "norm")
            {
                if (g.Out != null) g.Out.BlendModeKey = bk;
                ctx.Warn("组 '" + raw.Name + "' 混合模式为 '" + bk + "'：保留在组属性上，需由主程序按隔离组合成（本模块不扁平化）。");
            }
        }

        private static bool VisibleWithin(WorkLayer w, WorkLayer stopAt)
        {
            for (var p = w; p != null && p != stopAt; p = p.Parent)
                if (p.Raw != null && !p.Raw.Visible) return false;
            return true;
        }

        /// <summary>Flatten a group's visible pixels into one child pixel layer and bake the group's
        /// mask, opacity and layer effects on it. The group node is kept with the single child.</summary>
        private static void FlattenGroupWithEffects(WorkLayer g, List<WorkLayer> desc, PsdEffectsSet fx, Ctx ctx)
        {
            var raw = g.Raw;
            var eligible = new List<WorkLayer>();
            foreach (var p in desc)
            {
                if (p.Removed || p.Out == null || p.Out.Rgba == null) continue;
                if (!VisibleWithin(p, g)) continue;
                eligible.Add(p);
            }
            if (eligible.Count == 0) return;
            // Union bounds of content.
            int uL = int.MaxValue, uT = int.MaxValue, uR = int.MinValue, uB = int.MinValue;
            foreach (var p in eligible)
            {
                uL = Math.Min(uL, p.Out.Left); uT = Math.Min(uT, p.Out.Top);
                uR = Math.Max(uR, p.Out.Right); uB = Math.Max(uB, p.Out.Bottom);
            }
            int w = uR - uL, h = uB - uT;
            if (w <= 0 || h <= 0 || (long)w * h > 80_000_000L)
            {
                ctx.Warn("组 '" + raw.Name + "' 内容过大或为空，无法扁平化烘焙组效果，已跳过。");
                return;
            }
            // Premultiplied float canvas; composite eligible layers bottom-to-top.
            var cR = new float[w * h]; var cG = new float[w * h]; var cB = new float[w * h]; var cA = new float[w * h];
            for (int k = eligible.Count - 1; k >= 0; k--)
                CompositeLayerForFlatten(cR, cG, cB, cA, eligible[k].Out, uL, uT, w, h);
            var rgba = new byte[w * h * 4];
            for (int i = 0, n = w * h; i < n; i++)
            {
                float a = cA[i];
                if (a <= 1e-6f) { rgba[i * 4 + 3] = 0; continue; }
                float inv = 1f / a;
                rgba[i * 4] = PsdCheck.ToByte(cR[i] * inv);
                rgba[i * 4 + 1] = PsdCheck.ToByte(cG[i] * inv);
                rgba[i * 4 + 2] = PsdCheck.ToByte(cB[i] * inv);
                rgba[i * 4 + 3] = PsdCheck.ToByte(a);
            }
            int l = uL, t = uT, r = uR, b = uB;
            // Group mask & opacity.
            if (raw.Mask != null && !raw.Mask.Disabled)
            {
                var sampler = MaskSampler.Build(ctx.Doc, raw.Mask, ctx.Warn);
                if (sampler != null)
                {
                    for (int y = 0; y < h; y++)
                        for (int x = 0; x < w; x++)
                        {
                            int i = (y * w + x) * 4 + 3;
                            if (rgba[i] == 0) continue;
                            float cov = sampler.At(l + x, t + y);
                            if (cov < 0.999f) rgba[i] = PsdCheck.ToByte((rgba[i] / 255.0) * cov);
                        }
                    ctx.Forced(raw.Name, PsdForcedKinds.GroupMask, "组蒙版已烘焙到扁平化后的像素层 alpha。");
                }
            }
            if (g.Out.Opacity != 255)
            {
                int op = g.Out.Opacity;
                for (int i = 3; i < rgba.Length; i += 4) rgba[i] = PsdCheck.ToByte((rgba[i] / 255.0) * (op / 255.0));
                ctx.Forced(raw.Name, PsdForcedKinds.GroupOpacity, "组不透明度 " + op + " 已烘焙到扁平化后的像素层 alpha。");
                g.Out.Opacity = 255;
            }
            // Effects (supported ones baked; unsupported reported).
            var names = new List<string>();
            foreach (var e in fx.Effects) names.Add(e.Kind);
            foreach (var u in fx.UnsupportedEnabled) names.Add(u);
            foreach (var u in fx.UnsupportedEnabled)
            {
                ctx.Forced(raw.Name, PsdForcedKinds.UnsupportedEffect, "组效果 " + u + " 不受支持，已跳过（可用合成图兜底）。");
                ctx.Warn("组 '" + raw.Name + "' 的启用效果 " + u + " 不受支持，已跳过。");
            }
            if (fx.Effects.Count > 0)
            {
                if (ctx.Options.BakeLayerEffects)
                {
                    try { PsdEffectsRenderer.Apply(fx, ref rgba, ref l, ref t, ref r, ref b, ctx.Warn); }
                    catch (Exception e) { ctx.Warn("组 '" + raw.Name + "' 的效果烘焙失败: " + e.Message); }
                }
                else ctx.Warn("组 '" + raw.Name + "' 的效果未烘焙（BakeLayerEffects=false）。");
            }
            // Replace children with the flattened pixel layer; old children are removed from output.
            foreach (var p in desc) p.Removed = true;
            var fl = new WorkLayer { Raw = raw, Parent = g, IsGroup = false, IsAdjustment = false };
            fl.Out = new PsdLayer(raw.Name + " (组效果烘焙)", false)
            {
                Visible = true,
                Opacity = 255,
                BlendModeKey = "norm",
                Clipping = false,
                Left = l, Top = t, Right = r, Bottom = b,
                Rgba = rgba,
                Rasterized = true,
                RasterizationReason = "组效果已烘焙（组扁平化）: " + string.Join(", ", names.ToArray()),
                IsBaseCandidate = true,
                SourceKind = "Pixel",
                LayerId = raw.LayerId,
            };
            g.Children.Clear();
            g.Children.Add(fl);
            ctx.Forced(raw.Name, PsdForcedKinds.GroupEffects, "组效果 [" + string.Join(", ", names.ToArray()) + "] 已通过扁平化烘焙（" + eligible.Count + " 个子层合并为 1 个像素层）。");
            ctx.Warn("组 '" + raw.Name + "' 含图层效果 [" + string.Join(", ", names.ToArray()) + "]，已扁平化烘焙为单个像素子层（原 " + eligible.Count + " 个子层合并）。");
        }

        private static void CompositeLayerForFlatten(float[] cR, float[] cG, float[] cB, float[] cA, PsdLayer l, int uL, int uT, int w, int h)
        {
            if (l == null || l.Rgba == null) return;
            int lw = l.Right - l.Left, lh = l.Bottom - l.Top;
            if (lw <= 0 || lh <= 0 || l.Rgba.Length != lw * lh * 4) return;
            float op = l.Opacity / 255f;
            if (op <= 0f) return;
            string key = l.BlendModeKey;
            bool normal = IsNormalOrPass(key);
            var src = l.Rgba;
            for (int y = 0; y < lh; y++)
            {
                int cy = l.Top + y - uT;
                if (cy < 0 || cy >= h) continue;
                int dy = l.Left - uL;
                for (int x = 0; x < lw; x++)
                {
                    int cx = dy + x;
                    if (cx < 0 || cx >= w) continue;
                    int si = (y * lw + x) * 4;
                    float sa = (src[si + 3] / 255f) * op;
                    if (sa <= 0f) continue;
                    float sr = src[si] / 255f, sg = src[si + 1] / 255f, sb = src[si + 2] / 255f;
                    int di = cy * w + cx;
                    float da = cA[di];
                    float dr = da > 1e-6f ? cR[di] / da : 0f;
                    float dg = da > 1e-6f ? cG[di] / da : 0f;
                    float db = da > 1e-6f ? cB[di] / da : 0f;
                    double br, bg, bb;
                    if (normal || da <= 1e-6f) { br = sr; bg = sg; bb = sb; }
                    else PsdBlend.BlendRgb(dr, dg, db, sr, sg, sb, key, out br, out bg, out bb);
                    float oa = sa + da * (1f - sa);
                    cR[di] = (float)(sa * (1.0 - da) * sr + sa * da * br + (1.0 - sa) * cR[di]);
                    cG[di] = (float)(sa * (1.0 - da) * sg + sa * da * bg + (1.0 - sa) * cG[di]);
                    cB[di] = (float)(sa * (1.0 - da) * sb + sa * da * bb + (1.0 - sa) * cB[di]);
                    cA[di] = oa;
                }
            }
        }

        private static void ApplyUnclippedAdjustment(WorkLayer adj, List<WorkLayer> targets, Ctx ctx)
        {
            var op = GetAdjustmentOp(adj, ctx);
            if (op == null) { adj.Removed = true; return; }
            string label = PsdAdjustments.LabelForKey(adj.Raw.AdjustmentKey);
            if (op.IsNoOp)
            {
                ctx.Forced(adj.Raw.Name, PsdForcedKinds.Adjustment, "调整层 " + label + " 为恒等/无变化，已忽略。");
                adj.Removed = true;
                return;
            }
            var mask = GetAdjustmentMask(adj, ctx);
            double opacity = adj.Raw.Opacity / 255.0;
            string blend = adj.Raw.BlendKey;
            int applied = 0;
            foreach (var t in targets)
            {
                if (t.Removed || t.Out == null || t.Out.Rgba == null) continue;
                ApplyAdjustmentToLayer(t, op, mask, opacity, blend, ctx);
                ctx.Mark(t.Out, "烘焙调整层 '" + adj.Raw.Name + "' (" + label + ")");
                applied++;
            }
            ctx.Forced(adj.Raw.Name, PsdForcedKinds.Adjustment, "调整层 " + label + " 已烘焙到下方 " + applied + " 个图层。");
            adj.Removed = true;
        }

        private static MaskSampler GetAdjustmentMask(WorkLayer adj, Ctx ctx)
        {
            if (adj.Raw.Mask == null || adj.Raw.Mask.Disabled) return null;
            MaskSampler s;
            if (!ctx.Samplers.TryGetValue(adj, out s))
            {
                s = MaskSampler.Build(ctx.Doc, adj.Raw.Mask, ctx.Warn);
                ctx.Samplers[adj] = s;
            }
            return s;
        }

        private static PsdAdjustmentOp GetAdjustmentOp(WorkLayer adj, Ctx ctx)
        {
            PsdAdjustmentOp op;
            if (ctx.ParsedAdjustments.TryGetValue(adj, out op)) return op;
            op = PsdAdjustments.Parse(adj.Raw.AdjustmentKey, adj.Raw.Block(adj.Raw.AdjustmentKey), adj.Raw, ctx.Warn);
            ctx.ParsedAdjustments[adj] = op;
            return op;
        }

        // ================================================================== pixel chains

        private static void ProcessPixelChain(List<WorkLayer> chain, Ctx ctx)
        {
            var baseW = chain[0];
            var clips = new List<WorkLayer>();
            for (int k = 1; k < chain.Count; k++) clips.Add(chain[k]);

            if (baseW.IsGroup)
            {
                ProcessGroupChain(baseW, clips, ctx);
                return;
            }
            if (baseW.IsAdjustment)
            {
                ctx.Warn("剪贴链的基底 '" + baseW.Raw.Name + "' 是调整层（异常结构）：按非剪贴顺序处理。");
                ProcessChainFallback(chain, ctx, 0);
                return;
            }
            if (baseW.Out != null && baseW.Out.Clipping)
            {
                // A clipping layer that has no non-clipping base below it.
                ctx.Warn("剪贴层 '" + baseW.Raw.Name + "' 没有可依附的基底，已作为普通图层处理（Clipping=false）。");
                baseW.Out.Clipping = false;
            }

            // PS order: clip layers (adjustments / clipped pixels) act on the base's colour, then the
            // base's own layer effects (overlays, stroke, shadows/glows) are applied. Defer the base
            // effects until the clip chain has been processed.
            bool needBaseEffects = HasEnabledEffects(baseW.Raw, ctx);
            BuildPaint(baseW, ctx, !needBaseEffects);
            var baseLayer = baseW.Out;
            if (baseLayer == null || baseLayer.Rgba == null)
            {
                // Empty base: just process the clip items as independent layers.
                ProcessChainFallback(chain, ctx, 1);
                return;
            }

            bool chainHasPixelClips = false;
            for (int k = 1; k < chain.Count; k++)
                if (chain[k].IsGroup || !chain[k].IsAdjustment) { chainHasPixelClips = true; break; }
            // Absorb clipped pixel content into the base when the base's own attributes would not
            // survive keeping the clip layers separate: non-default opacity/blend, or base effects
            // (the base overlay/shadow must cover the clipped content too, as in PS).
            bool absorb = clips.Count > 0 && (baseLayer.Opacity != 255 || !IsNormalOrPass(baseLayer.BlendModeKey) || (needBaseEffects && chainHasPixelClips));
            var clipPixels = new List<WorkLayer>();
            var adjNames = new List<string>();
            var adjTargets = new HashSet<string>();

            for (int k = 1; k < chain.Count; k++)
            {
                var c = chain[k];
                if (c.IsGroup)
                {
                    ProcessGroup(c, ctx);
                    // Crop all descendant pixels by the base alpha; keep group structure.
                    var desc = PixelDescendants(c).ToList();
                    if (absorb)
                    {
                        foreach (var p in desc)
                        {
                            if (p.Removed || p.Out == null || p.Out.Rgba == null) continue;
                            BakeClipIntoBase(baseLayer, p, ctx);
                            p.Removed = true;
                        }
                        ctx.Forced(c.Raw.Name, PsdForcedKinds.Clipping, "剪贴组（基底不透明度/混合非默认）已烘焙进基底 '" + baseLayer.Name + "'。");
                    }
                    else
                    {
                        foreach (var p in desc)
                        {
                            if (p.Removed || p.Out == null || p.Out.Rgba == null) continue;
                            CropAlphaByBase(p, baseLayer);
                            p.Out.ClippingAlphaApplied = true;
                            clipPixels.Add(p);
                        }
                        if (c.Out != null) { c.Out.Clipping = true; c.Out.ClippingAlphaApplied = true; }
                        ctx.Forced(c.Raw.Name, PsdForcedKinds.Clipping, "剪贴组：子层 alpha 按基底 '" + baseLayer.Name + "' 的 alpha 裁剪。");
                        ctx.Warn("剪贴组 '" + c.Raw.Name + "' 的 alpha 由子层分别裁剪（近似 PS 组剪贴）。");
                    }
                    continue;
                }
                if (c.IsAdjustment)
                {
                    c.Removed = true;
                    if (!c.Raw.Visible) { ctx.Forced(c.Raw.Name, PsdForcedKinds.Adjustment, "剪贴调整层处于隐藏状态，未烘焙。"); continue; }
                    var op = GetAdjustmentOp(c, ctx);
                    if (op == null) continue;
                    if (op.IsNoOp) { ctx.Forced(c.Raw.Name, PsdForcedKinds.Adjustment, "剪贴调整层 " + PsdAdjustments.LabelForKey(c.Raw.AdjustmentKey) + " 为恒等/无变化，已忽略。"); continue; }
                    var mask = GetAdjustmentMask(c, ctx);
                    double opacity = c.Raw.Opacity / 255.0;
                    string blend = c.Raw.BlendKey;
                    string label = PsdAdjustments.LabelForKey(c.Raw.AdjustmentKey);
                    ApplyAdjustmentToLayer(baseW, op, mask, opacity, blend, ctx);
                    ctx.Mark(baseLayer, "烘焙剪贴调整层 '" + c.Raw.Name + "' (" + label + ")");
                    foreach (var cp in clipPixels)
                    {
                        if (cp.Removed || cp.Out == null || cp.Out.Rgba == null) continue;
                        ApplyAdjustmentToLayer(cp, op, mask, opacity, blend, ctx);
                        ctx.Mark(cp.Out, "烘焙剪贴调整层 '" + c.Raw.Name + "' (" + label + ")");
                    }
                    adjNames.Add(c.Raw.Name + " (" + label + ")");
                    ctx.Forced(c.Raw.Name, PsdForcedKinds.Adjustment, "剪贴调整层 " + label + " 已烘焙到基底 '" + baseLayer.Name + "'" + (clipPixels.Count > 0 ? " 及 " + clipPixels.Count + " 个剪贴像素层" : "") + "。");
                    continue;
                }
                // pixel-like / fill clip layer
                BuildPaint(c, ctx);
                var cl = c.Out;
                if (cl == null || cl.Rgba == null)
                {
                    c.Removed = true;
                    continue;
                }
                if (absorb)
                {
                    BakeClipIntoBase(baseLayer, c, ctx);
                    c.Removed = true;
                    clipPixels.Add(c);
                    ctx.Forced(c.Raw.Name, PsdForcedKinds.Clipping, "剪贴像素层已烘焙到基底 '" + baseLayer.Name + "'（基底不透明度/混合/效果非默认）。");
                }
                else
                {
                    CropAlphaByBase(c, baseLayer);
                    cl.Clipping = true;
                    cl.ClippingAlphaApplied = true;
                    clipPixels.Add(c);
                    ctx.Forced(c.Raw.Name, PsdForcedKinds.Clipping, "像素剪贴层 alpha 按基底 '" + baseLayer.Name + "' 的 alpha 裁剪（保留为剪贴层；合成时无需再次裁剪）。");
                }
            }
            // Base layer effects are applied after the clip chain (mask, overlays, stroke, shadows...).
            if (needBaseEffects && !baseW.Removed && baseW.Out != null && baseW.Out.Rgba != null)
                ApplyDeferredEffects(baseW, ctx);
        }

        private static bool HasEnabledEffects(RawLayer raw, Ctx ctx)
        {
            var fx = PsdEffectsParser.Parse(raw, ctx.GlobalAngle, ctx.Warn);
            return fx != null && fx.HasAnyEnabled;
        }

        /// <summary>Apply a layer's effects in place on its current baked pixels/bounds (used for the
        /// base of a clipping chain, after the clipped adjustments/pixels have been baked).</summary>
        private static void ApplyDeferredEffects(WorkLayer wl, Ctx ctx)
        {
            var o = wl.Out;
            if (o == null || o.Rgba == null) return;
            int l = o.Left, t = o.Top, r = o.Right, b = o.Bottom;
            byte[] rgba = o.Rgba;
            ApplyLayerEffects(wl, ref rgba, ref l, ref t, ref r, ref b, ctx);
            o.Rgba = rgba;
            o.Left = l; o.Top = t; o.Right = r; o.Bottom = b;
        }

        private static void ProcessGroupChain(WorkLayer groupW, List<WorkLayer> clips, Ctx ctx)
        {
            ProcessGroup(groupW, ctx);
            var groupDesc = PixelDescendants(groupW).ToList();
            if (groupDesc.Count == 0 || clips.Count == 0)
            {
                if (clips.Count > 0) ctx.Warn("剪贴组基底 '" + groupW.Raw.Name + "' 为空：剪贴层按普通图层处理。");
                ProcessChainFallback(clips, ctx, 0);
                return;
            }
            float[] groupAlpha = FlattenGroupAlphaCanvas(groupW, ctx.W, ctx.H);
            var clipPixels = new List<WorkLayer>();
            for (int k = 0; k < clips.Count; k++)
            {
                var c = clips[k];
                if (c.IsAdjustment)
                {
                    c.Removed = true;
                    if (!c.Raw.Visible) { ctx.Forced(c.Raw.Name, PsdForcedKinds.Adjustment, "剪贴调整层处于隐藏状态，未烘焙。"); continue; }
                    var op = GetAdjustmentOp(c, ctx);
                    if (op == null) continue;
                    if (op.IsNoOp) { ctx.Forced(c.Raw.Name, PsdForcedKinds.Adjustment, "剪贴调整层为恒等/无变化，已忽略。"); continue; }
                    var mask = GetAdjustmentMask(c, ctx);
                    string label = PsdAdjustments.LabelForKey(c.Raw.AdjustmentKey);
                    int applied = 0;
                    foreach (var p in groupDesc)
                    {
                        if (p.Removed || p.Out == null || p.Out.Rgba == null) continue;
                        ApplyAdjustmentToLayer(p, op, mask, c.Raw.Opacity / 255.0, c.Raw.BlendKey, ctx);
                        ctx.Mark(p.Out, "烘焙剪贴调整层 '" + c.Raw.Name + "' (" + label + ")");
                        applied++;
                    }
                    foreach (var cp in clipPixels)
                    {
                        if (cp.Removed || cp.Out == null || cp.Out.Rgba == null) continue;
                        ApplyAdjustmentToLayer(cp, op, mask, c.Raw.Opacity / 255.0, c.Raw.BlendKey, ctx);
                        ctx.Mark(cp.Out, "烘焙剪贴调整层 '" + c.Raw.Name + "' (" + label + ")");
                    }
                    ctx.Forced(c.Raw.Name, PsdForcedKinds.Adjustment, "剪贴调整层 " + label + " 已烘焙到组 '" + groupW.Raw.Name + "' 的 " + applied + " 个子层。");
                    continue;
                }
                if (c.IsGroup)
                {
                    ProcessGroup(c, ctx);
                    foreach (var p in PixelDescendants(c).ToList())
                    {
                        if (p.Removed || p.Out == null || p.Out.Rgba == null) continue;
                        CropAlphaByCanvas(p, groupAlpha, ctx.W, ctx.H);
                        p.Out.ClippingAlphaApplied = true;
                        clipPixels.Add(p);
                    }
                    if (c.Out != null) { c.Out.Clipping = true; c.Out.ClippingAlphaApplied = true; }
                    ctx.Forced(c.Raw.Name, PsdForcedKinds.GroupClip, "剪贴组 alpha 按基底组 '" + groupW.Raw.Name + "' 的 alpha 裁剪。");
                    continue;
                }
                BuildPaint(c, ctx);
                if (c.Out == null || c.Out.Rgba == null) { c.Removed = true; continue; }
                CropAlphaByCanvas(c, groupAlpha, ctx.W, ctx.H);
                c.Out.Clipping = true;
                c.Out.ClippingAlphaApplied = true;
                clipPixels.Add(c);
                ctx.Forced(c.Raw.Name, PsdForcedKinds.Clipping, "像素剪贴层 alpha 按基底组 '" + groupW.Raw.Name + "' 的 alpha 裁剪。");
            }
        }

        private static void ProcessChainFallback(List<WorkLayer> chain, Ctx ctx, int startIndex)
        {
            for (int ci = startIndex; ci < chain.Count; ci++)
            {
                var c = chain[ci];
                if (c.IsGroup) { ProcessGroup(c, ctx); continue; }
                if (c.IsAdjustment)
                {
                    c.Removed = true;
                    if (!c.Raw.Visible) continue;
                    var op = GetAdjustmentOp(c, ctx);
                    if (op == null || op.IsNoOp) continue;
                    // Applies to the base / earlier items of this chain (which may have been processed).
                    var targets = new List<WorkLayer>();
                    foreach (var p in chain)
                    {
                        if (p == c) break;
                        if (p.IsPixelLike && p.Out != null && !p.Removed) targets.Add(p);
                    }
                    var mask = GetAdjustmentMask(c, ctx);
                    string label = PsdAdjustments.LabelForKey(c.Raw.AdjustmentKey);
                    foreach (var t in targets)
                    {
                        ApplyAdjustmentToLayer(t, op, mask, c.Raw.Opacity / 255.0, c.Raw.BlendKey, ctx);
                        ctx.Mark(t.Out, "烘焙剪贴调整层 '" + c.Raw.Name + "' (" + label + ")");
                    }
                    ctx.Forced(c.Raw.Name, PsdForcedKinds.Adjustment, "剪贴调整层 " + label + " 已烘焙到链内下层 " + targets.Count + " 个图层。");
                    continue;
                }
                BuildPaint(c, ctx);
                c.Out.Clipping = false;
            }
        }

        // ================================================================== painting

        private static bool HasCachedPixelChannels(RawLayer raw)
        {
            foreach (var ch in raw.Channels)
                if ((ch.Id == -1 || ch.Id == 0 || ch.Id == 1 || ch.Id == 2) && ch.Length > 2) return true;
            return false;
        }

        private static void BuildPaint(WorkLayer wl, Ctx ctx, bool applyEffects = true)
        {
            var raw = wl.Raw;
            var o = wl.Out;
            string kind = raw.Kind;
            // Fill layers and shape layers with a SoCo/GdFl fill definition are generated from the
            // fill descriptor (their cached pixel RGB may be black/irrelevant; the shape coverage
            // comes from the layer mask or, when absent, from the cached alpha channel).
            if (kind == "Fill" || (kind == "Shape" && raw.FillKey != null))
            {
                BuildFillPaint(wl, ctx, applyEffects);
                return;
            }

            int l = raw.Left, t = raw.Top, r = raw.Right, b = raw.Bottom;
            int w = r - l, h = b - t;
            byte[] rgba = null;
            if (w > 0 && h > 0)
            {
                rgba = DecodeLayerPixels(raw, ctx);
            }
            if (rgba == null)
            {
                o.Rgba = null;
                o.Left = o.Top = o.Right = o.Bottom = 0;
                if (kind == "Type")
                {
                    wl.Removed = true;
                    ctx.Forced(raw.Name, PsdForcedKinds.EmptyLayer, "空文本层无缓存像素，已跳过。");
                }
                else if (kind == "Shape" && raw.FillKey == null)
                {
                    ctx.Forced(raw.Name, PsdForcedKinds.EmptyLayer, "形状层无缓存像素且无填充定义，保留为空层。");
                }
                else if (kind == "SmartObject")
                {
                    ctx.Forced(raw.Name, PsdForcedKinds.EmptyLayer, "智能对象层无缓存像素，保留为空层。");
                }
                return;
            }
            // Notes for cached-pixel layer kinds.
            if (kind == "Type")
            {
                ctx.Forced(raw.Name, PsdForcedKinds.Type, "文字层从缓存像素栅格化（不重绘文字）。");
                ctx.Mark(o, "文字层从缓存像素栅格化");
            }
            else if (kind == "SmartObject")
            {
                ctx.Forced(raw.Name, PsdForcedKinds.SmartObject, "智能对象层从缓存像素栅格化（不重绘内容）。");
                ctx.Mark(o, "智能对象从缓存像素栅格化");
            }
            else if (kind == "Shape")
            {
                ctx.Forced(raw.Name, PsdForcedKinds.Shape, "形状层从缓存像素栅格化。");
                ctx.Mark(o, "形状层从缓存像素栅格化");
            }

            // Layer mask -> alpha (pixel layers).
            var maskSampler = GetLayerMask(raw, ctx);
            if (maskSampler != null)
            {
                ApplyMaskToPixels(rgba, l, t, w, h, maskSampler);
                ctx.Forced(raw.Name, PsdForcedKinds.Mask, "图层蒙版已烘焙到 alpha。");
                ctx.Mark(o, "蒙版烘焙到 alpha");
            }

            // Layer effects (deferred for the base of a clipping chain: PS applies clipped
            // adjustments to the base colour before the base's own layer effects).
            if (applyEffects) ApplyLayerEffects(wl, ref rgba, ref l, ref t, ref r, ref b, ctx);

            o.Rgba = rgba;
            o.Left = l; o.Top = t; o.Right = r; o.Bottom = b;
        }

        private static MaskSampler GetLayerMask(RawLayer raw, Ctx ctx)
        {
            if (raw.Mask == null || raw.Mask.Disabled) return null;
            MaskSampler s;
            if (!ctx.MaskSamplers.TryGetValue(raw, out s))
            {
                s = MaskSampler.Build(ctx.Doc, raw.Mask, ctx.Warn);
                ctx.MaskSamplers[raw] = s;
            }
            return s;
        }

        private static void BuildFillPaint(WorkLayer wl, Ctx ctx, bool applyEffects = true)
        {
            var raw = wl.Raw;
            var o = wl.Out;
            string fillKey = raw.FillKey;
            if (fillKey == "PtFl" || fillKey == null)
            {
                o.Rgba = null;
                o.Left = o.Top = o.Right = o.Bottom = 0;
                ctx.Forced(raw.Name, PsdForcedKinds.Fill, "图案填充 (PtFl) 暂不支持，保留为空层。");
                ctx.Warn("填充层 '" + raw.Name + "' 使用图案填充 (PtFl)，暂不支持。");
                return;
            }
            MaskSampler sampler = GetLayerMask(raw, ctx);
            bool maskActive = raw.Mask != null && !raw.Mask.Disabled;
            int ml = raw.Mask != null && maskActive ? raw.Mask.Left : 0;
            int mt = raw.Mask != null && maskActive ? raw.Mask.Top : 0;
            int mr = raw.Mask != null && maskActive ? raw.Mask.Right : 0;
            int mb = raw.Mask != null && maskActive ? raw.Mask.Bottom : 0;
            bool maskHasArea = maskActive && mr > ml && mb > mt;
            // Shape layers without a mask channel: use the cached alpha channel as shape coverage.
            byte[] cachedAlpha = null;
            if (!maskActive && raw.Kind == "Shape" && raw.Width > 0 && raw.Height > 0)
            {
                cachedAlpha = DecodeCachedAlpha(raw, ctx);
            }
            // Fill geometry: mask bbox (if a real mask area exists and background hides outside),
            // cached shape bounds, else canvas.
            int l, t, r, b;
            if (maskActive && maskHasArea && (raw.Mask.Background == 0 || sampler == null))
            {
                l = ml; t = mt; r = mr; b = mb;
            }
            else if (cachedAlpha != null)
            {
                l = raw.Left; t = raw.Top; r = raw.Right; b = raw.Bottom;
                if (l < 0) l = 0; if (t < 0) t = 0; if (r > ctx.W) r = ctx.W; if (b > ctx.H) b = ctx.H;
                if (r <= l || b <= t) { l = 0; t = 0; r = ctx.W; b = ctx.H; }
            }
            else
            {
                l = 0; t = 0; r = ctx.W; b = ctx.H;
            }
            // Fill layers are canvas-bound.
            if (l < 0) l = 0; if (t < 0) t = 0; if (r > ctx.W) r = ctx.W; if (b > ctx.H) b = ctx.H;
            if (r <= l || b <= t) { l = 0; t = 0; r = ctx.W; b = ctx.H; }
            int w = r - l, h = b - t;
            int caL = raw.Left, caT = raw.Top, caW = raw.Width, caH = raw.Height;
            Func<int, int, float> covAt = (cx, cy) =>
            {
                if (sampler != null && maskActive) return sampler.At(cx, cy);
                if (cachedAlpha != null)
                {
                    int ax = cx - caL, ay = cy - caT;
                    if (ax < 0 || ay < 0 || ax >= caW || ay >= caH) return 0f;
                    return cachedAlpha[(ay * caW + ax) * 1] / 255f;
                }
                return 1f;
            };

            string label = fillKey == "SoCo" ? "纯色填充 (SoCo)" : "渐变填充 (GdFl)";
            byte[] rgba = new byte[w * h * 4];
            if (fillKey == "SoCo")
            {
                byte[] block = raw.Block("SoCo");
                if (block == null) { o.Rgba = null; ctx.Forced(raw.Name, PsdForcedKinds.Fill, "纯色填充缺少 SoCo 数据，保留为空层。"); return; }
                var desc = PsdDescriptorParser.ParseBlock(block);
                var color = PsdColorUtil.ReadColor(desc != null ? desc.GetDesc("Clr ") : null);
                byte cr = PsdCheck.ToByte(color[0]), cg = PsdCheck.ToByte(color[1]), cb = PsdCheck.ToByte(color[2]);
                for (int y = 0; y < h; y++)
                {
                    int cy = t + y;
                    for (int x = 0; x < w; x++)
                    {
                        int i = (y * w + x) * 4;
                        float cov = covAt(l + x, cy);
                        if (cov <= 0) continue;
                        rgba[i] = cr; rgba[i + 1] = cg; rgba[i + 2] = cb;
                        rgba[i + 3] = PsdCheck.ToByte(cov);
                    }
                }
            }
            else // GdFl
            {
                byte[] block = raw.Block("GdFl");
                if (block == null) { o.Rgba = null; ctx.Forced(raw.Name, PsdForcedKinds.Fill, "渐变填充缺少 GdFl 数据，保留为空层。"); return; }
                PsdDescriptor desc;
                try { desc = PsdDescriptorParser.ParseBlock(block); }
                catch (Exception e) { o.Rgba = null; ctx.Warn("解析渐变填充 GdFl 失败: " + e.Message); ctx.Forced(raw.Name, PsdForcedKinds.Fill, "渐变填充解析失败，保留为空层。"); return; }
                var grad = PsdEffectsParser.ParseGradient(desc.GetDesc("Grad"));
                if (grad == null) { o.Rgba = null; ctx.Forced(raw.Name, PsdForcedKinds.Fill, "渐变填充缺少渐变色标，保留为空层。"); return; }
                grad.Angle = desc.GetDouble("Angl", 0);
                grad.Type = desc.GetEnum("Type", "Lnr ") ?? "Lnr ";
                grad.Reverse = desc.GetBool("Rvrs", false);
                grad.Scale = desc.GetDouble("Scl ", 100);
                var ofst = desc.GetDesc("Ofst");
                if (ofst != null) { grad.OffsetX = ofst.GetDouble("Hrzn", 0); grad.OffsetY = ofst.GetDouble("Vrtc", 0); }
                // Gradient maps to the fill box (layer bounds = mask bbox or canvas).
                for (int y = 0; y < h; y++)
                {
                    int cy = t + y;
                    for (int x = 0; x < w; x++)
                    {
                        int i = (y * w + x) * 4;
                        double gr, gg, gb, ga;
                        PsdEffectsRenderer.EvaluateGradient(grad, l + x, cy, l, t, r, b, out gr, out gg, out gb, out ga);
                        float cov = covAt(l + x, cy);
                        double alpha = ga * cov;
                        if (alpha <= 0) continue;
                        rgba[i] = PsdCheck.ToByte(gr); rgba[i + 1] = PsdCheck.ToByte(gg); rgba[i + 2] = PsdCheck.ToByte(gb);
                        rgba[i + 3] = PsdCheck.ToByte(alpha);
                    }
                }
            }
            ctx.Forced(raw.Name, PsdForcedKinds.Fill, label + " 已烘焙为像素层（含蒙版形状）。");
            ctx.Mark(o, label + " 已烘焙");
            int fl = l, ft = t, fr = r, fb = b;
            if (applyEffects) ApplyLayerEffects(wl, ref rgba, ref fl, ref ft, ref fr, ref fb, ctx);
            o.Rgba = rgba;
            o.Left = fl; o.Top = ft; o.Right = fr; o.Bottom = fb;
        }

        /// <summary>Decode only the cached alpha channel of a shape layer (used as shape coverage when
        /// the layer has no raster mask channel). Returns null when there is no usable alpha data.</summary>
        private static byte[] DecodeCachedAlpha(RawLayer raw, Ctx ctx)
        {
            int w = raw.Width, h = raw.Height;
            if (w <= 0 || h <= 0) return null;
            RawChannel cA = null;
            foreach (var ch in raw.Channels)
            {
                if (ch.Id == -1) { cA = ch; break; }
            }
            if (cA == null && ctx.Doc.ColorMode == 1)
            {
                foreach (var ch in raw.Channels) if (ch.Id == 1) { cA = ch; break; }
            }
            if (cA == null || cA.Length <= 2 || cA.DataOffset < 0) return null;
            try
            {
                return RasterizerUtil.DecodeRawChannel(ctx.Doc.Data, cA.DataOffset, cA.Length, w, h, ctx.Doc.LayerDataDepth);
            }
            catch { return null; }
        }

        private static byte[] DecodeLayerPixels(RawLayer raw, Ctx ctx)
        {
            int l = raw.Left, t = raw.Top, r = raw.Right, b = raw.Bottom;
            int w = r - l, h = b - t;
            if (w <= 0 || h <= 0) return null;
            if ((long)w * h > 100_000_000L) throw new PsdException("Layer '" + raw.Name + "' is too large (" + w + "x" + h + ").");
            RawChannel cR = null, cG = null, cB = null, cA = null;
            bool grayMode = ctx.Doc.ColorMode == 1;
            foreach (var ch in raw.Channels)
            {
                if (ch.Id == 0) cR = ch;
                else if (ch.Id == 1) cG = ch;
                else if (ch.Id == 2) cB = ch;
                else if (ch.Id == -1) cA = ch;
            }
            if (grayMode)
            {
                cB = cR; cG = cR;
                if (cA == null)
                {
                    foreach (var ch in raw.Channels) if (ch.Id == 1) { cA = ch; break; }
                }
            }
            else if (cA == null)
            {
                foreach (var ch in raw.Channels) if (ch.Id == 3) { cA = ch; break; } // rare: extra channel
            }
            if (cR == null && cG == null && cB == null && cA == null) return null;
            byte[] rp = DecodeChannelSafe(raw, cR, w, h, ctx, "R");
            byte[] gp = DecodeChannelSafe(raw, cG, w, h, ctx, "G");
            byte[] bp = DecodeChannelSafe(raw, cB, w, h, ctx, "B");
            byte[] ap = DecodeChannelSafe(raw, cA, w, h, ctx, "A");
            if (rp == null && gp == null && bp == null && ap == null) return null;
            var rgba = new byte[w * h * 4];
            for (int i = 0, n = w * h; i < n; i++)
            {
                rgba[i * 4] = rp != null ? rp[i] : (byte)0;
                rgba[i * 4 + 1] = gp != null ? gp[i] : (byte)0;
                rgba[i * 4 + 2] = bp != null ? bp[i] : (byte)0;
                rgba[i * 4 + 3] = ap != null ? ap[i] : (byte)255;
            }
            return rgba;
        }

        private static byte[] DecodeChannelSafe(RawLayer raw, RawChannel ch, int w, int h, Ctx ctx, string which)
        {
            if (ch == null) return null;
            if (ch.DataOffset < 0 || ch.Length < 2) return null;
            try
            {
                return RasterizerUtil.DecodeRawChannel(ctx.Doc.Data, ch.DataOffset, ch.Length, w, h, ctx.Doc.LayerDataDepth);
            }
            catch (Exception e)
            {
                ctx.Warn("图层 '" + raw.Name + "' 的 " + which + " 通道解码失败: " + e.Message);
                return null;
            }
        }

        private static void ApplyMaskToPixels(byte[] rgba, int l, int t, int w, int h, MaskSampler sampler)
        {
            for (int y = 0; y < h; y++)
            {
                int cy = t + y;
                int row = y * w;
                for (int x = 0; x < w; x++)
                {
                    int i = (row + x) * 4 + 3;
                    byte a = rgba[i];
                    if (a == 0) continue;
                    float cov = sampler.At(l + x, cy);
                    if (cov >= 0.999f) continue;
                    rgba[i] = PsdCheck.ToByte((a / 255.0) * cov);
                }
            }
        }

        private static void ApplyLayerEffects(WorkLayer wl, ref byte[] rgba, ref int l, ref int t, ref int r, ref int b, Ctx ctx)
        {
            var raw = wl.Raw;
            var o = wl.Out;
            var fx = PsdEffectsParser.Parse(raw, ctx.GlobalAngle, ctx.Warn);
            if (fx == null || !fx.HasAnyEnabled) return;
            foreach (var u in fx.UnsupportedEnabled)
            {
                ctx.Forced(raw.Name, PsdForcedKinds.UnsupportedEffect, "效果 " + u + " 不受支持，已跳过（可用合成图兜底）。");
                ctx.Warn("图层 '" + raw.Name + "' 的启用效果 " + u + " 不受支持，已跳过（可改用合成图兜底）。");
                ctx.Mark(o, "不支持效果 " + u + " 已跳过");
            }
            if (fx.Effects.Count > 0)
            {
                var names = new List<string>();
                foreach (var e in fx.Effects) names.Add(e.Kind);
                if (ctx.Options.BakeLayerEffects)
                {
                    try
                    {
                        PsdEffectsRenderer.Apply(fx, ref rgba, ref l, ref t, ref r, ref b, ctx.Warn);
                        ctx.Forced(raw.Name, PsdForcedKinds.LayerEffects, "图层效果已烘焙: " + string.Join(", ", names.ToArray()));
                        ctx.Mark(o, "图层效果烘焙: " + string.Join(", ", names.ToArray()));
                    }
                    catch (Exception e)
                    {
                        ctx.Warn("图层 '" + raw.Name + "' 的效果烘焙失败: " + e.Message);
                        ctx.Forced(raw.Name, PsdForcedKinds.LayerEffects, "图层效果烘焙失败: " + e.Message);
                    }
                }
                else
                {
                    ctx.Warn("图层 '" + raw.Name + "' 的效果 [" + string.Join(", ", names.ToArray()) + "] 未烘焙（BakeLayerEffects=false）。");
                }
            }
        }

        // ================================================================== adjustments on pixels

        private static void ApplyAdjustmentToLayer(WorkLayer target, PsdAdjustmentOp op, MaskSampler mask, double opacity, string blendKey, Ctx ctx)
        {
            var o = target.Out;
            if (o == null || o.Rgba == null) return;
            int l = o.Left, t = o.Top, w = o.Right - l, h = o.Bottom - t;
            if (w <= 0 || h <= 0) return;
            var rgba = o.Rgba;
            bool normal = IsNormalOrPass(blendKey);
            if (opacity <= 0) return;
            for (int y = 0; y < h; y++)
            {
                int cy = t + y;
                int row = y * w;
                for (int x = 0; x < w; x++)
                {
                    int i = (row + x) * 4;
                    if (rgba[i + 3] == 0) continue;
                    float cov = 1f;
                    if (mask != null) cov = mask.At(l + x, cy);
                    double c = cov * opacity;
                    if (c <= 0) continue;
                    double r = rgba[i] / 255.0, g = rgba[i + 1] / 255.0, b = rgba[i + 2] / 255.0;
                    double or = r, og = g, ob = b;
                    op.Transform(ref r, ref g, ref b);
                    if (c >= 0.999 && normal)
                    {
                        // direct
                    }
                    else if (normal)
                    {
                        r = or + c * (r - or); g = og + c * (g - og); b = ob + c * (b - ob);
                    }
                    else
                    {
                        double br, bg, bb;
                        PsdBlend.BlendRgb(or, og, ob, r, g, b, blendKey, out br, out bg, out bb);
                        r = or + c * (br - or); g = og + c * (bg - og); b = ob + c * (bb - ob);
                    }
                    rgba[i] = PsdCheck.ToByte(r);
                    rgba[i + 1] = PsdCheck.ToByte(g);
                    rgba[i + 2] = PsdCheck.ToByte(b);
                }
            }
        }

        // ================================================================== clipping helpers

        private static void CropAlphaByBase(WorkLayer clip, PsdLayer baseLayer)
        {
            var o = clip.Out;
            if (o == null || o.Rgba == null) return;
            int l = o.Left, t = o.Top, w = o.Right - l, h = o.Bottom - t;
            var rgba = o.Rgba;
            int bl = baseLayer.Left, bt = baseLayer.Top, bw = baseLayer.Right - bl, bh = baseLayer.Bottom - bt;
            var brgba = baseLayer.Rgba;
            for (int y = 0; y < h; y++)
            {
                int cy = t + y;
                int by = cy - bt;
                bool yok = by >= 0 && by < bh;
                for (int x = 0; x < w; x++)
                {
                    int i = (y * w + x) * 4 + 3;
                    if (rgba[i] == 0) continue;
                    int bx = l + x - bl;
                    float f = 0f;
                    if (yok && bx >= 0 && bx < bw) f = brgba[(by * bw + bx) * 4 + 3] / 255f;
                    if (f >= 0.999f) continue;
                    rgba[i] = PsdCheck.ToByte((rgba[i] / 255.0) * f);
                }
            }
        }

        private static void CropAlphaByCanvas(WorkLayer clip, float[] canvasAlpha, int W, int H)
        {
            var o = clip.Out;
            if (o == null || o.Rgba == null || canvasAlpha == null) return;
            int l = o.Left, t = o.Top, w = o.Right - l, h = o.Bottom - t;
            var rgba = o.Rgba;
            for (int y = 0; y < h; y++)
            {
                int cy = t + y;
                if (cy < 0 || cy >= H) { for (int x = 0; x < w; x++) rgba[(y * w + x) * 4 + 3] = 0; continue; }
                for (int x = 0; x < w; x++)
                {
                    int i = (y * w + x) * 4 + 3;
                    if (rgba[i] == 0) continue;
                    int cx = l + x;
                    float f = (cx >= 0 && cx < W) ? canvasAlpha[cy * W + cx] : 0f;
                    if (f >= 0.999f) continue;
                    rgba[i] = PsdCheck.ToByte((rgba[i] / 255.0) * f);
                }
            }
        }

        private static float[] FlattenGroupAlpha(WorkLayer group)
        {
            // Composite alpha of the group's descendants over transparent (visible only, opacity applied).
            // Bounds: union of descendant bounds, clipped to a modest region; here canvas is unknown -> use union.
            int minL = int.MaxValue, minT = int.MaxValue, maxR = int.MinValue, maxB = int.MinValue;
            foreach (var p in PixelDescendants(group))
            {
                if (p.Removed || p.Out == null || p.Out.Rgba == null) continue;
                if (!EffectiveVisible(p)) continue;
                minL = Math.Min(minL, p.Out.Left); minT = Math.Min(minT, p.Out.Top);
                maxR = Math.Max(maxR, p.Out.Right); maxB = Math.Max(maxB, p.Out.Bottom);
            }
            if (minL == int.MaxValue) return null;
            int w = maxR - minL, h = maxB - minT;
            if (w <= 0 || h <= 0 || (long)w * h > 100_000_000L) return null;
            var acc = new float[w * h];
            foreach (var p in PixelDescendants(group))
            {
                if (p.Removed || p.Out == null || p.Out.Rgba == null) continue;
                if (!EffectiveVisible(p)) continue;
                var o = p.Out;
                float op = o.Opacity / 255f;
                int l = o.Left, t = o.Top, pw = o.Right - l, ph = o.Bottom - t;
                var rgba = o.Rgba;
                for (int y = 0; y < ph; y++)
                {
                    int cy = t + y - minT;
                    if (cy < 0 || cy >= h) continue;
                    for (int x = 0; x < pw; x++)
                    {
                        int cx = l + x - minL;
                        if (cx < 0 || cx >= w) continue;
                        float a = rgba[(y * pw + x) * 4 + 3] / 255f * op;
                        if (a <= 0f) continue;
                        int idx = cy * w + cx;
                        acc[idx] = acc[idx] + a * (1f - acc[idx]);
                    }
                }
            }
            return acc; // NOTE: caller needs bounds too; we return a padded canvas below instead
        }

        // Overload that returns alpha mapped onto the full canvas (needed by CropAlphaByCanvas).
        private static float[] FlattenGroupAlphaCanvas(WorkLayer group, int W, int H)
        {
            var acc = new float[W * H];
            foreach (var p in PixelDescendants(group))
            {
                if (p.Removed || p.Out == null || p.Out.Rgba == null) continue;
                if (!EffectiveVisible(p)) continue;
                var o = p.Out;
                float op = o.Opacity / 255f;
                int l = o.Left, t = o.Top, pw = o.Right - l, ph = o.Bottom - t;
                var rgba = o.Rgba;
                for (int y = 0; y < ph; y++)
                {
                    int cy = t + y;
                    if (cy < 0 || cy >= H) continue;
                    for (int x = 0; x < pw; x++)
                    {
                        int cx = l + x;
                        if (cx < 0 || cx >= W) continue;
                        float a = rgba[(y * pw + x) * 4 + 3] / 255f * op;
                        if (a <= 0f) continue;
                        int idx = cy * W + cx;
                        acc[idx] = acc[idx] + a * (1f - acc[idx]);
                    }
                }
            }
            return acc;
        }

        private static bool EffectiveVisible(WorkLayer w)
        {
            for (var p = w; p != null; p = p.Parent)
            {
                if (p.Raw != null && !p.Raw.Visible) return false;
            }
            return true;
        }

        private static void BakeClipIntoBase(PsdLayer baseLayer, WorkLayer clip, Ctx ctx)
        {
            var o = clip.Out;
            if (o == null || o.Rgba == null) return;
            var brgba = baseLayer.Rgba;
            int bl = baseLayer.Left, bt = baseLayer.Top, bw = baseLayer.Right - bl, bh = baseLayer.Bottom - bt;
            int l = o.Left, t = o.Top, w = o.Right - l, h = o.Bottom - t;
            float op = o.Opacity / 255f;
            var crgba = o.Rgba;
            string blend = o.BlendModeKey;
            bool normal = IsNormalOrPass(blend);
            for (int y = 0; y < h; y++)
            {
                int cy = t + y;
                int by = cy - bt;
                if (by < 0 || by >= bh) continue;
                for (int x = 0; x < w; x++)
                {
                    int cx = l + x;
                    int bx = cx - bl;
                    if (bx < 0 || bx >= bw) continue;
                    int ci = (y * w + x) * 4;
                    float ca = crgba[ci + 3] / 255f * op;
                    if (ca <= 0f) continue;
                    int bi = (by * bw + bx) * 4;
                    double br = brgba[bi] / 255.0, bg = brgba[bi + 1] / 255.0, bb = brgba[bi + 2] / 255.0;
                    double sr = crgba[ci] / 255.0, sg = crgba[ci + 1] / 255.0, sb = crgba[ci + 2] / 255.0;
                    double rr, rg, rb;
                    if (normal) { rr = sr; rg = sg; rb = sb; }
                    else PsdBlend.BlendRgb(br, bg, bb, sr, sg, sb, blend, out rr, out rg, out rb);
                    br += ca * (rr - br); bg += ca * (rg - bg); bb += ca * (rb - bb);
                    brgba[bi] = PsdCheck.ToByte(br); brgba[bi + 1] = PsdCheck.ToByte(bg); brgba[bi + 2] = PsdCheck.ToByte(bb);
                }
            }
        }

        // ================================================================== group alpha helpers

        private static void MultiplyAlpha(WorkLayer p, MaskSampler sampler)
        {
            var o = p.Out;
            int l = o.Left, t = o.Top, w = o.Right - l, h = o.Bottom - t;
            var rgba = o.Rgba;
            for (int y = 0; y < h; y++)
            {
                int cy = t + y;
                for (int x = 0; x < w; x++)
                {
                    int i = (y * w + x) * 4 + 3;
                    if (rgba[i] == 0) continue;
                    float cov = sampler.At(l + x, cy);
                    if (cov >= 0.999f) continue;
                    rgba[i] = PsdCheck.ToByte((rgba[i] / 255.0) * cov);
                }
            }
        }

        private static void MultiplyAlphaScalar(WorkLayer p, double factor)
        {
            var o = p.Out;
            var rgba = o.Rgba;
            if (rgba == null) return;
            if (factor <= 0) { for (int i = 3; i < rgba.Length; i += 4) rgba[i] = 0; return; }
            if (factor >= 0.9999) return;
            for (int i = 3; i < rgba.Length; i += 4)
            {
                if (rgba[i] == 0) continue;
                rgba[i] = PsdCheck.ToByte((rgba[i] / 255.0) * factor);
            }
        }

        // ================================================================== base extraction & output

        private static void ExtractBase(Ctx ctx)
        {
            var bw = ctx.BaseWork;
            var src = bw.Out;
            int W = ctx.W, H = ctx.H;
            var rgba = new byte[W * H * 4];
            int sl = 0, st = 0, sw = 0, sh = 0;
            byte[] srcPixels = null;
            if (src != null && src.Rgba != null)
            {
                srcPixels = src.Rgba;
                sl = src.Left; st = src.Top; sw = src.Right - sl; sh = src.Bottom - st;
            }
            double opacity = src != null ? src.Opacity / 255.0 : 0.0;
            if (srcPixels != null && sw > 0 && sh > 0)
            {
                int x0 = Math.Max(0, sl), y0 = Math.Max(0, st);
                int x1 = Math.Min(W, sl + sw), y1 = Math.Min(H, st + sh);
                for (int y = y0; y < y1; y++)
                {
                    int sy = y - st;
                    for (int x = x0; x < x1; x++)
                    {
                        int sx = x - sl;
                        int si = (sy * sw + sx) * 4;
                        int di = (y * W + x) * 4;
                        byte a = srcPixels[si + 3];
                        if (a == 0) continue;
                        if (opacity < 0.9999) a = PsdCheck.ToByte((a / 255.0) * opacity);
                        rgba[di] = srcPixels[si];
                        rgba[di + 1] = srcPixels[si + 1];
                        rgba[di + 2] = srcPixels[si + 2];
                        rgba[di + 3] = a;
                    }
                }
                if (sl > 0 || st > 0 || sl + sw < W || st + sh < H)
                    ctx.Warn("底图 '" + src.Name + "' 未覆盖整个画布：空白区域保持透明。");
            }
            else
            {
                ctx.Warn("底图图层 '" + (src != null ? src.Name : bw.Name) + "' 没有可用像素：底图为全透明。");
            }
            string reason = src != null ? src.RasterizationReason : null;
            bool rasterized = src != null && src.Rasterized;
            var baseLayer = new PsdLayer
            {
                Name = src != null ? src.Name : bw.Name,
                IsGroup = false,
                Visible = true,
                Opacity = 255,
                BlendModeKey = "norm",
                Clipping = false,
                Left = 0,
                Top = 0,
                Right = W,
                Bottom = H,
                Rgba = rgba,
                Rasterized = rasterized,
                RasterizationReason = reason,
                SourceKind = src != null ? src.SourceKind : "Pixel",
                IsBaseCandidate = true,
                LayerId = bw.Raw != null ? bw.Raw.LayerId : 0,
            };
            ctx.Result.Base = baseLayer;
            ctx.Result.BaseRgba = rgba;
            ctx.Result.BaseLeft = 0;
            ctx.Result.BaseTop = 0;
            ctx.Result.BaseRight = W;
            ctx.Result.BaseBottom = H;
            bw.Removed = true;
            // If the base was part of a clipping chain, remaining clip layers were already cropped/handled.
        }

        private static PsdLayer BuildOutput(WorkLayer w, PsdImportOptions options)
        {
            if (w.Removed) return null;
            if (w.IsAdjustment) return null;
            var o = w.Out;
            if (o == null) return null;
            if (!options.IncludeHiddenLayers && !o.Visible) return null;
            if (w.IsGroup)
            {
                var children = new List<PsdLayer>();
                foreach (var c in w.Children)
                {
                    var co = BuildOutput(c, options);
                    if (co != null) children.Add(co);
                }
                o.Children = children;
                o.Rgba = null;
                o.Left = o.Top = o.Right = o.Bottom = 0;
                o.IsGroup = true;
                o.SourceKind = "Group";
                return o;
            }
            if (o.Rgba == null) { o.Left = o.Top = o.Right = o.Bottom = 0; }
            return o;
        }
    }
}
