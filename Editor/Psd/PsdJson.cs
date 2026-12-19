// Minimal dependency-free JSON reader/writer (used for the RealTimeMaskPainter base-marker
// Image Resource 0x4D50 and for the MetadataJson round-trip). No System.Text.Json dependency,
// so the same source compiles in Unity / netstandard2.1.
using System;
using System.Collections.Generic;
using System.Globalization;
using System.Text;

namespace Yuwanovo.MaskPainter.Psd
{
    public enum PsdJsonKind { Null, Bool, Number, String, Array, Object }

    public sealed class PsdJsonValue
    {
        public PsdJsonKind Kind;
        public bool BoolValue;
        public double NumberValue;
        public string StringValue;
        public List<PsdJsonValue> Items;
        public List<KeyValuePair<string, PsdJsonValue>> Properties;

        public static PsdJsonValue Null() { return new PsdJsonValue { Kind = PsdJsonKind.Null }; }
        public static PsdJsonValue Bool(bool v) { return new PsdJsonValue { Kind = PsdJsonKind.Bool, BoolValue = v }; }
        public static PsdJsonValue Number(double v) { return new PsdJsonValue { Kind = PsdJsonKind.Number, NumberValue = v }; }
        public static PsdJsonValue Str(string v) { return new PsdJsonValue { Kind = PsdJsonKind.String, StringValue = v ?? "" }; }
        public static PsdJsonValue Array() { return new PsdJsonValue { Kind = PsdJsonKind.Array, Items = new List<PsdJsonValue>() }; }
        public static PsdJsonValue Object() { return new PsdJsonValue { Kind = PsdJsonKind.Object, Properties = new List<KeyValuePair<string, PsdJsonValue>>() }; }

        public PsdJsonValue Get(string key)
        {
            if (Kind != PsdJsonKind.Object || Properties == null) return null;
            for (int i = 0; i < Properties.Count; i++)
                if (Properties[i].Key == key) return Properties[i].Value;
            return null;
        }

        public PsdJsonValue Set(string key, PsdJsonValue value)
        {
            if (Kind != PsdJsonKind.Object) throw new InvalidOperationException("Not an object.");
            for (int i = 0; i < Properties.Count; i++)
            {
                if (Properties[i].Key == key) { Properties[i] = new KeyValuePair<string, PsdJsonValue>(key, value); return this; }
            }
            Properties.Add(new KeyValuePair<string, PsdJsonValue>(key, value));
            return this;
        }

        public string AsString(string fallback = null)
        {
            if (Kind == PsdJsonKind.String) return StringValue;
            return fallback;
        }

        public double AsNumber(double fallback = 0)
        {
            if (Kind == PsdJsonKind.Number) return NumberValue;
            return fallback;
        }

        public int AsInt(int fallback = 0)
        {
            if (Kind == PsdJsonKind.Number) return (int)Math.Round(NumberValue);
            return fallback;
        }

        public string ToJson(bool indent = false)
        {
            var sb = new StringBuilder();
            WriteTo(sb, indent, 0);
            return sb.ToString();
        }

        private static void WriteString(StringBuilder sb, string s)
        {
            sb.Append('"');
            foreach (char c in s)
            {
                switch (c)
                {
                    case '"': sb.Append("\\\""); break;
                    case '\\': sb.Append("\\\\"); break;
                    case '\b': sb.Append("\\b"); break;
                    case '\f': sb.Append("\\f"); break;
                    case '\n': sb.Append("\\n"); break;
                    case '\r': sb.Append("\\r"); break;
                    case '\t': sb.Append("\\t"); break;
                    default:
                        if (c < 0x20) sb.Append("\\u").Append(((int)c).ToString("x4", CultureInfo.InvariantCulture));
                        else sb.Append(c);
                        break;
                }
            }
            sb.Append('"');
        }

