// Binary helpers: big-endian reader/writer, PackBits RLE, ZIP (zlib/DeflateStream), text decoding (luni / CP936-GBK fallback).
using System;
using System.Collections.Generic;
using System.IO;
using System.IO.Compression;
using System.Text;

namespace Yuwanovo.MaskPainter.Psd
{
    /// <summary>Big-endian bounds-checked reader over a byte array.</summary>
    internal sealed class ByteReader
    {
        public readonly byte[] Data;
        public int Pos;
        public readonly int End;

        public ByteReader(byte[] data) : this(data, 0, data != null ? data.Length : 0) { }
        public ByteReader(byte[] data, int offset, int length)
        {
            Data = data ?? throw new ArgumentNullException(nameof(data));
            Pos = offset;
            End = offset + length;
            if (offset < 0 || length < 0 || End > data.Length) throw new PsdException("Invalid buffer slice.");
        }

        public int Remaining { get { return End - Pos; } }
        public bool Eof { get { return Pos >= End; } }

        private void Need(int n)
        {
            if (n < 0 || Pos + n > End) throw new PsdException("Unexpected end of PSD data (need " + n + " bytes at " + Pos + ", end " + End + ").");
        }

        public byte ReadU8() { Need(1); return Data[Pos++]; }
        public sbyte ReadS8() { Need(1); return (sbyte)Data[Pos++]; }
        public ushort ReadU16() { Need(2); int v = (Data[Pos] << 8) | Data[Pos + 1]; Pos += 2; return (ushort)v; }
        public short ReadS16() { return (short)ReadU16(); }
        public uint ReadU32() { Need(4); uint v = ((uint)Data[Pos] << 24) | ((uint)Data[Pos + 1] << 16) | ((uint)Data[Pos + 2] << 8) | Data[Pos + 3]; Pos += 4; return v; }
        public int ReadS32() { return (int)ReadU32(); }
        public long ReadS64() { Need(8); long hi = ReadS32(); long lo = (uint)ReadU32(); return (hi << 32) | lo; }
        public ulong ReadU64() { Need(8); ulong hi = ReadU32(); ulong lo = ReadU32(); return (hi << 32) | lo; }
        public float ReadF32()
        {
            Need(4);
            byte[] tmp = new byte[4];
            Buffer.BlockCopy(Data, Pos, tmp, 0, 4);
            Pos += 4;
            if (BitConverter.IsLittleEndian) Array.Reverse(tmp);
            return BitConverter.ToSingle(tmp, 0);
        }
        public double ReadF64()
        {
            Need(8);
            byte[] tmp = new byte[8];
            Buffer.BlockCopy(Data, Pos, tmp, 0, 8);
            Pos += 8;
            if (BitConverter.IsLittleEndian) Array.Reverse(tmp);
            return BitConverter.ToDouble(tmp, 0);
        }

        public byte[] ReadBytes(int n)
        {
            if (n < 0) throw new PsdException("Negative read length.");
            Need(n);
            var b = new byte[n];
            Buffer.BlockCopy(Data, Pos, b, 0, n);
            Pos += n;
            return b;
        }

        public byte[] ReadBytesAll()
        {
            return ReadBytes(Remaining);
        }

        public void Skip(long n)
        {
            if (n < 0 || Pos + n > End) throw new PsdException("Skip out of range.");
            Pos += (int)n;
        }

        public ByteReader Slice(int length)
        {
            if (length < 0) throw new PsdException("Negative slice length.");
            Need(length);
            var r = new ByteReader(Data, Pos, length);
            Pos += length;
            return r;
        }

        public ByteReader SliceRemaining()
        {
            return Slice(Remaining);
        }

        public string ReadAscii(int n)
        {
            var b = ReadBytes(n);
            return Encoding.ASCII.GetString(b);
        }

        public string ReadPascalString(int padding)
        {
            int len = ReadU8();
            var bytes = ReadBytes(len);
            int total = 1 + len;
            int pad = (padding - (total % padding)) % padding;
            if (pad > 0) Skip(Math.Min(pad, Remaining));
            return PsdText.DecodeLegacyName(bytes);
        }

