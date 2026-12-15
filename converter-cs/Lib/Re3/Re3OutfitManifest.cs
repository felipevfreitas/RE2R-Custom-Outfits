using System;
using System.Collections.Generic;
using System.Linq;
using Model = CustomOutfits.Re3.Model;

namespace CustomOutfits
{
    internal sealed class Re3OutfitManifest
    {
        private readonly string jsonDir, slug, displayName;
        private readonly ConvertOptions opts;
        private readonly ConvertReport report;
        private readonly Re3MenuPictures pictures;
        private readonly bool dry;

        internal Re3OutfitManifest(string jsonDir, string slug, string displayName, ConvertOptions opts, ConvertReport report, Re3MenuPictures pictures)
        {
            this.jsonDir = jsonDir;
            this.slug = slug;
            this.displayName = displayName;
            this.opts = opts;
            this.report = report;
            this.pictures = pictures;
            dry = opts.DryRun;
        }

        internal void Write(string menu, Dictionary<string, List<Variant>> byPart, Dictionary<Variant, Model> variantModel,
            Dictionary<Variant, List<string>> missingOf)
        {
            foreach (var kv in byPart)
            {
                string part = kv.Key;
                var variants = kv.Value;
                // switched off in the window: the part, or some of its versions (with their copies for Jill's other models);
                // the costumes they were worn with get the game's
                if (!opts.KeepEnabledVariants(menu, part, variants)) continue;
                foreach (var v in variants)
                {
                    var m = variantModel[v];
                    // named after the costumes of the game menu it is worn with ("S.T.A.R.S.", not "Default / Default, injured")
                    var shown = m.Id == menu && Core.Re3Menu.TryGetValue(menu, out var mc) && v.Direct.Any(c => Array.IndexOf(mc, c) >= 0)
                        ? v.Direct.Where(c => Array.IndexOf(mc, c) >= 0) : v.Direct;
                    var labels = shown.Select(c => m.Labels.TryGetValue(c, out var l) ? l : "costume " + c).Distinct().ToList();
                    v.Label = labels.Count > 0 ? string.Join(" / ", labels) : "extra";
                    opts.ApplyVariantName(menu, part, v);
                    if (missingOf.TryGetValue(v, out var miss))
                        report.Warnings.Add($"{PartName(part)} \"{v.Label}\": needs {miss.Count} file(s) that neither the mod nor the game has "
                            + $"(e.g. {miss[0]}). It may look wrong or not load in game; the original mod probably needs another mod.");
                }
                // default: the main model's costume 0, else its first variant
                int def = variants.FindIndex(v => variantModel[v].Id == menu && v.Costumes.Contains(0));
                if (def < 0) def = variants.FindIndex(v => variantModel[v].Id == menu);
                if (def < 0) def = 0;

                string id = $"{menu}_{slug}_{part}";
                string name = opts.OutfitName(menu, part, displayName);
                var (entry, outfit) = OutfitManifest.CreateVariantEntry(id, name, menu, part, opts.Package, Array.Empty<string>(), def, "re3");
                // a pack (an outfit for several costumes of the game menu): one entry per outfit in the game's costume menu,
                // each with its own picture (the image the user chose, else the mod's own picture of that costume)
                bool each = part == "body" && opts.EachEntry.Contains(menu + "|body");
                if (each && !dry)
                    pictures.WriteVariants(menu, variants);
                OutfitManifest.SetVariants(entry, outfit, variants, menu, each);
                OutfitManifest.SetPackageName(entry, opts.GroupName(menu, part));
                OutfitManifest.SetAddon(entry, opts.BaseRoot != null);
                if (part == "body" && !dry) pictures.WriteBody(menu, variants[def], entry);
                OutfitManifest.Publish(jsonDir, entry, outfit, report, dry);
            }
        }

        private static string PartName(string part) => part == "body" ? "Body" : part == "face" ? "Face" : "Hair";
    }
}
