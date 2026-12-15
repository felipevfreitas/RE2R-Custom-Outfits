using System.Collections.Generic;

namespace CustomOutfits
{
    internal static class Re4OutfitManifest
    {
        internal static (JObj Entry, OutfitInfo Outfit) Create(string character, string slug, string displayName,
            List<object> parts, ConvertOptions opts, bool isAddon, Re4CostumeTables costumeTables, Re4Resources resources)
        {
            string id = slug + "_" + character;
            string name = opts.Names.TryGetValue(character + "|body", out var nn) && nn.Length > 0 ? nn : displayName;
            var (entry, outfit) = OutfitManifest.Create(id, name, character, "body", "re4");
            if (opts.Package != null) entry.Set("package", opts.Package);
            OutfitManifest.SetPackageName(entry, opts.PackageName, allowWhitespace: true);
            // (an add-on for another add-on: listed inside it in the window, as Fluffy nests them by addonfor=)
            string parentId = isAddon && opts.ParentSlug != null ? opts.ParentSlug + "_" + character : null;
            OutfitManifest.SetAddon(entry, isAddon, parentId);
            entry.Set("parts", parts);
            if (costumeTables.Rules.TryGetValue(character, out var rules)) entry.Set("table", rules);
            var retex = resources.WriteRetex(character);
            if (retex.Count > 0) entry.Set("retex", retex);
            return (entry, outfit);
        }
    }
}
