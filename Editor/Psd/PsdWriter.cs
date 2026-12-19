// PSD writer: 8-bit RGB/RGBA PSD with pixel layers, groups (lsct), luni + GBK/UTF-8 Pascal names,
// per-layer bounds (may exceed the canvas), visibility, opacity, blend key, alpha channel, hidden
// layers, RLE (or raw) channels, merged composite, and the RealTimeMaskPainter base marker
// (Image Resource 0x4D50).
using System;
using System.Collections.Generic;
using System.Text;

namespace Yuwanovo.MaskPainter.Psd
{
    internal static class PsdWriter
    {
        private const int BaseMarkerResourceId = 0x4D50;

        private sealed class FlatItem
        {
            public string Kind; // "Pixel" or "GroupStart" (bounding divider) or "GroupEnd" (folder)
            public PsdLayer Layer;
            public int LayerId;
            public int GroupId;
            public bool IsBase;
        }

        private sealed class ChannelData
        {
            public short Id;
            public byte[] Data; // includes 2-byte compression header
        }

        private sealed class RecordOut
        {
            public byte[] RecordBytes;
            public List<ChannelData> Channels = new List<ChannelData>();
        }

        public static byte[] Write(PsdExportRequest req)
        {
            if (req == null) throw new ArgumentNullException(nameof(req));
            int W = req.Width, H = req.Height;
            if (W <= 0 || H <= 0 || W > 30000 || H > 30000) throw new PsdException("Invalid document size " + W + "x" + H + ".");
            PsdCheck.Cancelled(req.Cancel);
            PsdCheck.Progress(req.Progress, 0.02f, "准备导出");

            bool includeHidden = req.IncludeHidden;
            bool includeBase = req.IncludeBase && req.Base != null;
            if (includeBase)
            {
                if (req.Base.Rgba == null) throw new PsdException("Base layer has no pixels (Rgba is null); set IncludeBase=false or provide Base.Rgba.");
            }

            // ---- Assign layer IDs ----
            var usedIds = new HashSet<int>();
            int nextId = 1;
            int baseId = 0;
            if (includeBase)
            {
                baseId = req.BaseLayerId ?? (req.Base.LayerId > 0 ? req.Base.LayerId : 1);
                if (baseId <= 0) baseId = 1;
                usedIds.Add(baseId);
                nextId = Math.Max(nextId, baseId + 1);
            }
            var idMap = new Dictionary<PsdLayer, int>();
            AssignIds(req.Roots, includeHidden, includeBase, usedIds, ref nextId, idMap, req.Base, includeBase ? baseId : 0);

            // ---- Flatten layer tree (file order = bottom-to-top) ----
            var flat = new List<FlatItem>();
            if (includeBase)
            {
                flat.Add(new FlatItem { Kind = "Pixel", Layer = req.Base, LayerId = baseId, IsBase = true });
            }
            if (req.Roots != null)
            {
                for (int i = req.Roots.Count - 1; i >= 0; i--) // top-to-bottom list -> bottom-to-top file order
                {
                    Flatten(req.Roots[i], includeHidden, flat, idMap, includeBase, ref nextId);
                }
            }

            // ---- Build layer records and channel data ----
            var channelDataAll = new List<List<ChannelData>>();
            var recordBytesAll = new List<byte[]>();
            int layerCount = flat.Count;
            if (layerCount > 32767) throw new PsdException("Too many layers for PSD: " + layerCount);
            var progress = req.Progress;
            for (int i = 0; i < flat.Count; i++)
            {
                PsdCheck.Cancelled(req.Cancel);
                var item = flat[i];
                RecordOut ro = item.Kind == "Pixel" ? BuildPixelRecord(item, W, H, req.UseRle) : BuildGroupRecord(item, W, H);
                recordBytesAll.Add(ro.RecordBytes);
                channelDataAll.Add(ro.Channels);
                PsdCheck.Progress(progress, 0.08f + 0.72f * (i + 1) / Math.Max(1, flat.Count), "写入图层 " + (i + 1) + "/" + flat.Count);
            }
            PsdCheck.Progress(progress, 0.82f, "写入合成图");

            // ---- Merged composite ----
            byte[] merged = req.MergedCompositeRgba;
            bool mergedHasAlpha = req.MergedHasAlpha;
            byte[] canvasRgba;
            if (merged != null)
            {
                if (merged.Length == W * H * 4) canvasRgba = merged;
                else if (merged.Length == W * H * 3)
                {
                    canvasRgba = new byte[W * H * 4];
                    for (int i = 0, n = W * H; i < n; i++)
                    {
                        canvasRgba[i * 4] = merged[i * 3];
                        canvasRgba[i * 4 + 1] = merged[i * 3 + 1];
                        canvasRgba[i * 4 + 2] = merged[i * 3 + 2];
                        canvasRgba[i * 4 + 3] = 255;
                    }
                }
                else throw new PsdException("MergedCompositeRgba length " + merged.Length + " does not match " + W + "x" + H + " RGBA/ RGB.");
            }
            else
            {
                canvasRgba = ComposeMerged(req, includeBase, includeHidden, W, H, mergedHasAlpha);
            }
            if (!mergedHasAlpha)
            {
                // RGB document: flatten any transparency over white so the merged image is opaque.
                for (int i = 0, n = W * H; i < n; i++)
                {
                    int a = canvasRgba[i * 4 + 3];
                    if (a == 255) continue;
                    double af = a / 255.0;
                    canvasRgba[i * 4] = (byte)Math.Round(canvasRgba[i * 4] * af + 255.0 * (1.0 - af));
                    canvasRgba[i * 4 + 1] = (byte)Math.Round(canvasRgba[i * 4 + 1] * af + 255.0 * (1.0 - af));
                    canvasRgba[i * 4 + 2] = (byte)Math.Round(canvasRgba[i * 4 + 2] * af + 255.0 * (1.0 - af));
                    canvasRgba[i * 4 + 3] = 255;
                }
            }
            else
            {
                // RGBA document: Photoshop stores the merged RGB composited over a white matte
                // (readers un-matte it); write the same convention so PS / psd-tools / our own
                // Import all agree. Partial-alpha precision is bounded by the 8-bit format.
                var matted = new byte[W * H * 4];
                for (int i = 0, n = W * H; i < n; i++)
                {
                    int a = canvasRgba[i * 4 + 3];
                    double af = a / 255.0;
                    double inv = 1.0 - af;
                    matted[i * 4] = (byte)Math.Round(canvasRgba[i * 4] * af + 255.0 * inv);
                    matted[i * 4 + 1] = (byte)Math.Round(canvasRgba[i * 4 + 1] * af + 255.0 * inv);
                    matted[i * 4 + 2] = (byte)Math.Round(canvasRgba[i * 4 + 2] * af + 255.0 * inv);
                    matted[i * 4 + 3] = (byte)a;
                }
                canvasRgba = matted;
            }
            byte[] mergedData = BuildMergedData(canvasRgba, W, H, mergedHasAlpha, req.UseRle);

            // ---- Assemble file ----
            PsdCheck.Progress(progress, 0.9f, "组装 PSD 文件");
            var w = new ByteWriter(W * H / 4 + 4096);
            // Header
            w.WriteAscii("8BPS");
            w.WriteU16(1);
            w.WriteZeros(6);
            w.WriteU16((ushort)(mergedHasAlpha ? 4 : 3));
            w.WriteU32((uint)H);
            w.WriteU32((uint)W);
            w.WriteU16(8);
            w.WriteU16(3); // RGB
            // Color mode data
            w.WriteU32(0);
            // Image resources
            var res = new ByteWriter();
            if (includeBase)
            {
                byte[] marker = BuildBaseMarkerJson(baseId, req.MetadataJson);
                res.WriteAscii("8BIM");
                res.WriteU16((ushort)BaseMarkerResourceId);
                res.WriteU8(0); res.WriteU8(0); // empty Pascal name padded to even
                res.WriteU32((uint)marker.Length);
                res.WriteBytes(marker);
                if ((marker.Length & 1) != 0) res.WriteU8(0);
            }
            w.WriteU32((uint)res.Length);
            w.WriteBytes(res.ToArray());

            // Layer and mask information
            var lm = new ByteWriter();
            if (layerCount > 0)
            {
                var li = new ByteWriter();
                li.WriteS16((short)(mergedHasAlpha ? -layerCount : layerCount));
                foreach (var rb in recordBytesAll) li.WriteBytes(rb);
                foreach (var chs in channelDataAll) foreach (var c in chs) li.WriteBytes(c.Data);
                li.PadTo(4);
                lm.WriteU32((uint)li.Length);
                lm.WriteBytes(li.ToArray());
            }
            else
            {
                lm.WriteU32(0);
            }
            lm.WriteU32(0); // global layer mask info (empty)
            lm.PadTo(4);
            w.WriteU32((uint)lm.Length);
            w.WriteBytes(lm.ToArray());
            // Merged image data
            w.WriteBytes(mergedData);

            PsdCheck.Progress(progress, 1.0f, "导出完成");
            return w.ToArray();
        }

