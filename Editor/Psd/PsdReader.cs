// PSD binary reader: header, image resources, Layer and Mask Information (records, masks,
// tagged blocks, raw/RLE/ZIP channels), merged composite image data.
// 8/16/32-bit RGB / Grayscale PSD files (grayscale mapped to RGB). 16-bit layers are read from
// Lr16; 32-bit layers from Lr32. PSB (version 2) is detected and rejected with a clear message.
using System;
using System.Collections.Generic;
using System.Text;

namespace Yuwanovo.MaskPainter.Psd
{
    internal sealed class RawChannel
    {
        public short Id;
        public int Length;      // includes the 2-byte compression header
        public int DataOffset;  // absolute offset in the file
        public bool IsMask;     // -2 / -3
        public bool IsMaskReal; // -3
    }

    internal sealed class RawMask
    {
        public bool Present;
        public int Left, Top, Right, Bottom;
        public int Background; // 0 or 255
        public byte Flags;
        public bool HasReal;
        public int RealLeft, RealTop, RealRight, RealBottom, RealBackground;
        public byte RealFlags;
        public int UserDensity = 255;
        public double UserFeather;
        public int VectorDensity = 255;
        public double VectorFeather;
        public RawChannel Channel;      // -2 or -3 channel carrying the mask pixels
        public int ChannelLeft, ChannelTop, ChannelRight, ChannelBottom;

        public bool Disabled { get { return (Flags & 2) != 0; } }
        public bool Invert { get { return (Flags & 4) != 0; } }
        public int MaskW { get { return Math.Max(0, Right - Left); } }
        public int MaskH { get { return Math.Max(0, Bottom - Top); } }
    }

    internal sealed class RawLayer
    {
        public int FileIndex;
        public string Name = "";
        public string PascalName = "";
        public int Left, Top, Right, Bottom;
        public List<RawChannel> Channels = new List<RawChannel>();
        public string BlendKey = "norm";
        public int Opacity = 255;
        public bool Clipping;
        public byte Flags;
        public bool PixelDataIrrelevant { get { return (Flags & 16) != 0; } }
        public bool Visible { get { return (Flags & 2) == 0; } }
        public RawMask Mask;
        public readonly Dictionary<string, byte[]> Blocks = new Dictionary<string, byte[]>(StringComparer.Ordinal);
        public int LayerId;
        public int SectionKind; // 0 = none, 1 = open folder, 2 = closed folder, 3 = bounding divider
        public bool IsGroup;
        public RawLayer Parent;
        public readonly List<RawLayer> Children = new List<RawLayer>(); // top-to-bottom after tree build
        public string Kind = "Pixel"; // Pixel, Type, Shape, SmartObject, Fill, Group, Adjustment
        public string AdjustmentKey;
        public string FillKey;
        public bool IsBase;
        public bool HasPixelsData;

        public byte[] Block(string key)
        {
            byte[] b;
            return Blocks.TryGetValue(key, out b) ? b : null;
        }
        public bool HasBlock(string key) { return Blocks.ContainsKey(key); }

        public bool IsPixelLike
        {
            get
            {
                if (IsGroup) return false;
                switch (Kind)
                {
                    case "Pixel": case "Type": case "Shape": case "SmartObject": case "Fill":
                        return true;
                    default:
                        return false;
                }
            }
        }

        public int Width { get { return Math.Max(0, Right - Left); } }
        public int Height { get { return Math.Max(0, Bottom - Top); } }

        public override string ToString() { return Name + " [" + Kind + "] (" + Left + "," + Top + "," + Right + "," + Bottom + ")"; }
    }

    internal sealed class RawDocument
    {
        public int Version, Width, Height, Channels, Depth, ColorMode;
        public int LayerDataDepth = 8; // 16/32 when layer info lives in Lr16/Lr32; 8 otherwise
        public byte[] Data;
        public readonly Dictionary<int, byte[]> Resources = new Dictionary<int, byte[]>();
        public readonly List<KeyValuePair<int, byte[]>> ResourceList = new List<KeyValuePair<int, byte[]>>();
        public readonly List<RawLayer> Roots = new List<RawLayer>(); // top-to-bottom
        public readonly List<RawLayer> AllLayers = new List<RawLayer>(); // file order (bottom-to-top)
        public byte[] MergedRgba;
        public bool MergedHasAlpha;
        public bool LayerCountNegative; // negative layer count => merged alpha channel carries transparency
        public byte[] BaseMarkerResource;
        public string BaseMarkerJson;
        public string BaseMarkerMetaJson;
        public int BaseMarkerLayerId;
        public bool HasBaseMarker;
        public string BaseMarkerApp;
        public List<string> Warnings = new List<string>();
    }

