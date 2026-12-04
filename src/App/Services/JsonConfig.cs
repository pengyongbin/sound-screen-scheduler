using System;
using System.Collections.Generic;
using System.Globalization;
using System.Text;
using System.Text.RegularExpressions;

namespace SoundScreenScheduler.Services
{
    /// <summary>
    /// config.json 是扁平的标量对象，这里只做够用的读写，字段顺序固定便于手工编辑。
    /// </summary>
    internal static class JsonConfig
    {
        static readonly Regex PairPattern = new Regex(
            "\"(?<k>[^\"]+)\"\\s*:\\s*(?<v>\"(?:[^\"\\\\]|\\\\.)*\"|[^,{}\\[\\]]+)",
            RegexOptions.Compiled);

        public static Dictionary<string, string> Parse(string json)
        {
            var map = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
            if (string.IsNullOrEmpty(json)) { return map; }

            foreach (Match m in PairPattern.Matches(json))
            {
                map[m.Groups["k"].Value] = Unquote(m.Groups["v"].Value);
            }
            return map;
        }

        public static bool GetBool(Dictionary<string, string> map, string key, bool fallback)
        {
            string v;
            if (!map.TryGetValue(key, out v)) { return fallback; }
            v = v.Trim();
            if (v.Equals("true", StringComparison.OrdinalIgnoreCase) || v == "1") { return true; }
            if (v.Equals("false", StringComparison.OrdinalIgnoreCase) || v == "0") { return false; }
            return fallback;
        }

        public static int GetInt(Dictionary<string, string> map, string key, int fallback)
        {
            string v;
            int result;
            if (!map.TryGetValue(key, out v)) { return fallback; }
            if (!int.TryParse(v.Trim(), NumberStyles.Integer, CultureInfo.InvariantCulture, out result)) { return fallback; }
            return result;
        }

        /// <summary>取值后用 validate 复核，不合格（含被手改成别的格式）保留默认值。</summary>
        public static string GetString(Dictionary<string, string> map, string key, string fallback,
                                       Func<string, bool> validate)
        {
            string v;
            if (!map.TryGetValue(key, out v)) { return fallback; }
            v = v.Trim();
            if (v.Length == 0) { return fallback; }
            return validate(v) ? v : fallback;
        }

        public static string Write(IEnumerable<KeyValuePair<string, object>> values)
        {
            var sb = new StringBuilder();
            sb.AppendLine("{");
            var list = new List<KeyValuePair<string, object>>(values);
            for (int i = 0; i < list.Count; i++)
            {
                sb.Append("    \"").Append(list[i].Key).Append("\": ");
                sb.Append(Token(list[i].Value));
                sb.AppendLine(i == list.Count - 1 ? "" : ",");
            }
            sb.Append("}");
            return sb.ToString();
        }

        static string Token(object value)
        {
            if (value is bool)
            {
                return (bool)value ? "true" : "false";
            }
            if (value is int || value is long)
            {
                return Convert.ToInt64(value, CultureInfo.InvariantCulture).ToString(CultureInfo.InvariantCulture);
            }
            return "\"" + Escape(Convert.ToString(value, CultureInfo.InvariantCulture)) + "\"";
        }

        static string Escape(string text)
        {
            if (string.IsNullOrEmpty(text)) { return string.Empty; }
            var sb = new StringBuilder(text.Length + 8);
            foreach (char c in text)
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
                        if (c < ' ') { sb.Append("\\u").Append(((int)c).ToString("x4", CultureInfo.InvariantCulture)); }
                        else { sb.Append(c); }
                        break;
                }
            }
            return sb.ToString();
        }

        static string Unquote(string token)
        {
            token = token.Trim();
            if (token.Length >= 2 && token[0] == '"' && token[token.Length - 1] == '"')
            {
                return token.Substring(1, token.Length - 2)
                    .Replace("\\\"", "\"")
                    .Replace("\\\\", "\\")
                    .Replace("\\/", "/");
            }
            return token;
        }
    }
}
