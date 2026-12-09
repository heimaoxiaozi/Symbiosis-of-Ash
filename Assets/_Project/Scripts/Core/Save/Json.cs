using System;
using System.Collections.Generic;
using System.Globalization;
using System.Text;

namespace SOA.Core.Save
{
    /// <summary>
    /// 极简 JSON 读写（纯 C#，零第三方依赖）。
    /// 对象模型：object = null / bool / double / string / List&lt;object&gt; / Dictionary&lt;string, object&gt;。
    /// 存档只用到这些类型，因此不引入 Newtonsoft 或 System.Text.Json（见 ARCHITECTURE “Core 不依赖任何 JSON 库”）。
    /// 所有数字按 InvariantCulture 读写，保证跨地区/跨平台一致。
    /// </summary>
    public static class Json
    {
        // -------- 写 --------
        public static string Write(object value, bool pretty = false)
        {
            var sb = new StringBuilder(256);
            WriteValue(sb, value, pretty, 0);
            return sb.ToString();
        }

        static void WriteValue(StringBuilder sb, object v, bool pretty, int depth)
        {
            switch (v)
            {
                case null:
                    sb.Append("null");
                    break;
                case bool b:
                    sb.Append(b ? "true" : "false");
                    break;
                case string s:
                    WriteString(sb, s);
                    break;
                case Dictionary<string, object> map:
                    WriteObject(sb, map, pretty, depth);
                    break;
                case List<object> list:
                    WriteArray(sb, list, pretty, depth);
                    break;
                default:
                    WriteNumber(sb, v);
                    break;
            }
        }

        static void WriteNumber(StringBuilder sb, object v)
        {
            // 整数类型直接按原值输出，绝不经过 double，避免大整数（如 Unix 时间戳）丢精度。
            switch (v)
            {
                case byte b: sb.Append(((long)b).ToString(CultureInfo.InvariantCulture)); return;
                case sbyte sb8: sb.Append(((long)sb8).ToString(CultureInfo.InvariantCulture)); return;
                case short s16: sb.Append(((long)s16).ToString(CultureInfo.InvariantCulture)); return;
                case ushort us16: sb.Append(((long)us16).ToString(CultureInfo.InvariantCulture)); return;
                case int i32: sb.Append(((long)i32).ToString(CultureInfo.InvariantCulture)); return;
                case uint u32: sb.Append(((long)u32).ToString(CultureInfo.InvariantCulture)); return;
                case long i64: sb.Append(i64.ToString(CultureInfo.InvariantCulture)); return;
            }

            // 浮点：统一转 double；NaN/Infinity 不是合法 JSON，降级为 0 以保证产物可解析。
            double d = Convert.ToDouble(v, CultureInfo.InvariantCulture);
            if (double.IsNaN(d) || double.IsInfinity(d))
            {
                sb.Append("0");
                return;
            }
            if (d == Math.Floor(d) && Math.Abs(d) < 1e15)
                sb.Append(((long)d).ToString(CultureInfo.InvariantCulture));
            else
                sb.Append(d.ToString("R", CultureInfo.InvariantCulture));
        }