    internal static class PsdReader
    {
        private const int ResourceBaseMarker = 0x4D50; // "MP"

        public static RawDocument Parse(byte[] data, List<string> warnings)
        {
            if (data == null || data.Length < 26) throw new PsdException("File is too small to be a PSD.");
            var doc = new RawDocument { Data = data };
            var r = new ByteReader(data);
            string sig = r.ReadAscii(4);
            if (sig != "8BPS") throw new PsdException("Not a PSD file (signature '" + sig + "', expected '8BPS').");
            doc.Version = r.ReadU16();
            if (doc.Version == 2)
                throw new PsdException("PSB (Photoshop Large Document, version 2) is not supported by this codec; please re-save as PSD (version 1).");
            if (doc.Version != 1) throw new PsdException("Unsupported PSD version " + doc.Version + ".");
            r.Skip(6);
            doc.Channels = r.ReadU16();
            doc.Height = (int)Math.Min(r.ReadU32(), int.MaxValue);
            doc.Width = (int)Math.Min(r.ReadU32(), int.MaxValue);
            doc.Depth = r.ReadU16();
            doc.ColorMode = r.ReadU16();
            doc.LayerDataDepth = doc.Depth;
            if (doc.Width <= 0 || doc.Height <= 0 || doc.Width > 30000 || doc.Height > 30000)
                throw new PsdException("Invalid PSD dimensions " + doc.Width + "x" + doc.Height + ".");
            if (doc.Depth != 8 && doc.Depth != 16 && doc.Depth != 32)
                throw new PsdException("Unsupported PSD bit depth " + doc.Depth + "; supported bit depths are 8, 16 and 32 (RGB or Grayscale).");
            if (doc.ColorMode != 3 && doc.ColorMode != 1)
                throw new PsdException("Unsupported PSD color mode " + doc.ColorMode + " (" + ColorModeName(doc.ColorMode) + "); only RGB and Grayscale PSD (8/16/32-bit) are supported.");
            if (doc.ColorMode == 3 && doc.Channels < 3)
                throw new PsdException("RGB PSD has only " + doc.Channels + " channels.");

            // Color mode data
            uint colorModeLen = r.ReadU32();
            if (colorModeLen > r.Remaining) throw new PsdException("Corrupt color mode data length.");
            r.Skip(colorModeLen);

            // Image resources
            uint resLen = r.ReadU32();
            if (resLen > r.Remaining) throw new PsdException("Corrupt image resources length.");
            ParseImageResources(r.Slice((int)resLen), doc, warnings);

            // Layer and mask information
            uint lmLen = r.ReadU32();
            if (lmLen > 0)
            {
                if (lmLen > r.Remaining) lmLen = (uint)r.Remaining;
                var lmReader = r.Slice((int)lmLen);
                ParseLayerAndMask(lmReader, doc, warnings);
            }

            // Merged image data (at the end of file)
            try
            {
                ParseMergedImage(r, doc, warnings);
            }
            catch (Exception e)
            {
                warnings.Add("合并合成图读取失败: " + e.Message);
                doc.MergedRgba = null;
            }

            if (doc.BaseMarkerResource != null)
            {
                ParseBaseMarker(doc, warnings);
            }
            return doc;
        }

        private static string ColorModeName(int mode)
        {
            switch (mode)
            {
                case 0: return "Bitmap";
                case 1: return "Grayscale";
                case 2: return "Indexed";
                case 3: return "RGB";
                case 4: return "CMYK";
                case 7: return "Multichannel";
                case 8: return "Duotone";
                case 9: return "Lab";
                default: return "mode " + mode;
            }
        }

        // ---------------------------------------------------------------- Image resources

