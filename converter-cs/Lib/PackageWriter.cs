using System;
using System.Collections.Generic;
using System.IO;
using System.IO.Compression;
using System.Linq;
using System.Text;
using System.Text.RegularExpressions;

namespace CustomOutfits
{
    internal static class PackageWriter
    {
        internal static string SafeFileName(string s)
        {
            string n = Regex.Replace(s, "[<>:\"/\\\\|?*]+", "");
            n = Regex.Replace(n, @"\s+", " ").Trim();
            // the package folder is part of every file path: keep it short (Windows paths are limited to 260 characters)
            if (n.Length > 60) n = n.Substring(0, 60).Trim();
            return n.Length > 0 ? n : "Wardrobe";
        }

        internal static void WriteMetadata(Plan plan, PlanOption first, string pkgDir)
        {
            // modinfo.ini for Fluffy: screenshot/version/author from the mod's main option (in ReHauled, the
            // outfit; face and hair are "addonfor"), not simply the first folder in alphabetical order
            var lines = new List<string>
            {
                "name=" + plan.PackageName,
                "version=" + (string.IsNullOrEmpty(first.Version) ? "1.0" : first.Version),
                "description=Converted for Wardrobe: adds the outfits without replacing any game file. Original mod: " + plan.BaseName,
                "author=" + (string.IsNullOrEmpty(first.Author) ? "unknown" : first.Author),
                "category=" + FluffyCategory(plan, first),
            };
            if (first.Screenshot != null)
            {
                string ext = Path.GetExtension(first.Screenshot);
                File.Copy(first.Screenshot, Path.Combine(pkgDir, "screenshot" + ext), true);
                lines.Add("screenshot=screenshot" + ext);
            }
            File.WriteAllText(Path.Combine(pkgDir, "modinfo.ini"), string.Join("\r\n", lines) + "\r\n", new UTF8Encoding(false));
        }

        internal static void WriteZip(string staging, string pkgDir, string pkgName, string outZip, Plan plan, bool overwrite)
        {
            // .zip with the package folder; the new one is written first and only then the original is deleted
            string tmpZip = Path.Combine(staging, "out.zip");
            using (var zip = ZipFile.Open(tmpZip, ZipArchiveMode.Create))
                foreach (var f in Directory.EnumerateFiles(pkgDir, "*", SearchOption.AllDirectories).OrderBy(x => x, StringComparer.Ordinal))
                    zip.CreateEntryFromFile(f, pkgName + "/" + f.Substring(pkgDir.Length + 1).Replace('\\', '/'), CompressionLevel.Optimal);
            Directory.CreateDirectory(Path.GetDirectoryName(Path.GetFullPath(outZip)));
            File.Copy(tmpZip, outZip, true);
            if (overwrite && !string.Equals(Path.GetFullPath(plan.Input), Path.GetFullPath(outZip), StringComparison.OrdinalIgnoreCase))
                File.Delete(plan.Input);
        }

        // Fluffy's character categories for RE2R (exact names from Modmanager.exe). Without a valid "category="
        // Fluffy decides by the files and, since the package has reframework/, everything went to "!Other > RE Framework".
        private static readonly Dictionary<string, string> FluffyCategories = new Dictionary<string, string>
        {
            ["leon"] = "Leon", ["claire"] = "Claire", ["ada"] = "Ada", ["sherry"] = "Sherry",
            ["hunk"] = "Hunk", ["kendo"] = "Kendo", ["tofu"] = "Tofu",
            ["jill"] = "Jill", ["carlos"] = "Carlos", // RE3
            ["ashley"] = "Ashley", ["luis"] = "Luis", // RE4 (Leon: above)
        };

        /// <summary>Package category: character of the main option's body (else the one with most outfits).
        /// Characters without a Fluffy category (Katherine, Forgotten Soldier...) go to "!Other > Models".</summary>
        internal static string FluffyCategory(Plan plan, PlanOption main)
        {
            string ch = main?.Outfits.FirstOrDefault(o => o.Part == "body")?.Character
                ?? plan.Options.SelectMany(o => o.Outfits).GroupBy(o => o.Character)
                       .OrderByDescending(g => g.Count()).Select(g => g.Key).FirstOrDefault();
            return ch != null && FluffyCategories.TryGetValue(ch, out var c) ? "!Characters > " + c : "!Other > Models";
        }
    }
}
