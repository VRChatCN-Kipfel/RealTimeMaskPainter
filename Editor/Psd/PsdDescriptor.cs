// Photoshop Action Descriptor parser (used by lfx2/lmfx layer effects, SoCo/GdFl/PtFl fills,
// CgEd brightness/contrast, vibA vibrance). Format: Adobe PSD spec "Descriptor structure".
using System;
using System.Collections.Generic;
using System.Text;

namespace Yuwanovo.MaskPainter.Psd
{
    public sealed class PsdDescriptor
    {
        public string Name = "";
        public string ClassId = "";
        public readonly List<KeyValuePair<string, PsdValue>> Properties = new List<KeyValuePair<string, PsdValue>>();

        public PsdValue Get(string key)
        {
            for (int i = 0; i < Properties.Count; i++)
                if (Properties[i].Key == key) return Properties[i].Value;
            return null;
        }

        public bool Has(string key) { return Get(key) != null; }

        public double GetDouble(string key, double fallback = 0)
        {
            var v = Get(key);
            if (v == null) return fallback;
            if (v.Kind == PsdValueKind.Number) return v.Num;
            if (v.Kind == PsdValueKind.Unit) return v.Num;
            if (v.Kind == PsdValueKind.Integer) return v.Long;
            if (v.Kind == PsdValueKind.Bool) return v.Bool ? 1 : 0;
            return fallback;
        }

        public int GetInt(string key, int fallback = 0)
        {
            var v = Get(key);
            if (v == null) return fallback;
            if (v.Kind == PsdValueKind.Number) return (int)Math.Round(v.Num);
            if (v.Kind == PsdValueKind.Unit) return (int)Math.Round(v.Num);
            if (v.Kind == PsdValueKind.Integer) return (int)v.Long;
            if (v.Kind == PsdValueKind.Bool) return v.Bool ? 1 : 0;
            return fallback;
        }

        public bool GetBool(string key, bool fallback = false)
        {
            var v = Get(key);
            if (v == null) return fallback;
            if (v.Kind == PsdValueKind.Bool) return v.Bool;
            if (v.Kind == PsdValueKind.Integer) return v.Long != 0;
            if (v.Kind == PsdValueKind.Number) return v.Num != 0;
            return fallback;
        }

        public string GetEnum(string key, string fallback = null)
        {
            var v = Get(key);
            if (v == null) return fallback;
            if (v.Kind == PsdValueKind.Enum) return v.EnumValue;
            if (v.Kind == PsdValueKind.String) return v.Str;
            return fallback;
        }

        public string GetString(string key, string fallback = null)
        {
            var v = Get(key);
            if (v == null) return fallback;
            if (v.Kind == PsdValueKind.String) return v.Str;
            return fallback;
        }

        public PsdDescriptor GetDesc(string key)
        {
            var v = Get(key);
            if (v != null && v.Kind == PsdValueKind.Object) return v.Desc;
            return null;
        }

        public List<PsdValue> GetList(string key)
        {
            var v = Get(key);
            if (v != null && v.Kind == PsdValueKind.List) return v.List;
            return null;
        }

        public string Dump(int depth = 0, int maxDepth = 5)
        {
            var sb = new StringBuilder();
            DumpTo(sb, depth, maxDepth);
            return sb.ToString();
        }

        internal void DumpTo(StringBuilder sb, int depth, int maxDepth)
        {
            if (depth > maxDepth) { sb.Append("..."); return; }
            sb.Append("{").Append(ClassId).Append("|");
            for (int i = 0; i < Properties.Count; i++)
            {
                if (i > 0) sb.Append(", ");
                sb.Append(Properties[i].Key).Append("=");
                Properties[i].Value.DumpTo(sb, depth + 1, maxDepth);
            }
            sb.Append("}");
        }
    }

    public enum PsdValueKind { Unknown, Object, List, Number, Unit, Integer, Bool, String, Enum, Raw, Class, Alias }

    public sealed class PsdValue
    {
        public PsdValueKind Kind = PsdValueKind.Unknown;
        public PsdDescriptor Desc;
        public List<PsdValue> List;
        public double Num;
        public long Long;
        public bool Bool;
        public string Str;
        public string EnumType;
        public string EnumValue;
        public byte[] Raw;
        public string UnitName;
        public string ClassName;
        public string ClassIdStr;