        // ------------------------------------------------------------------ IDs & flattening

        private static void AssignIds(List<PsdLayer> roots, bool includeHidden, bool includeBase, HashSet<int> used, ref int nextId,
            Dictionary<PsdLayer, int> map, PsdLayer baseLayer, int baseId)
        {
            if (includeBase && baseLayer != null) map[baseLayer] = baseId;
            if (roots == null) return;
            foreach (var l in roots)
            {
                if (l == null) continue;
                if (!includeHidden && !l.Visible) continue;
                AssignIdRec(l, map, used, ref nextId);
            }
        }

        private static void AssignIdRec(PsdLayer l, Dictionary<PsdLayer, int> map, HashSet<int> used, ref int nextId)
        {
            int id = l.LayerId;
            if (id <= 0 || used.Contains(id))
            {
                while (used.Contains(nextId)) nextId++;
                id = nextId++;
            }
            used.Add(id);
            map[l] = id;
            if (l.IsGroup && l.Children != null)
                foreach (var c in l.Children) if (c != null) AssignIdRec(c, map, used, ref nextId);
        }

        private static void Flatten(PsdLayer layer, bool includeHidden, List<FlatItem> flat, Dictionary<PsdLayer, int> idMap, bool includeBase, ref int nextId)
        {
            if (layer == null) return;
            if (!includeHidden && !layer.Visible) return;
            if (layer.IsGroup)
            {
                int gid = idMap.ContainsKey(layer) ? idMap[layer] : 0;
                int boundingId;
                // assign an id for the bounding divider (not exposed as a layer)
                do { boundingId = nextId++; } while (boundingId <= 0);
                flat.Add(new FlatItem { Kind = "GroupStart", Layer = layer, GroupId = gid, LayerId = boundingId });
                if (layer.Children != null)
                {
                    for (int i = layer.Children.Count - 1; i >= 0; i--)
                        Flatten(layer.Children[i], includeHidden, flat, idMap, includeBase, ref nextId);
                }
                flat.Add(new FlatItem { Kind = "GroupEnd", Layer = layer, GroupId = gid, LayerId = gid });
                return;
            }
            int id = idMap.ContainsKey(layer) ? idMap[layer] : 0;
            flat.Add(new FlatItem { Kind = "Pixel", Layer = layer, LayerId = id });
        }