        private static void ParseImageResources(ByteReader r, RawDocument doc, List<string> warnings)
        {
            while (r.Remaining >= 12)
            {
                int start = r.Pos;
                string sig = r.ReadAscii(4);
                if (sig != "8BIM" && sig != "8B64")
                {
                    // Try to resync on a signature (some writers pad resources to 4 bytes).
                    r.Pos = start;
                    bool found = false;
                    for (int skip = 1; skip <= 3 && r.Remaining >= 4; skip++)
                    {
                        r.Skip(1);
                        int p = r.Pos;
                        string s2 = r.ReadAscii(4);
                        if (s2 == "8BIM" || s2 == "8B64") { found = true; r.Pos = p; break; }
                    }
                    if (!found) break;
                    continue;
                }
                int id = r.ReadU16();
                r.ReadPascalBytes(2);
                uint len = r.ReadU32();
                if (len > r.Remaining) len = (uint)r.Remaining;
                byte[] payload = r.ReadBytes((int)len);
                if ((len & 1) != 0 && r.Remaining > 0) r.Skip(1);
                doc.Resources[id] = payload;
                doc.ResourceList.Add(new KeyValuePair<int, byte[]>(id, payload));
                if (id == ResourceBaseMarker) doc.BaseMarkerResource = payload;
                if (resLenGuard(r)) break;
            }
        }

        private static bool resLenGuard(ByteReader r) { return r.Remaining <= 0; }

        private static void ParseBaseMarker(RawDocument doc, List<string> warnings)
        {
            byte[] raw = doc.BaseMarkerResource;
            string text;
            try
            {
                text = Encoding.UTF8.GetString(raw).Trim('\0', ' ', '\r', '\n', '\t');
            }
            catch { return; }
            if (!PsdJson.TryParse(text, out var root, out var err))
            {
                warnings.Add("底图标记资源 0x4D50 不是合法 JSON，已忽略: " + err);
                return;
            }
            if (root == null || root.Kind != PsdJsonKind.Object) { warnings.Add("底图标记资源 0x4D50 结构无效，已忽略。"); return; }
            string app = root.Get("app") != null ? root.Get("app").AsString("") : "";
            if (!string.Equals(app, "RealTimeMaskPainter", StringComparison.OrdinalIgnoreCase))
            {
                warnings.Add("底图标记资源 0x4D50 的 app='" + app + "' 不是 RealTimeMaskPainter，已忽略。");
                return;
            }
            var baseId = root.Get("baseLayerId");
            if (baseId == null || baseId.Kind != PsdJsonKind.Number)
            {
                warnings.Add("底图标记资源 0x4D50 缺少 baseLayerId，已忽略。");
                return;
            }
            doc.HasBaseMarker = true;
            doc.BaseMarkerLayerId = baseId.AsInt(0);
            doc.BaseMarkerApp = app;
            doc.BaseMarkerJson = text;
            var meta = root.Get("meta");
            if (meta != null && meta.Kind != PsdJsonKind.Null)
            {
                doc.BaseMarkerMetaJson = meta.ToJson();
            }
        }

        // ---------------------------------------------------------------- Layer and mask info

        private static void ParseLayerAndMask(ByteReader lm, RawDocument doc, List<string> warnings)
        {
            if (lm.Remaining < 4) return;
            uint layerInfoLen = lm.ReadU32();
            if (layerInfoLen > 0)
            {
                if (layerInfoLen > lm.Remaining) layerInfoLen = (uint)lm.Remaining;
                var li = lm.Slice((int)layerInfoLen);
                ParseLayerInfo(li, doc, warnings);
            }
            // Global layer mask info.
            if (lm.Remaining >= 4)
            {
                uint globalMaskLen = lm.ReadU32();
                if (globalMaskLen > lm.Remaining) globalMaskLen = (uint)lm.Remaining;
                lm.Skip((int)globalMaskLen);
            }
            // Global additional layer info blocks: Lr16/Lr32 contain layer records for 16/32-bit docs.
            int guard = 0;
            while (lm.Remaining >= 12 && guard++ < 100000)
            {
                // Blocks may be padded to 4 bytes (zeros); skip up to 3 zero bytes to the next 8BIM/8B64.
                int pad = 0;
                while (lm.Remaining >= 12 && pad < 3)
                {
                    int p = lm.Pos;
                    if ((lm.Data[p] == (byte)'8' && lm.Data[p + 1] == (byte)'B' && lm.Data[p + 2] == (byte)'I' && lm.Data[p + 3] == (byte)'M') ||
                        (lm.Data[p] == (byte)'8' && lm.Data[p + 1] == (byte)'B' && lm.Data[p + 2] == (byte)'6' && lm.Data[p + 3] == (byte)'4'))
                        break;
                    if (lm.Data[p] != 0) break;
                    lm.Skip(1);
                    pad++;
                }
                if (lm.Remaining < 12) break;
                string sig = lm.ReadAscii(4);
                if (sig != "8BIM" && sig != "8B64")
                {
                    warnings.Add("层与蒙版信息尾部有无法识别的数据块（已停止解析后续 tagged blocks）。");
                    break;
                }
                string key = lm.ReadAscii(4);
                uint lenU = lm.ReadU32();
                int len = (int)Math.Min(lenU, (uint)lm.Remaining);
                if ((key == "Lr16" || key == "Lr32") && len > 0)
                {
                    var block = lm.Slice(len);
                    int blockDepth = key == "Lr16" ? 16 : 32;
                    // Lr16/Lr32 is the authoritative layer info for this depth; discard any stub parsed above.
                    doc.Roots.Clear();
                    doc.AllLayers.Clear();
                    doc.LayerDataDepth = blockDepth;
                    ParseLayerInfo(block, doc, warnings);
                    if (doc.Depth != blockDepth)
                        warnings.Add("文档头位深 " + doc.Depth + "-bit，但图层位于 " + key + "（" + blockDepth + "-bit）；已按 " + blockDepth + "-bit 解码图层。");
                }
                else
                {
                    lm.Skip(len);
                }
            }
        }