        public byte[] ReadPascalBytes(int padding)
        {
            int len = ReadU8();
            var bytes = ReadBytes(len);
            int total = 1 + len;
            int pad = (padding - (total % padding)) % padding;
            if (pad > 0) Skip(Math.Min(pad, Remaining));
            return bytes;
        }
    }

    /// <summary>Big-endian writer over a MemoryStream.</summary>
    internal sealed class ByteWriter
    {
        public readonly MemoryStream Stream;
        public ByteWriter() { Stream = new MemoryStream(); }
        public ByteWriter(int capacity) { Stream = new MemoryStream(capacity); }

        public int Length { get { return (int)Stream.Length; } }
        public byte[] ToArray() { return Stream.ToArray(); }

        public void WriteU8(byte v) { Stream.WriteByte(v); }
        public void WriteS8(sbyte v) { Stream.WriteByte((byte)v); }
        public void WriteU16(ushort v) { Stream.WriteByte((byte)(v >> 8)); Stream.WriteByte((byte)v); }
        public void WriteS16(short v) { WriteU16((ushort)v); }
        public void WriteU32(uint v)
        {
            Stream.WriteByte((byte)(v >> 24)); Stream.WriteByte((byte)(v >> 16)); Stream.WriteByte((byte)(v >> 8)); Stream.WriteByte((byte)v);
        }
        public void WriteS32(int v) { WriteU32((uint)v); }
        public void WriteU64(ulong v) { WriteU32((uint)(v >> 32)); WriteU32((uint)v); }
        public void WriteBytes(byte[] b) { if (b != null && b.Length > 0) Stream.Write(b, 0, b.Length); }
        public void WriteBytes(byte[] b, int offset, int count) { if (count > 0) Stream.Write(b, offset, count); }
        public void WriteAscii(string s) { foreach (char c in s) Stream.WriteByte((byte)c); }
        public void WriteZeros(int n) { for (int i = 0; i < n; i++) Stream.WriteByte(0); }

        public void WriteU32At(int position, uint v)
        {
            long save = Stream.Position;
            Stream.Position = position;
            WriteU32(v);
            Stream.Position = save;
        }

        public void PadTo(int multiple)
        {
            int rem = Length % multiple;
            if (rem != 0) WriteZeros(multiple - rem);
        }

        /// <summary>Write a 4-byte length-prefixed block built by the callback. Padding is added inside the length.</summary>
        public void WriteLengthBlock(Action<ByteWriter> body, int padding = 1)
        {
            int lenPos = Length;
            WriteU32(0);
            int start = Length;
            body(this);
            int bodyLen = Length - start;
            if (padding > 1)
            {
                int rem = bodyLen % padding;
                if (rem != 0) WriteZeros(padding - rem);
                bodyLen = Length - start;
            }
            long save = Stream.Position;
            Stream.Position = lenPos;
            WriteU32((uint)bodyLen);
            Stream.Position = save;
        }
    }

    /// <summary>PackBits RLE codec (8-bit rows).</summary>
    internal static class PsdRle
    {
        /// <summary>Decode PackBits data for one row into dst[offset..offset+rowSize). Returns bytes written (may be &lt; rowSize if stream ended; remaining stays zero).</summary>
        public static void DecodeRow(byte[] src, ref int pos, int srcEnd, byte[] dst, int dstOffset, int rowSize)
        {
            int outPos = 0;
            int p = pos;
            while (outPos < rowSize && p < srcEnd)
            {
                int ctrl = (sbyte)src[p++];
                if (ctrl >= 0)
                {
                    int count = ctrl + 1;
                    int avail = srcEnd - p;
                    if (count > avail) count = avail;
                    if (count > rowSize - outPos) count = rowSize - outPos;
                    if (count > 0)
                    {
                        Buffer.BlockCopy(src, p, dst, dstOffset + outPos, count);
                        p += count;
                        outPos += count;
                    }
                }
                else if (ctrl != -128)
                {
                    int count = 1 - ctrl;
                    if (p >= srcEnd) break;
                    byte v = src[p++];
                    if (count > rowSize - outPos) count = rowSize - outPos;
                    for (int i = 0; i < count; i++) dst[dstOffset + outPos + i] = v;
                    outPos += count;
                }
            }
            pos = p;
        }