        private void WriteTo(StringBuilder sb, bool indent, int depth)
        {
            switch (Kind)
            {
                case PsdJsonKind.Null: sb.Append("null"); break;
                case PsdJsonKind.Bool: sb.Append(BoolValue ? "true" : "false"); break;
                case PsdJsonKind.Number:
                    if (double.IsNaN(NumberValue) || double.IsInfinity(NumberValue)) sb.Append("null");
                    else if (Math.Abs(NumberValue - Math.Round(NumberValue)) < 1e-9 && Math.Abs(NumberValue) < 1e15)
                        sb.Append(((long)Math.Round(NumberValue)).ToString(CultureInfo.InvariantCulture));
                    else sb.Append(NumberValue.ToString("R", CultureInfo.InvariantCulture));
                    break;
                case PsdJsonKind.String: WriteString(sb, StringValue ?? ""); break;
                case PsdJsonKind.Array:
                    sb.Append('[');
                    if (Items != null)
                    {
                        for (int i = 0; i < Items.Count; i++)
                        {
                            if (i > 0) sb.Append(',');
                            if (indent) { sb.Append('\n'); sb.Append(' ', (depth + 1) * 2); }
                            (Items[i] ?? Null()).WriteTo(sb, indent, depth + 1);
                        }
                        if (indent && Items.Count > 0) { sb.Append('\n'); sb.Append(' ', depth * 2); }
                    }
                    sb.Append(']');
                    break;
                case PsdJsonKind.Object:
                    sb.Append('{');
                    if (Properties != null)
                    {
                        bool first = true;
                        foreach (var kv in Properties)
                        {
                            if (!first) sb.Append(',');
                            first = false;
                            if (indent) { sb.Append('\n'); sb.Append(' ', (depth + 1) * 2); }
                            WriteString(sb, kv.Key);
                            sb.Append(indent ? ": " : ":");
                            (kv.Value ?? Null()).WriteTo(sb, indent, depth + 1);
                        }
                        if (indent && Properties.Count > 0) { sb.Append('\n'); sb.Append(' ', depth * 2); }
                    }
                    sb.Append('}');
                    break;
            }
        }
    }

    /// <summary>Small recursive-descent JSON parser.</summary>
    public static class PsdJson
    {
        public static bool TryParse(string text, out PsdJsonValue value, out string error)
        {
            value = null;
            error = null;
            if (text == null) { error = "null input"; return false; }
            try
            {
                int pos = 0;
                value = ParseValue(text, ref pos);
                SkipWs(text, ref pos);
                if (pos != text.Length) { error = "trailing characters at " + pos; return false; }
                return true;
            }
            catch (Exception e)
            {
                error = e.Message;
                value = null;
                return false;
            }
        }

        public static PsdJsonValue Parse(string text)
        {
            if (!TryParse(text, out var v, out var err)) throw new FormatException("Invalid JSON: " + err);
            return v;
        }

        private static void SkipWs(string s, ref int pos)
        {
            while (pos < s.Length)
            {
                char c = s[pos];
                if (c == ' ' || c == '\t' || c == '\n' || c == '\r' || c == '\uFEFF') pos++;
                else break;
            }
        }

        private static PsdJsonValue ParseValue(string s, ref int pos)
        {
            SkipWs(s, ref pos);
            if (pos >= s.Length) throw new FormatException("unexpected end");
            char c = s[pos];
            switch (c)
            {
                case '{': return ParseObject(s, ref pos);
                case '[': return ParseArray(s, ref pos);
                case '"': return PsdJsonValue.Str(ParseString(s, ref pos));
                case 't':
                    Expect(s, ref pos, "true"); return PsdJsonValue.Bool(true);
                case 'f':
                    Expect(s, ref pos, "false"); return PsdJsonValue.Bool(false);
                case 'n':
                    Expect(s, ref pos, "null"); return PsdJsonValue.Null();
                default:
                    if (c == '-' || (c >= '0' && c <= '9')) return ParseNumber(s, ref pos);
                    throw new FormatException("unexpected char '" + c + "' at " + pos);
            }
        }