        private sealed class RecordBuild
        {
            public RawLayer Layer;
            public int ChannelDataOffset;
        }

        private static void ParseLayerInfo(ByteReader li, RawDocument doc, List<string> warnings)
        {
            if (li.Remaining < 2) return;
            int layerCount = li.ReadS16();
            doc.LayerCountNegative = layerCount < 0;
            int n = Math.Abs(layerCount);
            if (n == 0) return;
            if (n > 20000) throw new PsdException("Layer count too large: " + n);
            var records = new List<RawLayer>(n);
            for (int i = 0; i < n; i++)
            {
                var layer = ReadLayerRecord(li, i, warnings);
                records.Add(layer);
                doc.AllLayers.Add(layer);
            }
            // Channel image data follows all records, in the same order.
            for (int i = 0; i < n; i++)
            {
                var layer = records[i];
                foreach (var ch in layer.Channels)
                {
                    if (li.Remaining < 2 || ch.Length < 2)
                    {
                        ch.DataOffset = -1;
                        if (ch.Length > 0 && li.Remaining >= ch.Length) li.Skip(ch.Length);
                        continue;
                    }
                    int len = ch.Length;
                    if (len > li.Remaining) len = li.Remaining;
                    ch.DataOffset = li.Pos;
                    li.Skip(len);
                }
            }
            // Build the top-to-bottom tree.
            BuildTree(records, doc);
        }

        private static RawLayer ReadLayerRecord(ByteReader r, int index, List<string> warnings)
        {
            var layer = new RawLayer { FileIndex = index };
            layer.Top = r.ReadS32();
            layer.Left = r.ReadS32();
            layer.Bottom = r.ReadS32();
            layer.Right = r.ReadS32();
            int numChannels = r.ReadU16();
            if (numChannels < 0 || numChannels > 64) throw new PsdException("Invalid channel count in layer record: " + numChannels);
            for (int c = 0; c < numChannels; c++)
            {
                short id = r.ReadS16();
                uint len = r.ReadU32();
                layer.Channels.Add(new RawChannel { Id = id, Length = (int)Math.Min(len, int.MaxValue) });
            }
            string sig = r.ReadAscii(4);
            if (sig != "8BIM" && sig != "8B64") warnings.Add("层记录 " + index + " 混合模式签名异常: '" + sig + "'.");
            layer.BlendKey = r.ReadAscii(4);
            layer.Opacity = r.ReadU8();
            layer.Clipping = r.ReadU8() != 0;
            layer.Flags = r.ReadU8();
            r.ReadU8(); // filler
            uint extraLen = r.ReadU32();
            if (extraLen > r.Remaining) extraLen = (uint)r.Remaining;
            var ex = r.Slice((int)extraLen);
            ReadLayerExtra(ex, layer, warnings);

            // Determine whether a real user mask channel (-3) exists.
            bool hasReal = false;
            foreach (var ch in layer.Channels) if (ch.Id == -3) { hasReal = true; break; }
            // (Mask parsing happens after channel list is known; redo mask's channel binding.)
            if (layer.Mask != null)
            {
                BindMaskChannel(layer, hasReal);
            }
            DetectKind(layer);
            return layer;
        }