        /// <summary>Decode an RLE channel payload (row byte counts followed by row data). PSD RowCount = height (or height*channels for merged image data).</summary>
        public static byte[] DecodeStream(byte[] data, int offset, int length, int rowCount, int rowSize, bool largeCounts = false)
        {
            int countBytes = rowCount * (largeCounts ? 4 : 2);
            if (countBytes > length)
            {
                // Malformed: try to decode whatever rows are available (zero-fill missing rows).
                rowCount = Math.Max(0, length / (largeCounts ? 4 : 2));
                countBytes = rowCount * (largeCounts ? 4 : 2);
            }
            var rows = new int[rowCount];
            var r = new ByteReader(data, offset, length);
            for (int i = 0; i < rowCount; i++)
            {
                uint cnt = largeCounts ? r.ReadU32() : r.ReadU16();
                rows[i] = (int)Math.Min(cnt, (uint)int.MaxValue);
            }
            var dst = new byte[checked(rowCount * rowSize)];
            int dataStart = offset + countBytes;
            int dataEnd = offset + length;
            int pos = dataStart;
            for (int i = 0; i < rowCount; i++)
            {
                int rowEnd = Math.Min(dataEnd, pos + rows[i]);
                if (pos >= dataEnd) break;
                int p = pos;
                DecodeRow(data, ref p, rowEnd, dst, i * rowSize, rowSize);
                pos = rowEnd;
            }
            return dst;
        }

        /// <summary>Encode one row of PackBits (may expand slightly for incompressible data).</summary>
        public static byte[] EncodeRow(byte[] src, int offset, int length)
        {
            var outp = new List<byte>(length + length / 64 + 8);
            int i = 0;
            while (i < length)
            {
                // Look for a run of >= 3 equal bytes.
                int runStart = i;
                byte v = src[offset + i];
                int run = 1;
                while (i + run < length && src[offset + i + run] == v) run++;
                if (run >= 3)
                {
                    int n = Math.Min(run, 128);
                    outp.Add((byte)(1 - n));
                    outp.Add(v);
                    i += n;
                    continue;
                }
                // Literal run: collect until a run of >= 3 or 128 literals.
                int litStart = i;
                int litLen = 0;
                while (i < length && litLen < 128)
                {
                    // stop if next 3 bytes are equal (and we already have >=1 literal)
                    if (i + 2 < length && src[offset + i] == src[offset + i + 1] && src[offset + i] == src[offset + i + 2])
                        break;
                    i++;
                    litLen++;
                }
                if (litLen == 0)
                {
                    // Should not happen (run>=3 handled above), but be safe.
                    i = litStart + 1;
                    litLen = 1;
                }
                outp.Add((byte)(litLen - 1));
                for (int k = 0; k < litLen; k++) outp.Add(src[offset + litStart + k]);
            }
            return outp.ToArray();
        }

        /// <summary>Encode an 8-bit channel as an RLE payload: 2-byte big-endian row counts followed by row data.</summary>
        public static byte[] EncodeChannel(byte[] raw, int width, int height)
        {
            var rows = new byte[height][];
            var counts = new byte[height * 2];
            for (int y = 0; y < height; y++)
            {
                rows[y] = EncodeRow(raw, y * width, width);
                int c = rows[y].Length;
                if (c > 65535) throw new PsdException("RLE row too large for PSD (row length " + c + ").");
                counts[y * 2] = (byte)(c >> 8);
                counts[y * 2 + 1] = (byte)c;
            }
            int total = counts.Length;
            for (int y = 0; y < height; y++) total += rows[y].Length;
            var dst = new byte[total];
            Buffer.BlockCopy(counts, 0, dst, 0, counts.Length);
            int pos = counts.Length;
            for (int y = 0; y < height; y++)
            {
                Buffer.BlockCopy(rows[y], 0, dst, pos, rows[y].Length);
                pos += rows[y].Length;
            }
            return dst;
        }
    }

