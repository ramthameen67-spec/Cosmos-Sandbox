using System;
using System.Collections;
using System.Collections.Generic;
using System.Globalization;
using System.Text;

namespace Cosmos.Simulation.Persistence
{
    /// <summary>
    /// Small strict JSON reader/writer (objects, arrays, strings, numbers, booleans, null). Written here so saves need no
    /// Unity APIs (testable outside the editor), keep full double precision, and a damaged file cannot blow the stack.
    /// </summary>
    public static class Json
    {
        const int MaxDepth = 32;
        static readonly CultureInfo Inv = CultureInfo.InvariantCulture;

        public static string Write(object value)
        {
            StringBuilder sb = new StringBuilder(4096);
            WriteValue(sb, value, 0);
            return sb.ToString();
        }

        static void WriteValue(StringBuilder sb, object v, int depth)
        {
            if (depth > MaxDepth) throw new FormatException("JSON nesting too deep.");
            if (v == null) sb.Append("null");
            else if (v is string) WriteString(sb, (string)v);
            else if (v is bool) sb.Append((bool)v ? "true" : "false");
            else if (v is double)
            {
                double d = (double)v;
                if (double.IsNaN(d) || double.IsInfinity(d)) sb.Append("null");
                else sb.Append(d.ToString("G17", Inv));
            }
            else if (v is float)
            {
                float f = (float)v;
                if (float.IsNaN(f) || float.IsInfinity(f)) sb.Append("null");
                else sb.Append(f.ToString("G9", Inv));
            }
            else if (v is int) sb.Append(((int)v).ToString(Inv));
            else if (v is IDictionary<string, object>)
            {
                sb.Append('{');
                bool first = true;
                foreach (KeyValuePair<string, object> kv in (IDictionary<string, object>)v)
                {
                    if (!first) sb.Append(',');
                    first = false;
                    WriteString(sb, kv.Key);
                    sb.Append(':');
                    WriteValue(sb, kv.Value, depth + 1);
                }
                sb.Append('}');
            }
            else if (v is IEnumerable)
            {
                sb.Append('[');
                bool first = true;
                foreach (object item in (IEnumerable)v)
                {
                    if (!first) sb.Append(',');
                    first = false;
                    WriteValue(sb, item, depth + 1);
                }
                sb.Append(']');
            }
            else throw new FormatException("Unsupported value of type " + v.GetType().Name);
        }

        static void WriteString(StringBuilder sb, string s)
        {
            sb.Append('"');
            for (int i = 0; i < s.Length; i++)
            {
                char c = s[i];
                if (c == '"') sb.Append("\\\"");
                else if (c == '\\') sb.Append("\\\\");
                else if (c == '\n') sb.Append("\\n");
                else if (c == '\r') sb.Append("\\r");
                else if (c == '\t') sb.Append("\\t");
                else if (c < 32 || char.IsSurrogate(c)) sb.Append("\\u").Append(((int)c).ToString("x4"));
                else sb.Append(c);
            }
            sb.Append('"');
        }

        /// <summary>Returns Dictionary&lt;string,object&gt;, List&lt;object&gt;, string, double, bool or null. Throws FormatException.</summary>
        public static object Parse(string text)
        {
            if (text == null) throw new FormatException("No data.");
            int i = 0;
            object value = ParseValue(text, ref i, 0);
            SkipSpace(text, ref i);
            if (i != text.Length) throw new FormatException("Unexpected data after the document.");
            return value;
        }

        static void SkipSpace(string s, ref int i)
        {
            while (i < s.Length && (s[i] == ' ' || s[i] == '\t' || s[i] == '\r' || s[i] == '\n')) i++;
        }

        static char Peek(string s, ref int i)
        {
            SkipSpace(s, ref i);
            if (i >= s.Length) throw new FormatException("Unexpected end of data.");
            return s[i];
        }

        static void Expect(string s, ref int i, char c)
        {
            if (Peek(s, ref i) != c) throw new FormatException("Expected '" + c + "' at position " + i + ".");
            i++;
        }

        static object ParseValue(string s, ref int i, int depth)
        {
            if (depth > MaxDepth) throw new FormatException("JSON nesting too deep.");
            char c = Peek(s, ref i);
            if (c == '{')
            {
                i++;
                Dictionary<string, object> map = new Dictionary<string, object>();
                if (Peek(s, ref i) == '}') { i++; return map; }
                while (true)
                {
                    if (Peek(s, ref i) != '"') throw new FormatException("Expected a property name at position " + i + ".");
                    string key = ParseString(s, ref i);
                    Expect(s, ref i, ':');
                    map[key] = ParseValue(s, ref i, depth + 1);
                    if (Peek(s, ref i) == ',') { i++; continue; }
                    Expect(s, ref i, '}');
                    return map;
                }
            }
            if (c == '[')
            {
                i++;
                List<object> list = new List<object>();
                if (Peek(s, ref i) == ']') { i++; return list; }
                while (true)
                {
                    list.Add(ParseValue(s, ref i, depth + 1));
                    if (Peek(s, ref i) == ',') { i++; continue; }
                    Expect(s, ref i, ']');
                    return list;
                }
            }
            if (c == '"') return ParseString(s, ref i);
            if (string.CompareOrdinal(s, i, "true", 0, 4) == 0) { i += 4; return true; }
            if (string.CompareOrdinal(s, i, "false", 0, 5) == 0) { i += 5; return false; }
            if (string.CompareOrdinal(s, i, "null", 0, 4) == 0) { i += 4; return null; }
            int start = i;
            while (i < s.Length && (char.IsDigit(s[i]) || s[i] == '-' || s[i] == '+' || s[i] == '.' || s[i] == 'e' || s[i] == 'E')) i++;
            double d;
            if (i == start || !double.TryParse(s.Substring(start, i - start), NumberStyles.Float, Inv, out d))
                throw new FormatException("Invalid value at position " + start + ".");
            return d;
        }

        static string ParseString(string s, ref int i)
        {
            i++;   // opening quote
            StringBuilder sb = new StringBuilder();
            while (i < s.Length)
            {
                char c = s[i++];
                if (c == '"') return sb.ToString();
                if (c != '\\') { sb.Append(c); continue; }
                if (i >= s.Length) break;
                char e = s[i++];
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
                        int code;
                        if (i + 4 > s.Length || !int.TryParse(s.Substring(i, 4), NumberStyles.HexNumber, Inv, out code))
                            throw new FormatException("Bad \\u escape.");
                        sb.Append((char)code);
                        i += 4;
                        break;
                    default: throw new FormatException("Unknown escape \\" + e + ".");
                }
            }
            throw new FormatException("Unterminated string.");
        }
    }
}
