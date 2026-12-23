using System;
using System.Text;

namespace Codewhale.AIProduction
{
    /// <summary>JSON escaping and small JSON string builders shared by modules.</summary>
    public static class JsonText
    {
        public static string Escape(string s)
        {
            if (s == null) return "";
            var sb = new StringBuilder(s.Length + 16);
            foreach (char c in s)
            {
                switch (c)
                {
                    case '\\': sb.Append("\\\\"); break;
                    case '"': sb.Append("\\\""); break;
                    case '\n': sb.Append("\\n"); break;
                    case '\r': sb.Append("\\r"); break;
                    case '\t': sb.Append("\\t"); break;
                    default:
                        if (c < 32) sb.Append("\\u").Append(((int)c).ToString("x4"));
                        else sb.Append(c);
                        break;
                }
            }
            return sb.ToString();
        }

        public static string Q(string s)
        {
            return "\"" + Escape(s) + "\"";
        }

        public static void AppendStringArray(StringBuilder sb, System.Collections.Generic.IList<string> items)
        {
            sb.Append('[');
            for (int i = 0; i < items.Count; i++)
            {
                if (i > 0) sb.Append(',');
                sb.Append(Q(items[i]));
            }
            sb.Append(']');
        }
    }
}