    /// <summary>ZIP (zlib / DeflateStream) helpers for PSD channel compression types 2 and 3.</summary>
    internal static class PsdZip
    {
        public static byte[] Decompress(byte[] data, int offset, int length, int expectedSize, bool withPrediction, int width, int height, int depth = 8)
        {
            if (length <= 0) return new byte[Math.Max(expectedSize, 0)];
            int start = offset;
            int len = length;
            // Strip a zlib header when present (CMF/FLG: CM=8, (CMF*256+FLG) % 31 == 0). PSD ZIP uses zlib streams.
            if (len >= 6 && (data[start] & 0x0F) == 8 && ((data[start] << 8) | data[start + 1]) % 31 == 0)
            {
                int hdr = 2;
                if ((data[start + 1] & 0x20) != 0) hdr += 4; // FDICT (rare; unsupported dictionary)
                start += hdr;
                len -= hdr + 4; // trailing Adler-32
                if (len < 0) len = 0;
            }
            byte[] raw;
            try
            {
                using (var ms = new MemoryStream(data, start, len, false))
                using (var ds = new DeflateStream(ms, CompressionMode.Decompress))
                using (var outMs = new MemoryStream(Math.Max(expectedSize, 1024)))
                {
                    var buf = new byte[81920];
                    int n;
                    while ((n = ds.Read(buf, 0, buf.Length)) > 0) outMs.Write(buf, 0, n);
                    raw = outMs.ToArray();
                }
            }
            catch (Exception e)
            {
                throw new PsdException("ZIP channel decompression failed: " + e.Message, e);
            }
            if (raw.Length < expectedSize)
            {
                var padded = new byte[expectedSize];
                Buffer.BlockCopy(raw, 0, padded, 0, raw.Length);
                raw = padded;
            }
            if (withPrediction)
            {
                // 16/32-bit: delta on 2/4-byte big-endian samples (row = width samples); 8-bit: delta on bytes.
                int bps = depth == 16 ? 2 : (depth == 32 ? 4 : 1);
                int rowSize = width * bps;
                for (int y = 0; y < height; y++)
                {
                    int basePos = y * rowSize;
                    if (basePos + rowSize > raw.Length) break;
                    if (bps == 1)
                    {
                        for (int x = 1; x < rowSize; x++)
                            raw[basePos + x] = (byte)(raw[basePos + x] + raw[basePos + x - 1]);
                    }
                    else if (bps == 2)
                    {
                        for (int x = 1; x < width; x++)
                        {
                            int cur = basePos + x * 2, prev = cur - 2;
                            int v = ((raw[cur] << 8) | raw[cur + 1]) + ((raw[prev] << 8) | raw[prev + 1]);
                            raw[cur] = (byte)(v >> 8);
                            raw[cur + 1] = (byte)v;
                        }
                    }
                    else
                    {
                        for (int x = 1; x < width; x++)
                        {
                            int cur = basePos + x * 4, prev = cur - 4;
                            uint a = ((uint)raw[cur] << 24) | ((uint)raw[cur + 1] << 16) | ((uint)raw[cur + 2] << 8) | raw[cur + 3];
                            uint b = ((uint)raw[prev] << 24) | ((uint)raw[prev + 1] << 16) | ((uint)raw[prev + 2] << 8) | raw[prev + 3];
                            uint v = a + b;
                            raw[cur] = (byte)(v >> 24); raw[cur + 1] = (byte)(v >> 16); raw[cur + 2] = (byte)(v >> 8); raw[cur + 3] = (byte)v;
                        }
                    }
                }
            }
            if (raw.Length > expectedSize)
            {
                var trimmed = new byte[expectedSize];
                Buffer.BlockCopy(raw, 0, trimmed, 0, expectedSize);
                return trimmed;
            }
            return raw;
        }
    }