        public void DumpTo(StringBuilder sb, int depth, int maxDepth)
        {
            if (depth > maxDepth) { sb.Append("..."); return; }
            switch (Kind)
            {
                case PsdValueKind.Object: Desc.DumpTo(sb, depth, maxDepth); break;
                case PsdValueKind.List:
                    sb.Append("[");
                    for (int i = 0; i < List.Count; i++)
                    {
                        if (i > 0) sb.Append(", ");
                        List[i].DumpTo(sb, depth + 1, maxDepth);
                    }
                    sb.Append("]");
                    break;
                case PsdValueKind.Number:
                case PsdValueKind.Unit:
                    sb.Append(Num.ToString("0.###", System.Globalization.CultureInfo.InvariantCulture));
                    if (Kind == PsdValueKind.Unit) sb.Append(UnitName);
                    break;
                case PsdValueKind.Integer: sb.Append(Long); break;
                case PsdValueKind.Bool: sb.Append(Bool ? "true" : "false"); break;
                case PsdValueKind.String: sb.Append('"').Append(Str).Append('"'); break;
                case PsdValueKind.Enum: sb.Append(EnumType).Append(':').Append(EnumValue); break;
                case PsdValueKind.Raw: sb.Append("<raw ").Append(Raw != null ? Raw.Length : 0).Append(">"); break;
                default: sb.Append("<?>"); break;
            }
        }
    }

    internal static class PsdDescriptorParser
    {
        private static readonly string[] TermKeys = { "null", "obj ", "Objc", "VlLs", "doub", "UntF", "TEXT", "enum", "long", "comp", "bool", "GlbO", "type", "GlbC", "alis", "tdta", "ObAr", "Pth ", "prop", "Clss", "Enmr", "rele", "Idnt", "indx", "name", "UnFl", "ObAr" };

        /// <summary>Parse a descriptor block from a tagged block. Handles DescriptorBlock (version u32 = 16 + descriptor),
        /// DescriptorBlock2 (version u32 + data_version u32 = 16 + descriptor) and a bare descriptor.</summary>
        public static PsdDescriptor ParseBlock(byte[] data)
        {
            if (data == null || data.Length < 8) throw new PsdException("Descriptor block too short.");
            var r = new ByteReader(data);
            // DescriptorBlock2: version=1 (or other small), data_version=16.
            // DescriptorBlock: version=16, then descriptor starts with unicode name (u32 char count).
            uint first = r.ReadU32();
            if (first == 16)
            {
                // Could be DescriptorBlock (version 16) or DescriptorBlock2 whose version happens to be 16.
                // DescriptorBlock2 with version 16 is not produced by PS; treat as DescriptorBlock.
                return ReadDescriptor(r);
            }
            if (r.Remaining >= 4)
            {
                uint second = r.ReadU32();
                if (second == 16) return ReadDescriptor(r);
                // Maybe a bare descriptor: rewind.
                r = new ByteReader(data);
                return ReadDescriptor(r);
            }
            throw new PsdException("Unrecognised descriptor block header.");
        }

        public static PsdDescriptor ReadDescriptor(ByteReader r)
        {
            var d = new PsdDescriptor();
            d.Name = ReadUnicodeString(r);
            d.ClassId = ReadLengthAndKey(r);
            uint count = r.ReadU32();
            if (count > 100000) throw new PsdException("Descriptor item count too large: " + count);
            for (uint i = 0; i < count; i++)
            {
                string key = ReadLengthAndKey(r);
                string type = r.ReadAscii(4);
                var val = ReadValue(r, type);
                d.Properties.Add(new KeyValuePair<string, PsdValue>(key, val));
            }
            return d;
        }

        private static string ReadUnicodeString(ByteReader r)
        {
            uint chars = r.ReadU32();
            if (chars > 1000000) throw new PsdException("Unicode string too long: " + chars);
            int bytes = (int)chars * 2;
            var b = r.ReadBytes(bytes);
            return Encoding.BigEndianUnicode.GetString(b);
        }

        private static string ReadLengthAndKey(ByteReader r)
        {
            uint len = r.ReadU32();
            if (len == 0) return r.ReadAscii(4);
            if (len > 1024) throw new PsdException("Descriptor key too long: " + len);
            return r.ReadAscii((int)len);
        }