        private static void Expect(string s, ref int pos, string token)
        {
            if (pos + token.Length > s.Length || string.CompareOrdinal(s, pos, token, 0, token.Length) != 0)
                throw new FormatException("expected " + token + " at " + pos);
            pos += token.Length;
        }

        private static PsdJsonValue ParseObject(string s, ref int pos)
        {
            var obj = PsdJsonValue.Object();
            pos++; // {
            SkipWs(s, ref pos);
            if (pos < s.Length && s[pos] == '}') { pos++; return obj; }
            while (true)
            {
                SkipWs(s, ref pos);
                if (pos >= s.Length || s[pos] != '"') throw new FormatException("expected key at " + pos);
                string key = ParseString(s, ref pos);
                SkipWs(s, ref pos);
                if (pos >= s.Length || s[pos] != ':') throw new FormatException("expected ':' at " + pos);
                pos++;
                var val = ParseValue(s, ref pos);
                obj.Properties.Add(new KeyValuePair<string, PsdJsonValue>(key, val));
                SkipWs(s, ref pos);
                if (pos >= s.Length) throw new FormatException("unterminated object");
                if (s[pos] == ',') { pos++; continue; }
                if (s[pos] == '}') { pos++; return obj; }
                throw new FormatException("expected ',' or '}' at " + pos);
            }
        }

        private static PsdJsonValue ParseArray(string s, ref int pos)
        {
            var arr = PsdJsonValue.Array();
            pos++; // [
            SkipWs(s, ref pos);
            if (pos < s.Length && s[pos] == ']') { pos++; return arr; }
            while (true)
            {
                arr.Items.Add(ParseValue(s, ref pos));
                SkipWs(s, ref pos);
                if (pos >= s.Length) throw new FormatException("unterminated array");
                if (s[pos] == ',') { pos++; continue; }
                if (s[pos] == ']') { pos++; return arr; }
                throw new FormatException("expected ',' or ']' at " + pos);
            }
        }

        private static string ParseString(string s, ref int pos)
        {
            pos++; // opening quote
            var sb = new StringBuilder();
            while (pos < s.Length)
            {
                char c = s[pos++];
                if (c == '"') return sb.ToString();
                if (c != '\\') { sb.Append(c); continue; }
                if (pos >= s.Length) throw new FormatException("bad escape");
                char e = s[pos++];
                switch (e)
                {
                    case '"': sb.Append('"'); break;
                    case '\\': sb.Append('\\'); break;
                    case '/': sb.Append('/'); break;
                    case 'b': sb.Append('\b'); break;
                    case 'f': sb.Append('\f'); break;
                    case 'n': sb.Append('\n'); break;
                    case 'r': sb.Append('\r'); break;
                    case 't': sb.Append('\t'); break;
                    case 'u':
                        if (pos + 4 > s.Length) throw new FormatException("bad unicode escape");
                        sb.Append((char)int.Parse(s.Substring(pos, 4), NumberStyles.HexNumber, CultureInfo.InvariantCulture));
                        pos += 4;
                        break;
                    default: throw new FormatException("bad escape \\" + e);
                }
            }
            throw new FormatException("unterminated string");
        }

        private static PsdJsonValue ParseNumber(string s, ref int pos)
        {
            int start = pos;
            if (s[pos] == '-') pos++;
            while (pos < s.Length && ((s[pos] >= '0' && s[pos] <= '9') || s[pos] == '.' || s[pos] == 'e' || s[pos] == 'E' || s[pos] == '+' || s[pos] == '-')) pos++;
            string token = s.Substring(start, pos - start);
            if (!double.TryParse(token, NumberStyles.Float, CultureInfo.InvariantCulture, out double d))
                throw new FormatException("bad number '" + token + "'");
            return PsdJsonValue.Number(d);
        }
    }
}