    /// <summary>v0.12.13：16/32-bit channel helpers. Host document is 8-bit RGBA, so high-depth samples are quantized
    /// with documented rules: 16-bit round(v/257); 32-bit float clamp(0..1) → round(v*255) (no HDR tone-map / gamma change).</summary>
    internal static class PsdDepth
    {
        public static int BytesPerSample(int depth) { return depth == 16 ? 2 : (depth == 32 ? 4 : 1); }

        public static byte ToByte(byte[] data, int offset, int depth)
        {
            if (data == null || offset < 0 || offset >= data.Length) return 0;
            if (depth == 16)
            {
                if (offset + 1 >= data.Length) return 0;
                int v = (data[offset] << 8) | data[offset + 1];
                return (byte)((v + 128) / 257);
            }
            if (depth == 32)
            {
                if (offset + 3 >= data.Length) return 0;
                byte[] tmp = { data[offset + 3], data[offset + 2], data[offset + 1], data[offset] };
                float f = BitConverter.ToSingle(tmp, 0);
                if (float.IsNaN(f) || float.IsInfinity(f) || f <= 0f) return 0;
                if (f >= 1f) return 255;
                return (byte)(f * 255f + 0.5f);
            }
            return data[offset];
        }

        public static byte[] To8Bit(byte[] raw, int width, int height, int depth)
        {
            if (depth == 8) return raw;
            int bps = BytesPerSample(depth);
            int n = checked(width * height);
            var dst = new byte[n];
            for (int i = 0; i < n; i++) dst[i] = ToByte(raw, i * bps, depth);
            return dst;
        }

        /// <summary>Pick 2-byte vs 4-byte RLE row counts for 32-bit channels when a row can exceed 65535 bytes.</summary>
        public static bool LargeRleCounts(byte[] data, int offset, int length, int rowCount, int rowSize, int depth)
        {
            if (depth != 32) return false;
            if (rowSize > 65535) return true;
            if (rowCount <= 0 || length < 4 || offset < 0 || offset + 4 > data.Length) return false;
            int c2 = (data[offset] << 8) | data[offset + 1];
            int c4 = (data[offset] << 24) | (data[offset + 1] << 16) | (data[offset + 2] << 8) | data[offset + 3];
            int maxRow = rowSize + rowSize / 64 + 16;
            return c2 > maxRow && c4 <= maxRow;
        }
    }

    /// <summary>Layer name text handling: luni (UTF-16BE) preferred; legacy Pascal names decoded as UTF-8 when valid, else CP936/GBK (Chinese Windows), else Latin-1.</summary>
    public static class PsdText
    {
        private static Encoding _gbk;
        private static bool _gbkTried;

        private static Encoding GetGbk()
        {
            if (_gbkTried) return _gbk;
            _gbkTried = true;
            try
            {
                _gbk = Encoding.GetEncoding(936);
                return _gbk;
            }
            catch
            {
                // .NET Core/.NET 5+ needs CodePagesEncodingProvider; register it reflectively so the
                // same binary works in Unity/Mono (where CP936 is built in) and in .NET test harnesses.
                try
                {
                    var t = Type.GetType("System.Text.CodePagesEncodingProvider, System.Text.Encoding.CodePages", false);
                    if (t != null)
                    {
                        var inst = t.GetProperty("Instance", System.Reflection.BindingFlags.Public | System.Reflection.BindingFlags.Static);
                        var provider = inst != null ? inst.GetValue(null) as EncodingProvider : null;
                        if (provider != null)
                        {
                            Encoding.RegisterProvider(provider);
                            _gbk = Encoding.GetEncoding(936);
                            return _gbk;
                        }
                    }
                }
                catch { }
                try { _gbk = Encoding.GetEncoding("GBK"); } catch { _gbk = null; }
            }
            return _gbk;
        }