        private static void ReadLayerExtra(ByteReader ex, RawLayer layer, List<string> warnings)
        {
            if (ex.Remaining < 4) return;
            uint maskLen = ex.ReadU32();
            if (maskLen > 0)
            {
                if (maskLen > ex.Remaining) maskLen = (uint)ex.Remaining;
                ReadMask(ex.Slice((int)maskLen), layer);
            }
            if (ex.Remaining >= 4)
            {
                uint brLen = ex.ReadU32();
                if (brLen > ex.Remaining) brLen = (uint)ex.Remaining;
                ex.Skip((int)brLen);
            }
            if (ex.Remaining >= 1)
            {
                layer.PascalName = ex.ReadPascalString(4);
            }
            layer.Name = layer.PascalName;
            // Tagged blocks
            while (ex.Remaining >= 12)
            {
                int start = ex.Pos;
                string sig = ex.ReadAscii(4);
                if (sig != "8BIM" && sig != "8B64")
                {
                    // Adaptive padding skip: try 1..3 pad bytes to find the next signature.
                    ex.Pos = start;
                    bool ok = false;
                    for (int skip = 1; skip <= 4 && ex.Remaining >= 12 + skip; skip++)
                    {
                        int p = ex.Pos;
                        ex.Skip(skip);
                        string s2 = ex.ReadAscii(4);
                        if (s2 == "8BIM" || s2 == "8B64") { ex.Pos = p; ok = true; break; }
                        ex.Pos = p;
                    }
                    if (!ok) break;
                    continue;
                }
                string key = ex.ReadAscii(4);
                uint len = ex.ReadU32();
                if (len > ex.Remaining) len = (uint)ex.Remaining;
                byte[] blockData = ex.ReadBytes((int)len);
                if (!layer.Blocks.ContainsKey(key)) layer.Blocks[key] = blockData;
                // Align to the next block: normally the next 4 bytes are already a signature.
                // Some writers pad blocks to 2/4 bytes; look ahead over up to 3 zero bytes.
                int peek = ex.Pos;
                if (ex.Remaining >= 4)
                {
                    string next = ex.ReadAscii(4);
                    if (next == "8BIM" || next == "8B64")
                    {
                        ex.Pos = peek; // rewind; the next loop iteration reads the signature
                    }
                    else
                    {
                        bool found = false;
                        for (int skip = 1; skip <= 3 && peek + skip + 4 <= ex.End; skip++)
                        {
                            ex.Pos = peek + skip;
                            string s2 = ex.ReadAscii(4);
                            if (s2 == "8BIM" || s2 == "8B64") { ex.Pos = peek + skip; found = true; break; }
                        }
                        if (!found)
                        {
                            // Only zero padding left (or unknown trailing data): stop.
                            ex.Pos = ex.End;
                            break;
                        }
                    }
                }
                else
                {
                    break;
                }
            }
            // Name resolution: luni wins over the legacy Pascal name.
            byte[] luni = layer.Block("luni");
            if (luni != null)
            {
                try
                {
                    string u = PsdText.DecodeUnicodeName(luni);
                    if (!string.IsNullOrEmpty(u)) layer.Name = u;
                }
                catch { /* keep Pascal name */ }
            }
            else if (layer.PascalName.Length > 0)
            {
                layer.Name = layer.PascalName;
            }
            // Section divider
            byte[] lsct = layer.Block("lsct") ?? layer.Block("lsdk");
            if (lsct != null && lsct.Length >= 4)
            {
                layer.SectionKind = (int)ReadU32(lsct, 0);
                // SectionDividerSetting: kind (u32), signature "8BIM" (4), blend key (4), [sub_type u32].
                if (lsct.Length >= 12)
                {
                    string sig2 = Encoding.ASCII.GetString(lsct, 4, 4);
                    if (sig2 == "8BIM")
                    {
                        string groupBlend = Encoding.ASCII.GetString(lsct, 8, 4);
                        if (groupBlend.Length == 4) layer.BlendKey = groupBlend;
                    }
                }
            }
            byte[] lyid = layer.Block("lyid");
            if (lyid != null && lyid.Length >= 4) layer.LayerId = (int)ReadU32(lyid, 0);
        }

        private static uint ReadU32(byte[] b, int off)
        {
            return ((uint)b[off] << 24) | ((uint)b[off + 1] << 16) | ((uint)b[off + 2] << 8) | b[off + 3];
        }

