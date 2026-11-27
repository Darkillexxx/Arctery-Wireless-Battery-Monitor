using System;
using System.Linq;

namespace Arctery
{
    static class KindGuess
    {
        static bool Has(string s, params string[] words)
        {
            foreach (var w in words) if (s.Contains(w)) return true;
            return false;
        }

        public static DevKind FromText(string s)
        {
            if (string.IsNullOrEmpty(s)) return DevKind.Other;
            s = s.ToLowerInvariant();
            if (Has(s, "controller", "gamepad", "dualsense", "dualshock", "xbox", "joy-con", "геймпад", "джойст")) return DevKind.Gamepad;
            if (Has(s, "keyboard", "клав", "blackwidow", "huntsman", "ornata", "deathstalker", "tkl", "mx keys", "k380", "g915", "g913", "g715")) return DevKind.Keyboard;
            if (Has(s, "mouse", "мыш", "deathadder", "viper", "basilisk", "naga", "orochi", "cobra", "superlight", "superstrike", "g502", "g305", "g703", "g903", "mx master", "mx anywhere", "trackball")) return DevKind.Mouse;
            if (Has(s, "headset", "headphone", "наушн", "гарнит", "buds", "airpods", "blackshark", "kraken", "barracuda", "nari", "hammerhead", "wh-", "wf-", "beats", "bose", "arctis", "hands-free", "earphone", "g733", "g435", "cloud", "nova", "virtuoso", "inzone", "maxwell", "voyager", "evolve", "pulse")) return DevKind.Headset;
            if (Has(s, "speaker", "колонк", "soundbar")) return DevKind.Speaker;
            return DevKind.Other;
        }

        public static DevKind FromType(string type, string name)
        {
            var t = (type ?? "").ToLowerInvariant();
            if (t.Contains("mouse")) return DevKind.Mouse;
            if (t.Contains("keyboard")) return DevKind.Keyboard;
            if (t.Contains("headset") || t.Contains("headphone") || t.Contains("audio")) return DevKind.Headset;
            if (t.Contains("speaker")) return DevKind.Speaker;
            if (t.Contains("controller") || t.Contains("gamepad") || t.Contains("wheel")) return DevKind.Gamepad;
            return FromText(name);
        }
    }
}