        /// <summary>Decode a legacy (Pascal) layer name: ASCII fast path; valid UTF-8 multibyte -> UTF-8; otherwise CP936/GBK; otherwise Latin-1.</summary>
        public static string DecodeLegacyName(byte[] bytes)
        {
            if (bytes == null || bytes.Length == 0) return "";
            bool ascii = true;
            for (int i = 0; i < bytes.Length; i++)
            {
                if (bytes[i] >= 0x80) { ascii = false; break; }
            }
            if (ascii) return Encoding.ASCII.GetString(bytes);
            if (IsValidUtf8(bytes)) return Encoding.UTF8.GetString(bytes);
            var gbk = GetGbk();
            if (gbk != null)
            {
                try { return gbk.GetString(bytes); } catch { }
            }
            return Encoding.GetEncoding(28591).GetString(bytes);
        }

        public static bool IsValidUtf8(byte[] b)
        {
            int i = 0;
            int n = b.Length;
            bool multi = false;
            while (i < n)
            {
                byte c = b[i];
                if (c < 0x80) { i++; continue; }
                int need;
                if ((c & 0xE0) == 0xC0) { need = 1; if (c < 0xC2) return false; }
                else if ((c & 0xF0) == 0xE0) { need = 2; }
                else if ((c & 0xF8) == 0xF0) { need = 3; if (c > 0xF4) return false; }
                else return false;
                if (i + need >= n) return false;
                for (int k = 1; k <= need; k++)
                {
                    if (i + k >= n) return false;
                    if ((b[i + k] & 0xC0) != 0x80) return false;
                }
                multi = true;
                i += need + 1;
            }
            return multi;
        }

        /// <summary>Decode luni block data: 4-byte character count + UTF-16BE chars (+ optional padding).</summary>
        public static string DecodeUnicodeName(byte[] data)
        {
            if (data == null || data.Length < 4) return null;
            int count = (data[0] << 24) | (data[1] << 16) | (data[2] << 8) | data[3];
            if (count < 0 || count > 65535) return null;
            int bytes = count * 2;
            if (4 + bytes > data.Length) bytes = data.Length - 4;
            return Encoding.BigEndianUnicode.GetString(data, 4, bytes);
        }

        /// <summary>Encode a legacy Pascal name (max 255 bytes): ASCII when possible, else CP936 (GBK) when losslessly encodable, else UTF-8.</summary>
        public static byte[] EncodeLegacyName(string name)
        {
            if (string.IsNullOrEmpty(name)) return Array.Empty<byte>();
            bool ascii = true;
            foreach (char c in name) if (c >= 0x80) { ascii = false; break; }
            byte[] bytes;
            if (ascii)
            {
                bytes = Encoding.ASCII.GetBytes(name);
            }
            else
            {
                var gbk = GetGbk();
                bytes = null;
                if (gbk != null)
                {
                    try
                    {
                        var cand = gbk.GetBytes(name);
                        if (gbk.GetString(cand) == name) bytes = cand;
                    }
                    catch { }
                }
                if (bytes == null) bytes = Encoding.UTF8.GetBytes(name);
            }
            if (bytes.Length > 255)
            {
                // Truncate on a character boundary using the same encoding, so no multi-byte
                // sequence is ever split. (luni carries the full name.)
                var enc = ascii ? Encoding.ASCII : (GetGbk() ?? Encoding.UTF8);
                var sb = new List<byte>(256);
                foreach (char c in name)
                {
                    byte[] cb;
                    try { cb = enc.GetBytes(new[] { c }); } catch { cb = Encoding.UTF8.GetBytes(new[] { c }); }
                    if (sb.Count + cb.Length > 255) break;
                    sb.AddRange(cb);
                }
                bytes = sb.ToArray();
            }
            return bytes;
        }

        /// <summary>UTF-16BE encode with 4-byte character count (luni payload).</summary>
        public static byte[] EncodeUnicodeName(string name)
        {
            if (name == null) name = "";
            var chars = name.ToCharArray();
            var w = new ByteWriter(4 + chars.Length * 2 + 2);
            w.WriteU32((uint)chars.Length);
            foreach (char c in chars)
            {
                w.WriteU16(c);
            }
            // PS pads luni to 4 bytes (payload length multiple of 4); padding is not counted in char count.
            w.PadTo(4);
            return w.ToArray();
        }
    }
}
