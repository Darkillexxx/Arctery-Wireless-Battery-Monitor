using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Web.Script.Serialization;

namespace Arctery
{
    // ------------------------------------------------------------------ helpers

    static class J
    {
        static readonly JavaScriptSerializer ser = CreateSer();

        static JavaScriptSerializer CreateSer()
        {
            var s = new JavaScriptSerializer();
            s.MaxJsonLength = int.MaxValue;
            s.RecursionLimit = 512;
            return s;
        }

        public static object Parse(string text)
        {
            try { lock (ser) return ser.DeserializeObject(text); }
            catch { return null; }
        }

        public static object Get(object o, string key)
        {
            var d = o as Dictionary<string, object>;
            object v;
            if (d != null && d.TryGetValue(key, out v)) return v;
            return null;
        }

        public static string Str(object o, string key)
        {
            var v = Get(o, key);
            if (v == null || v is Dictionary<string, object> || v is object[]) return null;
            return Convert.ToString(v, CultureInfo.InvariantCulture);
        }

        public static object[] Arr(object o)
        {
            var a = o as object[];
            if (a != null) return a;
            var l = o as System.Collections.ArrayList;
            if (l != null) return l.ToArray();
            return null;
        }

        public static int? Int(object v)
        {
            if (v == null || v is bool || v is Dictionary<string, object>) return null;
            try
            {
                var s = v as string;
                if (s != null)
                {
                    double dd;
                    if (double.TryParse(s.Replace("%", "").Trim(), NumberStyles.Any, CultureInfo.InvariantCulture, out dd))
                        return (int)Math.Round(dd);
                    return null;
                }
                return (int)Math.Round(Convert.ToDouble(v, CultureInfo.InvariantCulture));
            }
            catch { return null; }
        }

        public static bool Bool(object v)
        {
            if (v is bool) return (bool)v;
            var s = v as string;
            return s != null && s.Equals("true", StringComparison.OrdinalIgnoreCase);
        }
    }
}