        // ------------------------------------------------------------------ records

        private static RecordOut BuildPixelRecord(FlatItem item, int docW, int docH, bool useRle)
        {
            var l = item.Layer;
            int left = l.Left, top = l.Top, right = l.Right, bottom = l.Bottom;
            int w = right - left, h = bottom - top;
            bool hasPixels = l.Rgba != null && w > 0 && h > 0;
            if (l.Rgba != null && !hasPixels && l.Rgba.Length > 0)
            {
                // Convenience: full-canvas bounds when bounds are empty.
                if (left == 0 && top == 0 && right == 0 && bottom == 0 && l.Rgba.Length == docW * docH * 4)
                {
                    left = 0; top = 0; right = docW; bottom = docH; w = docW; h = docH; hasPixels = true;
                }
                else
                {
                    throw new PsdException("Layer '" + l.Name + "' has pixels but invalid bounds (" + left + "," + top + "," + right + "," + bottom + ").");
                }
            }
            if (hasPixels && l.Rgba.Length != w * h * 4)
                throw new PsdException("Layer '" + l.Name + "' Rgba length " + l.Rgba.Length + " does not match bounds " + w + "x" + h + "x4.");
            if (!hasPixels) { left = 0; top = 0; right = 0; bottom = 0; w = 0; h = 0; }

            // Channel data: ids -1 (alpha), 0 (R), 1 (G), 2 (B)
            var chans = new List<ChannelData>();
            short[] ids = { -1, 0, 1, 2 };
            byte[][] planes = null;
            if (hasPixels)
            {
                planes = new byte[4][];
                byte[] a = new byte[w * h], r = new byte[w * h], g = new byte[w * h], b = new byte[w * h];
                var src = l.Rgba;
                for (int i = 0, n = w * h; i < n; i++)
                {
                    r[i] = src[i * 4];
                    g[i] = src[i * 4 + 1];
                    b[i] = src[i * 4 + 2];
                    a[i] = src[i * 4 + 3];
                }
                planes[0] = a; planes[1] = r; planes[2] = g; planes[3] = b;
            }
            for (int ci = 0; ci < 4; ci++)
            {
                byte[] data;
                if (!hasPixels)
                {
                    data = new byte[] { 0, 0 }; // raw, zero pixels
                }
                else
                {
                    data = EncodeChannelPayload(planes[ci], w, h, useRle);
                }
                chans.Add(new ChannelData { Id = ids[ci], Data = data });
            }

            var rec = new ByteWriter(128 + (hasPixels ? w * h / 2 : 0));
            rec.WriteS32(top); rec.WriteS32(left); rec.WriteS32(bottom); rec.WriteS32(right);
            rec.WriteU16(4);
            foreach (var c in chans) { rec.WriteS16(c.Id); rec.WriteU32((uint)c.Data.Length); }
            rec.WriteAscii("8BIM");
            string key = PsdBlendModes.ToPsdKey(l.BlendModeKey);
            rec.WriteAscii(key.PadRight(4, ' ').Substring(0, 4));
            rec.WriteU8((byte)PsdCheck.Clamp(l.Opacity, 0, 255));
            // Imported clipping layers already have their alpha cropped by the base alpha: omit the
            // PSD clipping flag so Photoshop / a re-import do not crop it a second time. A layer with
            // Clipping=true and ClippingAlphaApplied=false is written as a native PSD clipping layer.
            rec.WriteU8((byte)((l.Clipping && !l.ClippingAlphaApplied) ? 1 : 0));
            byte flags = (byte)(l.Visible ? 0x08 : 0x0A);
            rec.WriteU8(flags);
            rec.WriteU8(0);

            var extra = new ByteWriter();
            extra.WriteU32(0); // mask data length
            WriteBlendingRanges(extra, 4);
            WritePascalName(extra, l.Name);
            WriteLuni(extra, l.Name);
            WriteBlock(extra, "lyid", U32Bytes((uint)Math.Max(0, item.LayerId)));
            rec.WriteU32((uint)extra.Length);
            rec.WriteBytes(extra.ToArray());
            return new RecordOut { RecordBytes = rec.ToArray(), Channels = chans };
        }

