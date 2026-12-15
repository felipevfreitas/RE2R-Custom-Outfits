// Re3.cs - Resident Evil 3 Remake support: costume tables and conversion.
// RE3 differs from RE2 in the folders (natives/stm/escape/character/player/<group>/<unit>/mesh/), the file
// versions (mesh .1902042334, mdf2 .13, tex .190820018) and the costume prefabs, whose names don't follow one
// pattern (Jill's bodies live in prefab/character/player/, special models in prefab/character/survivor/parts/).
// Re3CostumeTables builds the stock tables and overlays the mod's prefabs.
//
// Conversion: for every part of every costume in the tables, the outfit is created when the mod touches it
// (ships its mdf2, mesh, skin mesh or chain, or any texture its material uses). Textures are remapped
// mod-wide, since RE3 materials often use textures from other folders (pl2720 uses pl2020's).
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;

namespace CustomOutfits
{
    public static class Re3
    {
        public const string PlayerRoot = "escape/character/player";
        public static readonly string[] MdfVers = { "13", "21" };   // non-RT, RT (RT not verified)
        public static readonly string[] Platforms = { "stm", "x64" };

        /// <summary>A character model of the game: its costume table and the menu character it belongs to.</summary>
        public sealed class Model
        {
            public string Id, Menu, Group;
            public CostumeTable Table = new CostumeTable();
            public Dictionary<int, string> Labels = new Dictionary<int, string>();
        }

        public static readonly List<Model> Models = Re3CostumeTables.CreateModels();

        public static readonly Dictionary<string, string> CharNames = new Dictionary<string, string>
        {
            ["jill"] = "Jill", ["carlos"] = "Carlos",
        };

        /// <summary>Writes reframework/data/CustomOutfits/game/&lt;model&gt;.json for every model.</summary>
        public static void WriteGameTables(string dir) => Re3CostumeTables.WriteGameTables(dir, Models);

        // ------------------------------------------------------------------ conversion
        public static bool IsRe3Mod(string modRoot) =>
            Platforms.Any(pl => Directory.Exists(Path.Combine(modRoot, "natives", pl, "escape", "character", "player")));


        public static ConvertReport Convert(string modRoot, string outRoot, string slug, string displayName, ConvertOptions opts)
        {
            bool dry = opts.DryRun;
            var paks = Converter.Paks(opts.GameDir);
            var report = new ConvertReport();

            var byVirt = ModFiles.IndexNatives(modRoot);
            // add-on (modinfo addonfor=, like the "Color 02" of a skin): the files it does not bring come from the option it is
            // for, which is converted into the same package (custom_outfits/<menu>/<BaseSlug>/...)
            var baseVirt = opts.HasBase ? ModFiles.IndexNatives(opts.BaseRoot)
                : new Dictionary<string, List<NativeFile>>(StringComparer.OrdinalIgnoreCase);
            // the costume tables, with the files the mod's own prefabs point to (a pack in folders of its own, like ac201a/)
            var tables = Re3CostumeTables.ReadModTables(modRoot, byVirt, Models);

            string jsonDir = OutfitManifest.DirectoryPath(outRoot);
            if (!dry) Directory.CreateDirectory(jsonDir);

            var resources = new Re3Resources(modRoot, outRoot, slug, opts, report, paks, byVirt, baseVirt);
            var materials = new Re3Materials(modRoot, outRoot, opts, report, paks, resources, byVirt, baseVirt);
            var outfitParts = new Re3OutfitParts(slug, opts, report, resources, materials, tables);
            var pictures = new Re3MenuPictures(modRoot, outRoot, slug, opts, report, byVirt);
            var manifest = new Re3OutfitManifest(jsonDir, slug, displayName, opts, report, pictures);

            foreach (var menu in Models.Select(m => m.Menu).Distinct())
            {
                var (byPart, variantModel, missingOf) = outfitParts.Build(menu);
                manifest.Write(menu, byPart, variantModel, missingOf);
            }

            // Files of character folders that no costume of the game uses (pl2940 is the Extras model viewer's model, pl2098 and the
            // like are dead materials) are left out on purpose: the costume system can't swap them, and keeping them would mean replacing
            // game files, which Wardrobe never does (two converted mods would overwrite each other's copy, Fluffy refuses it).
            resources.WarnFileFixes();
            return report;
        }
    }
}
