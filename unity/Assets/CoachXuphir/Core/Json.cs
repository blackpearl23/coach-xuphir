using System;
using System.Collections;
using System.Collections.Generic;
using System.Globalization;
using System.Text;

namespace CoachXuphir.Core
{
    /// <summary>
    /// Parser/penulis JSON kecil tanpa dependensi. Objek -> Dictionary&lt;string, object&gt;,
    /// array -> List&lt;object&gt;, angka -> double, plus string/bool/null.
    /// </summary>
    public static class Json
    {
        public static object Parse(string text)
        {
            if (text == null) throw new ArgumentNullException(nameof(text));
            var p = new Parser(text);
            p.SkipWs();
            var v = p.ReadValue();
            p.SkipWs();
            if (!p.End) throw p.Error("karakter sisa setelah nilai JSON");
            return v;
        }

        public static string Serialize(object value)
        {
            var sb = new StringBuilder();
            Write(sb, value);
            return sb.ToString();
        }

        private static void Write(StringBuilder sb, object v)
        {
            switch (v)
            {
                case null: sb.Append("null"); break;
                case string s: WriteString(sb, s); break;
                case bool b: sb.Append(b ? "true" : "false"); break;
                case int i: sb.Append(i.ToString(CultureInfo.InvariantCulture)); break;
                case long l: sb.Append(l.ToString(CultureInfo.InvariantCulture)); break;
                case double d: sb.Append(double.IsFinite(d) ? d.ToString("R", CultureInfo.InvariantCulture) : "null"); break;
                case float f: sb.Append(float.IsFinite(f) ? f.ToString("R", CultureInfo.InvariantCulture) : "null"); break;
                case IDictionary dict:
                    sb.Append('{');
                    var first = true;
                    foreach (DictionaryEntry e in dict)
                    {
                        if (!first) sb.Append(',');
                        first = false;
                        WriteString(sb, Convert.ToString(e.Key, CultureInfo.InvariantCulture));
                        sb.Append(':');
                        Write(sb, e.Value);
                    }
                    sb.Append('}');
                    break;
                case IEnumerable list:
                    sb.Append('[');
                    var firstItem = true;
                    foreach (var item in list)
                    {
                        if (!firstItem) sb.Append(',');
                        firstItem = false;
                        Write(sb, item);
                    }
                    sb.Append(']');
                    break;
                default:
                    if (v is IConvertible c) sb.Append(c.ToDouble(CultureInfo.InvariantCulture).ToString("R", CultureInfo.InvariantCulture));
                    else WriteString(sb, v.ToString());
                    break;
            }
        }

        private static void WriteString(StringBuilder sb, string s)
        {
            sb.Append('"');
            foreach (var ch in s)
            {
                switch (ch)
                {
                    case '"': sb.Append("\\\""); break;
                    case '\\': sb.Append("\\\\"); break;
                    case '\n': sb.Append("\\n"); break;
                    case '\r': sb.Append("\\r"); break;
                    case '\t': sb.Append("\\t"); break;
                    case '\b': sb.Append("\\b"); break;
                    case '\f': sb.Append("\\f"); break;
                    default:
                        if (ch < 0x20) sb.Append("\\u").Append(((int)ch).ToString("x4"));
                        else sb.Append(ch);
                        break;
                }
            }
            sb.Append('"');
        }

        private sealed class Parser
        {
            private readonly string s;
            private int i;
            private int depth;

            public Parser(string s) { this.s = s; }

            public bool End => i >= s.Length;

            public FormatException Error(string msg) => new FormatException($"JSON tidak valid di posisi {i}: {msg}");

            public void SkipWs()
            {
                while (i < s.Length && (s[i] == ' ' || s[i] == '\t' || s[i] == '\n' || s[i] == '\r')) i++;
            }

            public object ReadValue()
            {
                if (End) throw Error("nilai diharapkan");
                var c = s[i];
                switch (c)
                {
                    case '{': return ReadObject();
                    case '[': return ReadArray();
                    case '"': return ReadString();
                    case 't': Expect("true"); return true;
                    case 'f': Expect("false"); return false;
                    case 'n': Expect("null"); return null;
                    default:
                        if (c == '-' || (c >= '0' && c <= '9')) return ReadNumber();
                        throw Error($"karakter tak terduga '{c}'");
                }
            }

            private void Expect(string word)
            {
                if (string.CompareOrdinal(s, i, word, 0, word.Length) != 0) throw Error($"'{word}' diharapkan");
                i += word.Length;
            }