        private static RecordOut BuildGroupRecord(FlatItem item, int docW, int docH)
        {
            var g = item.Layer;
            bool isStart = item.Kind == "GroupStart";
            string name = isStart ? "</Layer set>" : (g.Name ?? "Group");
            string blendRaw = PsdBlendModes.ToPsdKey(g.BlendModeKey);
            string lsctBlend = blendRaw;
            string recBlend = blendRaw;
            if (blendRaw == "pass") recBlend = "norm";
            bool pass = blendRaw == "pass";
            if (isStart)
            {
                // Bounding divider: kind 3, neutral blend.
                recBlend = "norm";
                lsctBlend = "norm";
            }
            else
            {
                // Folder record: PS writes "norm" in the record for pass-through groups and "pass" in lsct.
                recBlend = pass ? "norm" : blendRaw;
                lsctBlend = blendRaw;
            }
            int kind = isStart ? 3 : 1; // 3 = bounding divider, 1 = open folder
            var chans = new List<ChannelData>();
            short[] ids = { -1, 0, 1, 2 };
            foreach (var id in ids) chans.Add(new ChannelData { Id = id, Data = new byte[] { 0, 0 } });

            byte[] lsct = new byte[16];
            lsct[0] = (byte)(kind >> 24); lsct[1] = (byte)(kind >> 16); lsct[2] = (byte)(kind >> 8); lsct[3] = (byte)kind;
            lsct[4] = (byte)'8'; lsct[5] = (byte)'B'; lsct[6] = (byte)'I'; lsct[7] = (byte)'M';
            byte[] blendBytes = Encoding.ASCII.GetBytes(lsctBlend.PadRight(4, ' ').Substring(0, 4));
            Buffer.BlockCopy(blendBytes, 0, lsct, 8, 4);
            // sub_type = 0 (normal group)

            var rec = new ByteWriter(160);
            rec.WriteS32(0); rec.WriteS32(0); rec.WriteS32(0); rec.WriteS32(0);
            rec.WriteU16(4);
            foreach (var c in chans) { rec.WriteS16(c.Id); rec.WriteU32((uint)c.Data.Length); }
            rec.WriteAscii("8BIM");
            rec.WriteAscii(recBlend.PadRight(4, ' ').Substring(0, 4));
            rec.WriteU8(isStart ? (byte)255 : (byte)PsdCheck.Clamp(g.Opacity, 0, 255));
            rec.WriteU8((byte)(!isStart && g.Clipping && !g.ClippingAlphaApplied ? 1 : 0));
            rec.WriteU8((byte)(g.Visible ? 0x08 : 0x0A));
            rec.WriteU8(0);

            var extra = new ByteWriter();
            extra.WriteU32(0); // mask
            WriteBlendingRanges(extra, 4);
            WritePascalName(extra, name);
            WriteLuni(extra, name);
            WriteBlock(extra, "lyid", U32Bytes((uint)Math.Max(0, item.LayerId)));
            WriteBlock(extra, "lsct", lsct);
            rec.WriteU32((uint)extra.Length);
            rec.WriteBytes(extra.ToArray());
            return new RecordOut { RecordBytes = rec.ToArray(), Channels = chans };
        }

