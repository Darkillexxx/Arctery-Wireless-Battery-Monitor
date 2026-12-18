# Regenerates src/Localization/L.g.cs from tools/i18n_table.txt.
# Usage: python tools/gen_l.py
import io, os
ROOT = os.path.dirname(os.path.dirname(os.path.abspath(__file__)))
rows=[l.rstrip('\n') for l in io.open(os.path.join(ROOT,'tools','i18n_table.txt'),encoding='utf-8') if l.strip() and not l.startswith('#')]
codes="en ar cs de es fr he hu it ko nl pl pt ro ru sr sv tr uk zh".split()
names=["English","العربية","Čeština","Deutsch","Español","Français","עברית","Magyar","Italiano","한국어","Nederlands","Polski","Português","Română","Русский","Srpski","Svenska","Türkçe","Українська","中文"]
lines=[]
for r in rows:
    parts=[p.strip() for p in r.split('|')]
    assert len(parts)==21, parts[0]
    lines.append('\u0001'.join(parts))
data='\n'.join(lines).replace('"','""')
out=u'''// Generated from tools/i18n_table.txt — interface strings for 20 languages.
using System;
using System.Collections.Generic;
using System.Globalization;

namespace Arctery
{
    static class L
    {
        public static readonly string[] Codes = { %s };
        public static readonly string[] Names = { %s };
        public static string Current = "en";
        // A comma between two parts of a label, in the language's own style.
        public static string Comma { get { return Current == "ar" ? "، " : Current == "zh" ? "，" : ", "; } }

        // Capital letters by the rules of the interface language (Turkish: i → İ).
        public static string Upper(string s)
        {
            try { return s.ToUpper(CultureInfo.GetCultureInfo(Current)); }
            catch { return s.ToUpperInvariant(); }
        }
        // Numbers and dates follow the interface language, not the system one,
        // so an English screen on a Russian PC still reads "36.8 MB".
        public static CultureInfo Culture
        {
            get
            {
                // plain "ar" means Saudi Arabia and its lunar calendar; the Gregorian one is what devices log
                try { return CultureInfo.GetCultureInfo(Current == "ar" ? "ar-AE" : Current); }
                catch { return CultureInfo.InvariantCulture; }
            }
        }
        // First letter capital, for a phrase that starts a line ("not connected" → "Not connected").
        public static string Cap(string s)
        {
            if (string.IsNullOrEmpty(s) || char.IsUpper(s[0])) return s;
            try { return char.ToUpper(s[0], Culture) + s.Substring(1); }
            catch { return s; }
        }
        public static string Num(double v, string format) { return v.ToString(format, Culture); }
        public static int Index;
        public static int Version;
        static Dictionary<string, string> map = new Dictionary<string, string>();
        static Dictionary<string, string> en = new Dictionary<string, string>();

        public static bool IsRtl { get { return Current == "ar" || Current == "he"; } }

        public static string SystemCode()
        {
            try
            {
                string two = CultureInfo.CurrentUICulture.TwoLetterISOLanguageName.ToLowerInvariant();
                if (two == "iw") two = "he";
                if (two == "hr" || two == "bs" || two == "sh") two = "sr";
                if (two == "be") two = "ru";
                if (Array.IndexOf(Codes, two) >= 0) return two;
            }
            catch { }
            return "en";
        }

        public static void Apply(string setting)
        {
            string code = string.IsNullOrEmpty(setting) || Array.IndexOf(Codes, setting) < 0 ? SystemCode() : setting;
            int idx = Array.IndexOf(Codes, code);
            var m = new Dictionary<string, string>();
            var e = new Dictionary<string, string>();
            foreach (string line in Data.Split('\\n'))
            {
                string[] p = line.TrimEnd('\\r').Split('\\u0001');
                if (p.Length < 21) continue;
                e[p[0]] = p[1];
                m[p[0]] = p[1 + idx];
            }
            map = m; en = e; Current = code; Index = idx; Version++;
        }

        public static string T(string key)
        {
            string v;
            if (map.TryGetValue(key, out v) && !string.IsNullOrEmpty(v)) return v;
            if (en.TryGetValue(key, out v)) return v;
            return key;
        }

        public static string F(string key, params object[] args)
        {
            try { return string.Format(T(key), args); } catch { return T(key); }
        }

        const string Data = @"%s";
    }
}
''' % (', '.join('"%s"'%c for c in codes), ', '.join('"%s"'%n for n in names), data)
# lint.py imports this module and compares `out` with the committed file, so a forgotten run is caught.
if __name__ == '__main__':
    io.open(os.path.join(ROOT,'src','Localization','L.g.cs'),'w',encoding='utf-8').write(out)
    print(len(rows))