        private static void ReadMask(ByteReader m, RawLayer layer)
        {
            if (m.Remaining < 18) return;
            var mask = new RawMask { Present = true };
            mask.Top = m.ReadS32();
            mask.Left = m.ReadS32();
            mask.Bottom = m.ReadS32();
            mask.Right = m.ReadS32();
            mask.Background = m.ReadU8();
            mask.Flags = m.ReadU8();
            // Real user mask fields are present when the layer has a -3 channel and the block is long enough.
            bool hasRealChannel = false;
            foreach (var ch in layer.Channels) if (ch.Id == -3) { hasRealChannel = true; break; }
            if (hasRealChannel && m.Remaining >= 18)
            {
                int save = m.Pos;
                // The real mask header is 18 bytes: flags(1) + bg(1) + rect(16). Only present if the
                // block has room for it beyond the base 18 bytes (+ parameters).
                if (m.Remaining >= 18)
                {
                    mask.RealFlags = m.ReadU8();
                    mask.RealBackground = m.ReadU8();
                    mask.RealTop = m.ReadS32();
                    mask.RealLeft = m.ReadS32();
                    mask.RealBottom = m.ReadS32();
                    mask.RealRight = m.ReadS32();
                    mask.HasReal = true;
                }
                else
                {
                    m.Pos = save;
                }
            }
            if ((mask.Flags & 16) != 0 && m.Remaining >= 1)
            {
                byte pf = m.ReadU8();
                try
                {
                    if ((pf & 1) != 0 && m.Remaining >= 1) mask.UserDensity = m.ReadU8();
                    if ((pf & 2) != 0 && m.Remaining >= 8) mask.UserFeather = m.ReadF64();
                    if ((pf & 4) != 0 && m.Remaining >= 1) mask.VectorDensity = m.ReadU8();
                    if ((pf & 8) != 0 && m.Remaining >= 8) mask.VectorFeather = m.ReadF64();
                }
                catch { /* tolerate truncated parameters */ }
            }
            layer.Mask = mask;
        }

        private static void BindMaskChannel(RawLayer layer, bool hasReal)
        {
            var mask = layer.Mask;
            if (mask == null) return;
            RawChannel userCh = null, realCh = null;
            foreach (var ch in layer.Channels)
            {
                if (ch.Id == -2) userCh = ch;
                else if (ch.Id == -3) realCh = ch;
            }
            // Prefer the real user mask (-3): it is the combined user + vector mask that Photoshop renders.
            RawChannel chosen = hasReal && realCh != null ? realCh : userCh;
            if (chosen == null) return;
            mask.Channel = chosen;
            chosen.IsMask = true;
            if (chosen == realCh)
            {
                chosen.IsMaskReal = true;
                if (mask.HasReal)
                {
                    mask.ChannelLeft = mask.RealLeft; mask.ChannelTop = mask.RealTop;
                    mask.ChannelRight = mask.RealRight; mask.ChannelBottom = mask.RealBottom;
                }
                else
                {
                    mask.ChannelLeft = mask.Left; mask.ChannelTop = mask.Top;
                    mask.ChannelRight = mask.Right; mask.ChannelBottom = mask.Bottom;
                }
            }
            else
            {
                mask.ChannelLeft = mask.Left; mask.ChannelTop = mask.Top;
                mask.ChannelRight = mask.Right; mask.ChannelBottom = mask.Bottom;
            }
        }

        private static readonly string[] AdjustmentKeys = { "hue2", "hue ", "curv", "mixr", "grdm", "blnc", "expA", "levl", "vibA", "selc", "brit", "nvrt", "thrs", "post", "blwh", "phfl", "clrL" };
        private static readonly string[] FillKeys = { "SoCo", "GdFl", "PtFl" };
        private static readonly string[] VectorKeys = { "vmsk", "vsms", "vogk", "vstk", "vscg" };

        private static void DetectKind(RawLayer layer)
        {
            if (layer.SectionKind == 1 || layer.SectionKind == 2)
            {
                layer.Kind = "Group";
                layer.IsGroup = true;
                return;
            }
            if (layer.SectionKind == 3)
            {
                layer.Kind = "Group";
                layer.IsGroup = true;
                return;
            }
            bool hasType = layer.HasBlock("TySh") || layer.HasBlock("tySh");
            bool hasSmart = layer.HasBlock("SoLd") || layer.HasBlock("SoLE") || layer.HasBlock("plLd") || layer.HasBlock("PlLd");
            bool hasVector = false;
            foreach (var vk in VectorKeys) if (layer.HasBlock(vk)) { hasVector = true; break; }
            bool hasFill = false;
            string fillKey = null;
            foreach (var fk in FillKeys) if (layer.HasBlock(fk)) { fillKey = fk; hasFill = true; break; }
            string adjKey = null;
            foreach (var ak in AdjustmentKeys) if (layer.HasBlock(ak)) { adjKey = ak; break; }
            if (hasType) layer.Kind = "Type";
            else if (hasSmart) layer.Kind = "SmartObject";
            else if (hasVector || (hasFill && layer.PixelDataIrrelevant)) layer.Kind = "Shape";
            else if (hasFill) layer.Kind = "Fill";
            else if (adjKey != null) layer.Kind = "Adjustment";
            else layer.Kind = "Pixel";
            layer.AdjustmentKey = adjKey;
            layer.FillKey = fillKey;
            // A fill layer that is also a vector shape is treated as a fill (SoCo/GdFl over its mask/vector).
            if (layer.Kind == "Shape" && hasFill) layer.FillKey = fillKey;
        }