        // ------------------------------------------------------------------ record helpers

        private static void WriteBlendingRanges(ByteWriter w, int channels)
        {
            int len = 8 + channels * 8;
            w.WriteU32((uint)len);
            // composite: source black/white, dest black/white
            WriteRange(w);
            for (int i = 0; i < channels; i++) WriteRange(w);
        }

        private static void WriteRange(ByteWriter w)
        {
            w.WriteU16(0x0000); w.WriteU16(0xFFFF); w.WriteU16(0x0000); w.WriteU16(0xFFFF);
        }

        private static void WritePascalName(ByteWriter w, string name)
        {
            byte[] bytes = PsdText.EncodeLegacyName(name ?? "");
            if (bytes.Length > 255) bytes = Slice(bytes, 255);
            w.WriteU8((byte)bytes.Length);
            w.WriteBytes(bytes);
            int total = 1 + bytes.Length;
            int pad = (4 - (total % 4)) % 4;
            if (pad > 0) w.WriteZeros(pad);
        }

        private static byte[] Slice(byte[] b, int n)
        {
            var r = new byte[n];
            Buffer.BlockCopy(b, 0, r, 0, n);
            return r;
        }

        private static void WriteLuni(ByteWriter w, string name)
        {
            byte[] data = PsdText.EncodeUnicodeName(name ?? "");
            WriteBlock(w, "luni", data);
        }

        private static void WriteBlock(ByteWriter w, string key, byte[] data)
        {
            // Layer-level tagged blocks: data padded to an even length, length includes the padding.
            if (data == null) data = Array.Empty<byte>();
            byte[] payload = data;
            if ((data.Length & 1) != 0)
            {
                payload = new byte[data.Length + 1];
                Buffer.BlockCopy(data, 0, payload, 0, data.Length);
            }
            w.WriteAscii("8BIM");
            w.WriteAscii(key.PadRight(4, ' ').Substring(0, 4));
            w.WriteU32((uint)payload.Length);
            w.WriteBytes(payload);
        }

        private static byte[] U32Bytes(uint v)
        {
            return new byte[] { (byte)(v >> 24), (byte)(v >> 16), (byte)(v >> 8), (byte)v };
        }

        // ------------------------------------------------------------------ channel & merged encoding

