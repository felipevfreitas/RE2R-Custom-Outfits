using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using System.Text.RegularExpressions;

namespace CustomOutfits
{
    internal static class ModNames
    {
        /// <summary>"Claire - Zky's Classic Costume-985-2-1-1774584586.rar" -> "Claire - Zky's Classic Costume"</summary>
        internal static string CleanName(string s)
        {
            s = ModArchive.StripExtension(s);
            s = Regex.Replace(s, @"(-\d+)+$", "");        // Nexus suffix (id-version-date)
            // newer Nexus suffix: "<id> <version> <date>T<time>Z <code>", e.g. "2535 1.0 2026-07-15T12-27Z pAPMqGlpR"
            s = Regex.Replace(s, @"(\s+\d+)?\s+\S+\s+\d{4}-\d\d-\d\dT[\d-]+Z(\s+[A-Za-z0-9]+)?$", "");
            s = Regex.Replace(s, "_+", " ");
            s = Regex.Replace(s, @"\s*\|\s*", " - ");
            s = Regex.Replace(s, @"^RE2R?\s+", "", RegexOptions.IgnoreCase);
            s = Regex.Replace(s, @"\s+", " ");
            return s.Trim();
        }

        // suggested name: removes character names and the part word, which the menu already shows
        private static readonly Regex CharWords = new Regex(@"\b(claire( redfield)?|leon( s\.?)?( kennedy)?|ada( wong)?|sherry( birkin)?|jill( valentine)?|carlos( oliveira)?)\b", RegexOptions.IgnoreCase);
        private static readonly Dictionary<string, Regex> PartWords = new Dictionary<string, Regex>
        {
            ["body"] = new Regex(@"\b(outfit|body)\b", RegexOptions.IgnoreCase),
            ["face"] = new Regex(@"\b(face|head)\b", RegexOptions.IgnoreCase),
            ["hair"] = new Regex(@"\bhair\b", RegexOptions.IgnoreCase),
        };

        internal static string OutfitName(string optionName, string part)
        {
            string n = CharWords.Replace(optionName, " ");
            if (PartWords.TryGetValue(part, out var re)) n = re.Replace(n, " ");
            n = Regex.Replace(n, @"\s+", " ");
            n = Regex.Replace(n, @"(\s*-\s*)+", " - ");
            n = Regex.Replace(n, @"^[\s\-:|]+|[\s\-:|]+$", "").Trim();
            return n.Length > 0 ? n : optionName;
        }

        // an add-on's name in the list of its mod: "Patch color black for Ada short cheongsam" -> "Color black" (a leading
        // patch/add-on word, and a trailing "for ..." that names the mod or a character: "Ada vintage", "Ada Bellyband")
        internal static string AddonName(string name, string forName)
        {
            string n = Regex.Replace(name, @"^\s*(patch|add-?on)\b[\s:\-]*", "", RegexOptions.IgnoreCase);
            var words = new HashSet<string>(Regex.Split(forName ?? "", @"\W+").Where(w => w.Length > 2), StringComparer.OrdinalIgnoreCase);
            var m = Regex.Match(n, @"\s+for\s+(.+)$", RegexOptions.IgnoreCase);
            if (m.Success && m.Index > 0 && (CharWords.IsMatch(m.Groups[1].Value) || Regex.Split(m.Groups[1].Value, @"\W+").Any(words.Contains)))
                n = n.Substring(0, m.Index);
            n = n.Trim();
            if (n.Length == 0) return name;
            return char.ToUpperInvariant(n[0]) + n.Substring(1);
        }

        // short code from the file name: two conversions with the same name don't share folders
        internal static string ShortHash(string s)
        {
            uint h = Hash(s);
            string b36 = "";
            const string digits = "0123456789abcdefghijklmnopqrstuvwxyz";
            do { b36 = digits[(int)(h % 36)] + b36; h /= 36; } while (h > 0);
            return b36.Length > 4 ? b36.Substring(0, 4) : b36;
        }

        // The existing name and path hashes use UTF-16 code units.
        internal static uint Hash(string text)
        {
            uint hash = 2166136261;
            foreach (char ch in text) { hash ^= ch; hash *= 16777619; }
            return hash;
        }

        internal static string OptionSlugBase(string s)
        {
            string n = CharWords.Replace(s, " ").ToLowerInvariant().Normalize(NormalizationForm.FormD);
            n = Regex.Replace(n, "[^a-z0-9]+", "_");
            n = Regex.Replace(n, "^_|_$", "");
            if (n.Length > 40) n = n.Substring(0, 40);
            return n.Length > 0 ? n : "mod";
        }

        /// <summary>Name of a group of options in the Wardrobe menu when the user typed none: the mod name without " (Wardrobe)".</summary>
        internal static string GroupDefault(Plan plan) => Regex.Replace(plan.PackageName ?? "", @"\s*\(Wardrobe\)\s*$", "").Trim();
    }
}