        private static void BuildTree(List<RawLayer> records, RawDocument doc)
        {
            var stack = new List<RawLayer>();
            var rootsBottomUp = new List<RawLayer>();
            for (int i = 0; i < records.Count; i++)
            {
                var rec = records[i];
                if (rec.SectionKind == 3)
                {
                    // Bounding section divider: start a group placeholder at the current position.
                    var group = new RawLayer
                    {
                        FileIndex = rec.FileIndex,
                        Kind = "Group",
                        IsGroup = true,
                        SectionKind = 3,
                        Name = "",
                    };
                    // Keep the bounding record's blocks (channel id -2 for group masks sometimes lives here).
                    foreach (var kv in rec.Blocks) if (!group.Blocks.ContainsKey(kv.Key)) group.Blocks[kv.Key] = kv.Value;
                    group.Parent = stack.Count > 0 ? stack[stack.Count - 1] : null;
                    if (group.Parent != null) group.Parent.Children.Add(group);
                    else rootsBottomUp.Add(group);
                    stack.Add(group);
                }
                else if (rec.SectionKind == 1 || rec.SectionKind == 2)
                {
                    // Folder record: closes the innermost open group and carries its attributes.
                    RawLayer group = null;
                    if (stack.Count > 0)
                    {
                        group = stack[stack.Count - 1];
                        stack.RemoveAt(stack.Count - 1);
                        group.SectionKind = rec.SectionKind;
                        group.Name = rec.Name;
                        group.PascalName = rec.PascalName;
                        group.Left = rec.Left; group.Top = rec.Top; group.Right = rec.Right; group.Bottom = rec.Bottom;
                        group.Opacity = rec.Opacity;
                        group.Clipping = rec.Clipping;
                        group.Flags = rec.Flags;
                        group.BlendKey = rec.BlendKey;
                        group.LayerId = rec.LayerId;
                        group.Channels = rec.Channels;
                        group.Mask = rec.Mask;
                        if (group.Mask != null) BindMaskChannel(group, HasChannel(group, -3));
                        if (group.Name.Length == 0)
                        {
                            byte[] luni = rec.Block("luni");
                            if (luni != null)
                            {
                                try { var u = PsdText.DecodeUnicodeName(luni); if (!string.IsNullOrEmpty(u)) group.Name = u; } catch { }
                            }
                        }
                        if (group.Name.Length == 0) group.Name = rec.Name;
                        // Keep the folder record's blocks as well (mask may live on either record).
                        foreach (var kv in rec.Blocks)
                        {
                            if (!group.Blocks.ContainsKey(kv.Key)) group.Blocks[kv.Key] = kv.Value;
                        }
                        // Group mask channel data is attached to the bounding record in some files; bind if needed.
                        if (group.Mask != null && group.Mask.Channel == null)
                        {
                            // Look for a mask channel on a bounding divider record: store it on the group during creation.
                            foreach (var ch in group.Channels) if (ch.Id == -2 || ch.Id == -3) { group.Mask.Channel = ch; break; }
                        }
                    }
                    else
                    {
                        // Unmatched folder divider: treat as an empty group.
                        group = new RawLayer { FileIndex = rec.FileIndex, Kind = "Group", IsGroup = true, Name = rec.Name, SectionKind = rec.SectionKind, Opacity = rec.Opacity, BlendKey = rec.BlendKey, Flags = rec.Flags, LayerId = rec.LayerId };
                        group.Parent = null;
                        rootsBottomUp.Add(group);
                    }
                }
                else
                {
                    var parent = stack.Count > 0 ? stack[stack.Count - 1] : null;
                    rec.Parent = parent;
                    if (parent != null) parent.Children.Add(rec);
                    else rootsBottomUp.Add(rec);
                }
            }
            // Unclosed groups stay as-is (already attached). Now convert bottom-to-top to top-to-bottom.
            rootsBottomUp.Reverse();
            foreach (var root in rootsBottomUp) ReverseChildren(root);
            doc.Roots.AddRange(rootsBottomUp);
        }