        private static byte[] EncodeChannelPayload(byte[] raw, int w, int h, bool rle)
        {
            if (!rle)
            {
                var d = new byte[2 + raw.Length];
                d[0] = 0; d[1] = 0;
                Buffer.BlockCopy(raw, 0, d, 2, raw.Length);
                return d;
            }
            byte[] payload = PsdRle.EncodeChannel(raw, w, h);
            var outb = new byte[2 + payload.Length];
            outb[0] = 0; outb[1] = 1;
            Buffer.BlockCopy(payload, 0, outb, 2, payload.Length);
            return outb;
        }

        private static byte[] BuildMergedData(byte[] rgba, int W, int H, bool hasAlpha, bool rle)
        {
            int channels = hasAlpha ? 4 : 3;
            int plane = W * H;
            if (!rle)
            {
                var dst = new byte[2 + channels * plane];
                dst[0] = 0; dst[1] = 0;
                for (int c = 0; c < channels; c++)
                {
                    int off = 2 + c * plane;
                    for (int i = 0; i < plane; i++) dst[off + i] = rgba[i * 4 + c];
                }
                return dst;
            }
            // RLE: row byte counts for all channels * height, then row data (channel by channel).
            var rows = new byte[channels * H][];
            int total = 2 + channels * H * 2;
            for (int c = 0; c < channels; c++)
            {
                for (int y = 0; y < H; y++)
                {
                    var row = new byte[W];
                    for (int x = 0; x < W; x++) row[x] = rgba[(y * W + x) * 4 + c];
                    byte[] enc = PsdRle.EncodeRow(row, 0, W);
                    rows[c * H + y] = enc;
                    total += enc.Length;
                }
            }
            var dst2 = new byte[total];
            dst2[0] = 0; dst2[1] = 1;
            int pos = 2;
            for (int i = 0; i < channels * H; i++)
            {
                int len = rows[i].Length;
                dst2[pos++] = (byte)(len >> 8);
                dst2[pos++] = (byte)len;
            }
            for (int i = 0; i < channels * H; i++)
            {
                Buffer.BlockCopy(rows[i], 0, dst2, pos, rows[i].Length);
                pos += rows[i].Length;
            }
            return dst2;
        }

        // ------------------------------------------------------------------ base marker JSON

        private static byte[] BuildBaseMarkerJson(int baseLayerId, string metadataJson)
        {
            var obj = PsdJsonValue.Object();
            obj.Set("app", PsdJsonValue.Str("RealTimeMaskPainter"));
            obj.Set("v", PsdJsonValue.Number(1));
            obj.Set("baseLayerId", PsdJsonValue.Number(baseLayerId));
            PsdJsonValue meta = PsdJsonValue.Null();
            if (!string.IsNullOrEmpty(metadataJson))
            {
                if (PsdJson.TryParse(metadataJson, out var parsed, out _) && parsed != null)
                    meta = parsed;
                else
                    meta = PsdJsonValue.Str(metadataJson);
            }
            obj.Set("meta", meta);
            return Encoding.UTF8.GetBytes(obj.ToJson());
        }

        // ------------------------------------------------------------------ fallback merged compositor

        /// <summary>Simple straight-alpha compositor used when the caller did not supply MergedCompositeRgba.
        /// Groups are treated as pass-through containers (group opacity is applied to children); clipping
        /// flags are ignored (imported layers already have their clip alpha applied).</summary>
        private static byte[] ComposeMerged(PsdExportRequest req, bool includeBase, bool includeHidden, int W, int H, bool hasAlpha)
        {
            var cR = new float[W * H];
            var cG = new float[W * H];
            var cB = new float[W * H];
            var cA = new float[W * H];
            if (includeBase && req.Base != null && req.Base.Rgba != null)
                DrawLayer(cR, cG, cB, cA, req.Base, W, H, 1.0f);
            if (req.Roots != null)
            {
                for (int i = req.Roots.Count - 1; i >= 0; i--)
                    ComposeNode(cR, cG, cB, cA, req.Roots[i], W, H, 1.0f, includeHidden);
            }
            var outp = new byte[W * H * 4];
            for (int i = 0, n = W * H; i < n; i++)
            {
                double a = cA[i];
                double r = cR[i], g = cG[i], b = cB[i];
                if (a <= 1e-6) { outp[i * 4] = 0; outp[i * 4 + 1] = 0; outp[i * 4 + 2] = 0; outp[i * 4 + 3] = 0; continue; }
                if (!hasAlpha)
                {
                    r = r * a + 1.0 * (1.0 - a);
                    g = g * a + 1.0 * (1.0 - a);
                    b = b * a + 1.0 * (1.0 - a);
                    a = 1.0;
                }
                else
                {
                    // un-premultiply
                    r = r / a; g = g / a; b = b / a;
                }
                outp[i * 4] = PsdCheck.ToByte(r);
                outp[i * 4 + 1] = PsdCheck.ToByte(g);
                outp[i * 4 + 2] = PsdCheck.ToByte(b);
                outp[i * 4 + 3] = PsdCheck.ToByte(a);
            }
            return outp;
        }

