using System;
using System.Collections.Generic;
using System.Globalization;
using System.Text;

namespace SOA.Core.Save
{
    /// <summary>
    /// 极简 JSON 读写（纯 C#，零第三方依赖；兼容 Unity 2022.3 / C# 9.0）。
    /// 对象模型：object = null / bool / long / double / string / List&lt;object&gt; / Dictionary&lt;string, object&gt;。
    /// 数字解析：不带小数点与指数且落在 long 范围内的整数 → <see cref="long"/>（无损，支持 &gt; 2^53 的 64 位整数）；
    /// 其余 → <see cref="double"/>。读取端用 Convert.* 兼容两者。
    /// 存档不引入 Newtonsoft 或 System.Text.Json（见 ARCHITECTURE “Core 不依赖任何 JSON 库”）。
    /// 所有数字按 InvariantCulture 读写，保证跨地区/跨平台一致。
    /// </summary>
    public static class Json
    {
        // -------- 写 --------
        public static string Write(object value, bool pretty = false) => Write(value, pretty, null);

        /// <summary>
        /// 写出 JSON。<paramref name="onInvalidNumber"/> 为可选诊断回调：当遇到 NaN / Infinity
        /// 时，先降级输出 "0" 保证产物可解析，同时回调告知（避免静默吞掉数值溢出问题）。
        /// </summary>
        public static string Write(object value, bool pretty, Action<string> onInvalidNumber)
        {
            var w = new Writer { Sb = new StringBuilder(256), Pretty = pretty, OnInvalidNumber = onInvalidNumber };
            w.WriteValue(value, 0);
            return w.Sb.ToString();
        }

        sealed class Writer
        {
            public StringBuilder Sb;
            public bool Pretty;
            public Action<string> OnInvalidNumber;

            public void WriteValue(object v, int depth)
            {
                switch (v)
                {
                    case null: Sb.Append("null"); break;
                    case bool b: Sb.Append(b ? "true" : "false"); break;
                    case string s: WriteString(Sb, s); break;
                    case Dictionary<string, object> map: WriteObject(map, depth); break;
                    case List<object> list: WriteArray(list, depth); break;
                    default: WriteNumber(v); break;
                }
            }

            void WriteNumber(object v)
            {
                // 整数类型直接按原值输出，绝不经过 double，避免大整数（如 Unix 时间戳）丢精度。
                switch (v)
                {
                    case byte b: Sb.Append(((long)b).ToString(CultureInfo.InvariantCulture)); return;
                    case sbyte sb8: Sb.Append(((long)sb8).ToString(CultureInfo.InvariantCulture)); return;
                    case short s16: Sb.Append(((long)s16).ToString(CultureInfo.InvariantCulture)); return;
                    case ushort us16: Sb.Append(((long)us16).ToString(CultureInfo.InvariantCulture)); return;
                    case int i32: Sb.Append(((long)i32).ToString(CultureInfo.InvariantCulture)); return;
                    case uint u32: Sb.Append(((long)u32).ToString(CultureInfo.InvariantCulture)); return;
                    case long i64: Sb.Append(i64.ToString(CultureInfo.InvariantCulture)); return;
                    case ulong u64: Sb.Append(u64.ToString(CultureInfo.InvariantCulture)); return;
                }

                // 浮点：统一转 double；NaN/Infinity 不是合法 JSON，降级为 0 并通过回调告警。
                double d = Convert.ToDouble(v, CultureInfo.InvariantCulture);
                if (double.IsNaN(d) || double.IsInfinity(d))
                {
                    OnInvalidNumber?.Invoke("非法浮点值（NaN/Infinity）已降级为 0: " + v);
                    Sb.Append("0");
                    return;
                }
                if (d == Math.Floor(d) && Math.Abs(d) < 1e15)
                    Sb.Append(((long)d).ToString(CultureInfo.InvariantCulture));
                else
                    Sb.Append(d.ToString("R", CultureInfo.InvariantCulture));
            }

            void Indent(int depth)
            {
                if (!Pretty) return;
                Sb.Append('\n');
                for (int i = 0; i < depth; i++) Sb.Append("  ");
            }

            void WriteObject(Dictionary<string, object> map, int depth)
            {
                Sb.Append('{');
                bool first = true;
                foreach (var kv in map)
                {
                    if (!first) Sb.Append(',');
                    first = false;
                    Indent(depth + 1);
                    WriteString(Sb, kv.Key);
                    Sb.Append(Pretty ? ": " : ":");
                    WriteValue(kv.Value, depth + 1);
                }
                if (!first) Indent(depth);
                Sb.Append('}');
            }

            void WriteArray(List<object> list, int depth)
            {
                Sb.Append('[');
                bool first = true;
                foreach (var item in list)
                {
                    if (!first) Sb.Append(',');
                    first = false;
                    Indent(depth + 1);
                    WriteValue(item, depth + 1);
                }
                if (!first) Indent(depth);
                Sb.Append(']');
            }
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
                            sb.Append(c); // 代理对的两个 char 各自 >= 0x20，原样写出即保留完整 UTF-16 对
                        break;
                }
            }
            sb.Append('"');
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
                                // 每个 \uXXXX 解析为一个 char；代理对（😀）会被追加为两个
                                // char，在最终字符串里自然组成完整 UTF-16 代理对。
                                sb.Append(ParseHex4());
                                break;
                            default: throw new JsonException("未知转义 \\" + e);
                        }
                    }
                    else sb.Append(c);
                }
                return sb.ToString();
            }

            char ParseHex4()
            {
                if (_i + 4 > _s.Length) throw new JsonException("\\u 转义不完整，位置 " + _i);
                if (!int.TryParse(_s.Substring(_i, 4), NumberStyles.HexNumber, CultureInfo.InvariantCulture, out var code))
                    throw new JsonException("\\u 后必须是 4 位十六进制，位置 " + _i);
                _i += 4;
                return (char)code;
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

            object ParseNumber()
            {
                int start = _i;
                if (!AtEnd && (_s[_i] == '-' || _s[_i] == '+')) _i++;
                bool isFloat = false;
                while (!AtEnd)
                {
                    char c = _s[_i];
                    if (c >= '0' && c <= '9') { _i++; continue; }
                    if (c == '.' || c == 'e' || c == 'E') { isFloat = true; _i++; continue; }
                    if (c == '+' || c == '-') { _i++; continue; } // 指数符号
                    break;
                }
                string num = _s.Substring(start, _i - start);
                // 纯整数且在 long 范围内 → 无损存为 long（支持 > 2^53 的 64 位整数）。
                if (!isFloat && long.TryParse(num, NumberStyles.AllowLeadingSign, CultureInfo.InvariantCulture, out var l))
                    return l;
                if (double.TryParse(num, NumberStyles.Float, CultureInfo.InvariantCulture, out var d))
                    return d;
                throw new JsonException("非法数字 '" + num + "'，位置 " + start);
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