        private static bool HasChannel(RawLayer l, short id)
        {
            foreach (var c in l.Channels) if (c.Id == id) return true;
            return false;
        }

        private static void ReverseChildren(RawLayer l)
        {
            if (l.Children == null || l.Children.Count == 0) return;
            l.Children.Reverse();
            foreach (var c in l.Children) ReverseChildren(c);
        }

        // ---------------------------------------------------------------- Merged image data

        private static void ParseMergedImage(ByteReader r, RawDocument doc, List<string> warnings)
        {
            if (r.Remaining < 2) { warnings.Add("文件缺少合并合成图数据。"); return; }
            int compression = r.ReadU16();
            int channels = doc.Channels;
            int w = doc.Width, h = doc.Height;
            int depth = doc.Depth;
            int bps = PsdDepth.BytesPerSample(depth);
            int rowSize = checked(w * bps);
            int rowCount = h * channels;
            int expected = checked(rowCount * rowSize);
            byte[] planar;
            if (compression == 0)
            {
                int avail = Math.Min(expected, r.Remaining);
                planar = new byte[expected];
                Buffer.BlockCopy(r.Data, r.Pos, planar, 0, avail);
                if (avail < expected) warnings.Add("合并合成图 RAW 数据不足 (" + avail + "/" + expected + " bytes)。");
            }
            else if (compression == 1)
            {
                bool large = PsdDepth.LargeRleCounts(r.Data, r.Pos, r.Remaining, rowCount, rowSize, depth);
                planar = PsdRle.DecodeStream(r.Data, r.Pos, r.Remaining, rowCount, rowSize, large);
            }
            else if (compression == 2 || compression == 3)
            {
                planar = PsdZip.Decompress(r.Data, r.Pos, r.Remaining, expected, compression == 3, w, rowCount, depth);
            }
            else
            {
                warnings.Add("合并合成图使用未知压缩方式 " + compression + "，已跳过。");
                return;
            }

            bool rgb = doc.ColorMode == 3;
            bool hasAlpha = rgb ? channels >= 4 : channels >= 2;
            var rgba = new byte[w * h * 4];
            // Channel planes are stored in order: R, G, B [, A] (or Gray [, A]).
            int planeSize = checked(w * h * bps);
            if (rgb)
            {
                int rp = 0, gp = planeSize, bp = planeSize * 2;
                int ap = hasAlpha ? planeSize * 3 : -1;
                for (int i = 0, n = w * h; i < n; i++)
                {
                    int o = i * bps;
                    rgba[i * 4] = PsdDepth.ToByte(planar, rp + o, depth);
                    rgba[i * 4 + 1] = PsdDepth.ToByte(planar, gp + o, depth);
                    rgba[i * 4 + 2] = PsdDepth.ToByte(planar, bp + o, depth);
                    rgba[i * 4 + 3] = ap >= 0 ? PsdDepth.ToByte(planar, ap + o, depth) : (byte)255;
                }
            }
            else
            {
                int gp = 0;
                int ap = hasAlpha ? planeSize : -1;
                for (int i = 0, n = w * h; i < n; i++)
                {
                    byte g = PsdDepth.ToByte(planar, gp + i * bps, depth);
                    rgba[i * 4] = g; rgba[i * 4 + 1] = g; rgba[i * 4 + 2] = g;
                    rgba[i * 4 + 3] = ap >= 0 ? PsdDepth.ToByte(planar, ap + i * bps, depth) : (byte)255;
                }
            }
            if (hasAlpha && doc.LayerCountNegative)
            {
                // Photoshop stores the merged RGB already composited over a white matte; convert
                // back to straight RGBA (same convention as psd-tools) so the result is consistent
                // with layer Rgba (straight). over-white(straight) reproduces the stored pixels.
                for (int i = 0, n = w * h; i < n; i++)
                {
                    int a = rgba[i * 4 + 3];
                    if (a == 0 || a == 255) continue; // fully transparent: keep the stored RGB (same as psd-tools)
                    double af = a / 255.0;
                    double inv = 1.0 / af;
                    for (int c = 0; c < 3; c++)
                    {
                        double v = (rgba[i * 4 + c] - 255.0 * (1.0 - af)) * inv;
                        if (v < 0) v = 0; else if (v > 255) v = 255;
                        rgba[i * 4 + c] = (byte)(v + 0.5);
                    }
                }
            }
            doc.MergedRgba = rgba;
            doc.MergedHasAlpha = hasAlpha;
        }
    }
}