        private static void ComposeNode(float[] cR, float[] cG, float[] cB, float[] cA, PsdLayer l, int W, int H, float groupOpacity, bool includeHidden)
        {
            if (l == null) return;
            if (!includeHidden && !l.Visible) return;
            if (l.IsGroup)
            {
                float go = groupOpacity * (l.Opacity / 255f);
                if (l.Children != null)
                    for (int i = l.Children.Count - 1; i >= 0; i--)
                        ComposeNode(cR, cG, cB, cA, l.Children[i], W, H, go, includeHidden);
                return;
            }
            DrawLayer(cR, cG, cB, cA, l, W, H, groupOpacity);
        }

        // Canvas state is premultiplied (cR/cG/cB hold premultiplied color, cA holds alpha).
        private static void DrawLayer(float[] cR, float[] cG, float[] cB, float[] cA, PsdLayer l, int W, int H, float groupOpacity)
        {
            if (l.Rgba == null) return;
            int w = l.Right - l.Left, h = l.Bottom - l.Top;
            if (w <= 0 || h <= 0 || l.Rgba.Length != w * h * 4) return;
            float op = (l.Opacity / 255f) * groupOpacity;
            if (op <= 0) return;
            string key = l.BlendModeKey;
            bool normal = PsdBlend.IsNormal(key);
            var src = l.Rgba;
            for (int y = 0; y < h; y++)
            {
                int cy = l.Top + y;
                if (cy < 0 || cy >= H) continue;
                for (int x = 0; x < w; x++)
                {
                    int cx = l.Left + x;
                    if (cx < 0 || cx >= W) continue;
                    int si = (y * w + x) * 4;
                    float sa = (src[si + 3] / 255f) * op;
                    if (sa <= 0f) continue;
                    float sr = src[si] / 255f, sg = src[si + 1] / 255f, sb = src[si + 2] / 255f;
                    int idx = cy * W + cx;
                    float da = cA[idx];
                    float dr = da > 1e-6f ? cR[idx] / da : 0f;
                    float dg = da > 1e-6f ? cG[idx] / da : 0f;
                    float db = da > 1e-6f ? cB[idx] / da : 0f;
                    // W3C compositing with blend: Co = as*(1-ab)*Cs + as*ab*B(Cb,Cs) + (1-as)*cb  (premultiplied)
                    float oa = sa + da * (1f - sa);
                    double r, g, b;
                    if (normal || da <= 1e-6f)
                    {
                        r = sa * sr + (1.0 - sa) * cR[idx];
                        g = sa * sg + (1.0 - sa) * cG[idx];
                        b = sa * sb + (1.0 - sa) * cB[idx];
                    }
                    else
                    {
                        double br, bg, bb;
                        PsdBlend.BlendRgb(dr, dg, db, sr, sg, sb, key, out br, out bg, out bb);
                        r = sa * (1.0 - da) * sr + sa * da * br + (1.0 - sa) * cR[idx];
                        g = sa * (1.0 - da) * sg + sa * da * bg + (1.0 - sa) * cG[idx];
                        b = sa * (1.0 - da) * sb + sa * da * bb + (1.0 - sa) * cB[idx];
                    }
                    cA[idx] = oa;
                    cR[idx] = (float)r;
                    cG[idx] = (float)g;
                    cB[idx] = (float)b;
                }
            }
        }
    }
}