            private Dictionary<string, object> ReadObject()
            {
                if (++depth > 128) throw Error("terlalu dalam");
                var d = new Dictionary<string, object>();
                i++; // {
                SkipWs();
                if (i < s.Length && s[i] == '}') { i++; depth--; return d; }
                while (true)
                {
                    SkipWs();
                    if (End || s[i] != '"') throw Error("nama field diharapkan");
                    var key = ReadString();
                    SkipWs();
                    if (End || s[i] != ':') throw Error("':' diharapkan");
                    i++;
                    SkipWs();
                    d[key] = ReadValue();
                    SkipWs();
                    if (End) throw Error("objek tidak ditutup");
                    if (s[i] == ',') { i++; continue; }
                    if (s[i] == '}') { i++; break; }
                    throw Error("',' atau '}' diharapkan");
                }
                depth--;
                return d;
            }

            private List<object> ReadArray()
            {
                if (++depth > 128) throw Error("terlalu dalam");
                var list = new List<object>();
                i++; // [
                SkipWs();
                if (i < s.Length && s[i] == ']') { i++; depth--; return list; }
                while (true)
                {
                    SkipWs();
                    list.Add(ReadValue());
                    SkipWs();
                    if (End) throw Error("array tidak ditutup");
                    if (s[i] == ',') { i++; continue; }
                    if (s[i] == ']') { i++; break; }
                    throw Error("',' atau ']' diharapkan");
                }
                depth--;
                return list;
            }

            private string ReadString()
            {
                i++; // "
                StringBuilder sb = null;
                var start = i;
                while (true)
                {
                    if (End) throw Error("string tidak ditutup");
                    var c = s[i];
                    if (c == '"')
                    {
                        string result;
                        if (sb == null) result = s.Substring(start, i - start);
                        else { sb.Append(s, start, i - start); result = sb.ToString(); }
                        i++;
                        return result;
                    }
                    if (c == '\\')
                    {
                        sb ??= new StringBuilder();
                        sb.Append(s, start, i - start);
                        i++;
                        if (End) throw Error("escape tidak lengkap");
                        var e = s[i];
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
                                if (i + 4 >= s.Length) throw Error("\\u tidak lengkap");
                                var hex = s.Substring(i + 1, 4);
                                if (!int.TryParse(hex, NumberStyles.HexNumber, CultureInfo.InvariantCulture, out var code)) throw Error("\\u tidak valid");
                                sb.Append((char)code);
                                i += 4;
                                break;
                            default: throw Error($"escape tidak dikenal '\\{e}'");
                        }
                        i++;
                        start = i;
                        continue;
                    }
                    if (c < 0x20) throw Error("karakter kontrol di dalam string");
                    i++;
                }
            }

            private double ReadNumber()
            {
                var start = i;
                if (s[i] == '-') i++;
                while (i < s.Length && (char.IsDigit(s[i]) || s[i] == '.' || s[i] == 'e' || s[i] == 'E' || s[i] == '+' || s[i] == '-')) i++;
                var str = s.Substring(start, i - start);
                if (!double.TryParse(str, NumberStyles.Float, CultureInfo.InvariantCulture, out var d)) throw Error($"angka tidak valid '{str}'");
                return d;
            }
        }
    }

    /// <summary>Akses aman ke hasil <see cref="Json.Parse"/>.</summary>
    public static class JsonAccess
    {
        public static IDictionary<string, object> AsObj(this object v) => v as IDictionary<string, object>;
        public static IList<object> AsArr(this object v) => v as IList<object>;

        public static object Get(this IDictionary<string, object> d, string key)
            => d != null && d.TryGetValue(key, out var v) ? v : null;

        public static string Str(this IDictionary<string, object> d, string key, string def = null)
        {
            var v = d.Get(key);
            return v switch
            {
                string s => s,
                null => def,
                double n => n.ToString(CultureInfo.InvariantCulture),
                bool b => b ? "true" : "false",
                _ => def,
            };
        }

        public static double Num(this IDictionary<string, object> d, string key, double def = 0)
        {
            var v = d.Get(key);
            return v switch
            {
                double n => n,
                string s when double.TryParse(s, NumberStyles.Float, CultureInfo.InvariantCulture, out var p) => p,
                bool b => b ? 1 : 0,
                _ => def,
            };
        }

        public static double? NumOrNull(this IDictionary<string, object> d, string key)
            => d.Get(key) is double n ? n : (double?)null;

        public static int Int(this IDictionary<string, object> d, string key, int def = 0)
        {
            var n = d.Num(key, double.NaN);
            return double.IsNaN(n) ? def : (int)Math.Round(n);
        }

        public static long Long(this IDictionary<string, object> d, string key, long def = 0)
        {
            var n = d.Num(key, double.NaN);
            return double.IsNaN(n) ? def : (long)Math.Round(n);
        }

        public static bool Bool(this IDictionary<string, object> d, string key, bool def = false)
            => d.Get(key) is bool b ? b : def;

        public static IDictionary<string, object> Obj(this IDictionary<string, object> d, string key) => d.Get(key).AsObj();

        public static IList<object> Arr(this IDictionary<string, object> d, string key) => d.Get(key).AsArr() ?? Array.Empty<object>();
    }
}
