using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;

namespace CustomOutfits
{
    internal static class OutfitManifest
    {
        internal static string DirectoryPath(string outRoot) =>
            ModFiles.OsPath(outRoot ?? ".", "reframework/data/CustomOutfits/outfits");

        internal static (JObj Entry, OutfitInfo Outfit) Create(string id, string name, string character, string part, string game = null)
        {
            var entry = new JObj();
            if (game != null) entry.Set("game", game);
            entry.Set("id", id).Set("name", name).Set("character", character).Set("part", part);
            return (entry, new OutfitInfo { Id = id, Name = name, Character = character, Part = part });
        }

        internal static (JObj Entry, OutfitInfo Outfit) CreateVariantEntry(string id, string name, string character, string part,
            string package, IEnumerable<string> families, int defaultVariant, string game = null)
        {
            var (entry, outfit) = Create(id, name, character, part);
            outfit.Families = families.ToList();
            outfit.Default = defaultVariant;
            // Keep the version 2 key order in the serialized manifest.
            entry.Set("version", 2);
            if (game != null) entry.Set("game", game);
            entry.Set("package", package).Set("families", outfit.Families.ToList()).Set("default", defaultVariant);
            return (entry, outfit);
        }

        internal static void SetVariants(JObj entry, OutfitInfo outfit, List<Variant> variants, string group, bool each)
        {
            entry.Set("variants", variants.Select(v => v.ToJson()).ToList());
            if (each) entry.Set("menu_entries", "each");
            outfit.Variants = variants;
            outfit.VariantLabels = variants.Select(v => v.Label).ToList();
            outfit.Group = group;
        }

        internal static void SetPackageName(JObj entry, string name, bool allowWhitespace = false)
        {
            if (allowWhitespace ? !string.IsNullOrEmpty(name) : !string.IsNullOrWhiteSpace(name))
                entry.Set("package_name", name);
        }

        internal static void SetAddon(JObj entry, bool isAddon, string parentId = null)
        {
            if (!isAddon) return;
            entry.Set("addon", true);
            if (parentId != null) entry.Set("addon_parent", parentId);
        }

        internal static void Publish(string directory, JObj entry, OutfitInfo outfit, ConvertReport report, bool dry, bool createDirectory = false)
        {
            report.Outfits.Add(outfit);
            if (dry) return;
            if (createDirectory) Directory.CreateDirectory(directory);
            File.WriteAllText(Path.Combine(directory, outfit.Id + ".json"), Json.Stringify(entry), new UTF8Encoding(false));
        }
    }
}