        private static PsdValue ReadValue(ByteReader r, string type)
        {
            switch (type)
            {
                case "Objc":
                case "GlbO":
                case "Clss":
                    return new PsdValue { Kind = PsdValueKind.Object, Desc = ReadDescriptor(r) };
                case "type":
                    {
                        var v = new PsdValue { Kind = PsdValueKind.Class };
                        v.ClassName = ReadUnicodeString(r);
                        v.ClassIdStr = ReadLengthAndKey(r);
                        return v;
                    }
                case "VlLs":
                    {
                        uint count = r.ReadU32();
                        if (count > 100000) throw new PsdException("Descriptor list too large: " + count);
                        var list = new List<PsdValue>((int)count);
                        for (uint i = 0; i < count; i++)
                        {
                            string t = r.ReadAscii(4);
                            list.Add(ReadValue(r, t));
                        }
                        return new PsdValue { Kind = PsdValueKind.List, List = list };
                    }
                case "doub":
                    return new PsdValue { Kind = PsdValueKind.Number, Num = r.ReadF64() };
                case "UntF":
                    {
                        string unit = r.ReadAscii(4);
                        double num = r.ReadF64();
                        return new PsdValue { Kind = PsdValueKind.Unit, Num = num, UnitName = unit };
                    }
                case "UnFl":
                    {
                        // rare: unit float list? Treat as number with unit.
                        string unit = r.ReadAscii(4);
                        double num = r.ReadF64();
                        return new PsdValue { Kind = PsdValueKind.Unit, Num = num, UnitName = unit };
                    }
                case "TEXT":
                    return new PsdValue { Kind = PsdValueKind.String, Str = ReadUnicodeString(r) };
                case "enum":
                    {
                        string enumType = ReadLengthAndKey(r);
                        string enumVal = ReadLengthAndKey(r);
                        return new PsdValue { Kind = PsdValueKind.Enum, EnumType = enumType, EnumValue = enumVal };
                    }
                case "long":
                    return new PsdValue { Kind = PsdValueKind.Integer, Long = r.ReadS32() };
                case "comp":
                    return new PsdValue { Kind = PsdValueKind.Integer, Long = r.ReadS64() };
                case "bool":
                    return new PsdValue { Kind = PsdValueKind.Bool, Bool = r.ReadU8() != 0 };
                case "alis":
                    {
                        uint len = r.ReadU32();
                        if (len > 10_000_000) throw new PsdException("Alias too long.");
                        return new PsdValue { Kind = PsdValueKind.Alias, Raw = r.ReadBytes((int)len) };
                    }
                case "tdta":
                    {
                        uint len = r.ReadU32();
                        if (len > 200_000_000) throw new PsdException("Raw data too long.");
                        return new PsdValue { Kind = PsdValueKind.Raw, Raw = r.ReadBytes((int)len) };
                    }
                case "Pth ":
                    {
                        // Path: u16 record count, then records; skip conservatively (not used by effects/fills).
                        int count = r.ReadU16();
                        for (int i = 0; i < count; i++)
                        {
                            int selector = r.ReadU16();
                            switch (selector)
                            {
                                case 0: r.Skip(4); break;
                                case 1: case 2: case 5: r.Skip(8); break;
                                case 3: case 4: r.Skip(4); break;
                                case 6: r.Skip(24); break;
                                case 7: case 8: r.Skip(4); break;
                                default: throw new PsdException("Unsupported path selector " + selector);
                            }
                        }
                        return new PsdValue { Kind = PsdValueKind.Raw, Raw = Array.Empty<byte>() };
                    }
                case "prop":
                    {
                        var v = new PsdValue { Kind = PsdValueKind.Raw };
                        ReadLengthAndKey(r); // class name
                        ReadLengthAndKey(r); // key id
                        v.Raw = Array.Empty<byte>();
                        return v;
                    }
                case "Enmr":
                    {
                        ReadLengthAndKey(r); ReadLengthAndKey(r); ReadLengthAndKey(r); ReadLengthAndKey(r);
                        return new PsdValue { Kind = PsdValueKind.Raw, Raw = Array.Empty<byte>() };
                    }
                case "rele":
                    {
                        ReadLengthAndKey(r); ReadLengthAndKey(r); ReadLengthAndKey(r);
                        return new PsdValue { Kind = PsdValueKind.Raw, Raw = Array.Empty<byte>() };
                    }
                case "Idnt":
                    r.Skip(4);
                    return new PsdValue { Kind = PsdValueKind.Raw, Raw = Array.Empty<byte>() };
                case "indx":
                    r.Skip(4);
                    return new PsdValue { Kind = PsdValueKind.Raw, Raw = Array.Empty<byte>() };
                case "name":
                    ReadUnicodeString(r);
                    return new PsdValue { Kind = PsdValueKind.Raw, Raw = Array.Empty<byte>() };
                default:
                    throw new PsdException("Unsupported descriptor value type '" + type + "'.");
            }
        }
    }
}