        static void WriteString(StringBuilder sb, string s)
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
                        if (c < ' ')
                            sb.Append("\\u").Append(((int)c).ToString("x4", CultureInfo.InvariantCulture));
                        else
                            sb.Append(c);
                        break;
                }
            }
            sb.Append('"');
        }

        static void Indent(StringBuilder sb, bool pretty, int depth)
        {
            if (!pretty) return;
            sb.Append('\n');
            for (int i = 0; i < depth; i++) sb.Append("  ");
        }

        static void WriteObject(StringBuilder sb, Dictionary<string, object> map, bool pretty, int depth)
        {
            sb.Append('{');
            bool first = true;
            foreach (var kv in map)
            {
                if (!first) sb.Append(',');
                first = false;
                Indent(sb, pretty, depth + 1);
                WriteString(sb, kv.Key);
                sb.Append(pretty ? ": " : ":");
                WriteValue(sb, kv.Value, pretty, depth + 1);
            }
            if (!first) Indent(sb, pretty, depth);
            sb.Append('}');
        }

        static void WriteArray(StringBuilder sb, List<object> list, bool pretty, int depth)
        {
            sb.Append('[');
            bool first = true;
            foreach (var item in list)
            {
                if (!first) sb.Append(',');
                first = false;
                Indent(sb, pretty, depth + 1);
                WriteValue(sb, item, pretty, depth + 1);
            }
            if (!first) Indent(sb, pretty, depth);
            sb.Append(']');
        }

        // -------- 读 --------
        public static object Parse(string json)
        {
            if (json == null) throw new JsonException("JSON 为 null");
            var p = new Parser(json);
            p.SkipWs();
            var v = p.ParseValue();
            p.SkipWs();
            if (!p.AtEnd) throw new JsonException("JSON 结尾有多余字符，位置 " + p.Pos);
            return v;
        }

        class Parser
        {
            readonly string _s;
            int _i;

            public Parser(string s) { _s = s; _i = 0; }
            public int Pos => _i;
            public bool AtEnd => _i >= _s.Length;

            public void SkipWs()
            {
                while (_i < _s.Length)
                {
                    char c = _s[_i];
                    if (c == ' ' || c == '\t' || c == '\n' || c == '\r') _i++;
                    else break;
                }
            }

            public object ParseValue()
            {
                SkipWs();
                if (AtEnd) throw new JsonException("意外的结尾");
                char c = _s[_i];
                switch (c)
                {
                    case '{': return ParseObject();
                    case '[': return ParseArray();
                    case '"': return ParseString();
                    case 't': case 'f': return ParseBool();
                    case 'n': ParseLiteral("null"); return null;
                    default: return ParseNumber();
                }
            }

            Dictionary<string, object> ParseObject()
            {
                var map = new Dictionary<string, object>();
                _i++; // {
                SkipWs();
                if (!AtEnd && _s[_i] == '}') { _i++; return map; }
                while (true)
                {
                    SkipWs();
                    if (AtEnd || _s[_i] != '"') throw new JsonException("对象键必须是字符串，位置 " + _i);
                    string key = ParseString();
                    SkipWs();
                    Expect(':');
                    map[key] = ParseValue();
                    SkipWs();
                    if (AtEnd) throw new JsonException("对象未闭合");
                    char n = _s[_i++];
                    if (n == ',') continue;
                    if (n == '}') break;
                    throw new JsonException("对象期望 ',' 或 '}'，位置 " + (_i - 1));
                }
                return map;
            }

            List<object> ParseArray()
            {
                var list = new List<object>();
                _i++; // [
                SkipWs();
                if (!AtEnd && _s[_i] == ']') { _i++; return list; }
                while (true)
                {
                    list.Add(ParseValue());
                    SkipWs();
                    if (AtEnd) throw new JsonException("数组未闭合");
                    char n = _s[_i++];
                    if (n == ',') continue;
                    if (n == ']') break;
                    throw new JsonException("数组期望 ',' 或 ']'，位置 " + (_i - 1));
                }
                return list;
            }

            string ParseString()
            {
                var sb = new StringBuilder();
                _i++; // "
                while (true)
                {
                    if (AtEnd) throw new JsonException("字符串未闭合");
                    char c = _s[_i++];
                    if (c == '"') break;
                    if (c == '\\')
                    {
                        if (AtEnd) throw new JsonException("转义未闭合");
                        char e = _s[_i++];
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
                                if (_i + 4 > _s.Length) throw new JsonException("\\u 转义不完整");
                                sb.Append((char)int.Parse(_s.Substring(_i, 4), NumberStyles.HexNumber, CultureInfo.InvariantCulture));
                                _i += 4;
                                break;
                            default: throw new JsonException("未知转义 \\" + e);
                        }
                    }
                    else sb.Append(c);
                }
                return sb.ToString();
            }

            bool ParseBool()
            {
                if (_s[_i] == 't') { ParseLiteral("true"); return true; }
                ParseLiteral("false");
                return false;
            }

            void ParseLiteral(string lit)
            {
                if (_i + lit.Length > _s.Length || _s.Substring(_i, lit.Length) != lit)
                    throw new JsonException("期望字面量 " + lit + "，位置 " + _i);
                _i += lit.Length;
            }

            double ParseNumber()
            {
                int start = _i;
                if (!AtEnd && (_s[_i] == '-' || _s[_i] == '+')) _i++;
                while (!AtEnd)
                {
                    char c = _s[_i];
                    if ((c >= '0' && c <= '9') || c == '.' || c == 'e' || c == 'E' || c == '+' || c == '-') _i++;
                    else break;
                }
                string num = _s.Substring(start, _i - start);
                if (!double.TryParse(num, NumberStyles.Float, CultureInfo.InvariantCulture, out var d))
                    throw new JsonException("非法数字 '" + num + "'，位置 " + start);
                return d;
            }

            void Expect(char c)
            {
                if (AtEnd || _s[_i] != c) throw new JsonException("期望 '" + c + "'，位置 " + _i);
                _i++;
            }
        }
    }

    public class JsonException : Exception
    {
        public JsonException(string msg) : base(msg) { }
    }
}
