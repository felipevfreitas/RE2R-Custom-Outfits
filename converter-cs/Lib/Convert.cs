// Convert.cs - converts a skin mod (folder with natives/) into custom_outfits/ without replacing the originals.
// For each "unit" of the mod (folder plXXXX or variant plXXXX_NN):
// - part by number: +00..49 body, +50..69 face, +70..99 hair (relative to the group)
// - an mdf2 missing from the mod is read from the game's pak
// - textures (including streaming/) go to custom_outfits/<character>/<slug>/...
// Writes one outfit (JSON) per part, with the story variants inside.
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text.RegularExpressions;

namespace CustomOutfits
{
    public static class Converter
    {
        // mdf2 versions: "10" = non-RT build (DX11), "21" = RT build (DX12, Steam default).
        // Each file keeps the version it came with; an mdf2 missing from the mod is written in every version the pak has.
        public static readonly string[] MdfVers = { "10", "21" };

        // platform folders under natives/: "x64" (non-RT build) and "stm" (RT build). Mods may use either, or both.
        public static readonly string[] Platforms = { "x64", "stm" };

        private static readonly Dictionary<string, GamePaks> PaksCache = new Dictionary<string, GamePaks>(StringComparer.OrdinalIgnoreCase);
        private static readonly Dictionary<string, SortedDictionary<string, CostumeTable>> AllTablesCache =
            new Dictionary<string, SortedDictionary<string, CostumeTable>>(StringComparer.OrdinalIgnoreCase);
        private static readonly object CacheLock = new object();

        public static GamePaks Paks(string gameDir)
        {
            lock (CacheLock)
            {
                if (!PaksCache.TryGetValue(gameDir, out var p)) PaksCache[gameDir] = p = new GamePaks(gameDir);
                return p;
            }
        }

        // costume tables of every character (to find who else uses each file), read once
        internal static SortedDictionary<string, CostumeTable> AllTables(GamePaks paks, string gameDir)
        {
            lock (CacheLock)
            {
                if (!AllTablesCache.TryGetValue(gameDir, out var t))
                {
                    t = new SortedDictionary<string, CostumeTable>(StringComparer.Ordinal);
                    foreach (var g in Costumes.AllGroups(paks)) t[g] = Costumes.Table(paks, gameDir, g);
                    AllTablesCache[gameDir] = t;
                }
                return t;
            }
        }

        /// <summary>A part (key null) or one of its versions switched off in the window. Versions of other models of the same look
        /// (RE3 "key@jill_infected") follow it.</summary>
        public static bool IsDisabled(ConvertOptions opts, string character, string part, string key) =>
            opts != null && opts.IsDisabled(character, part, key);

        public static ConvertReport Convert(string modRoot, string outRoot, string slug, string displayName, ConvertOptions opts = null)
        {
            opts = opts ?? new ConvertOptions();
            bool dry = opts.DryRun;
            string gameDir = opts.GameDir;
            string PlayerDir(string plat) => ModFiles.OsPath(modRoot, $"natives/{plat}/sectionroot/character/player");
            var plats = Platforms.Where(pl => Directory.Exists(PlayerDir(pl))).ToList();
            if (plats.Count == 0) throw new IOException("mod has no natives/x64 (or natives/stm)/sectionroot/character/player");
            var groups = plats.SelectMany(pl => Directory.GetDirectories(PlayerDir(pl)).Select(Path.GetFileName))
                .Where(g => Regex.IsMatch(g, @"^pl\d{4}$", RegexOptions.IgnoreCase)).Select(g => g.ToLowerInvariant())
                .Distinct().OrderBy(g => g, StringComparer.Ordinal).ToList();
            var paks = Paks(gameDir);
            var report = new ConvertReport();
            // parts a character's own prefab takes from another character's folder (Claire Gothic Lady: the body of Claire's
            // costume a is in pl2000/pl2008, a folder the game doesn't have). They belong to that character: before, the folder's
            // character got them (an Ada outfit) and Claire's costume kept the game's body. mdf2 path -> group of the prefab
            var foreignOwner = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
            foreach (var g in groups)
                foreach (var c in Costumes.ModTable(modRoot, g))
                    foreach (var p in c.Value.Values)
                    {
                        var fm = p.Mdf != null ? Regex.Match(p.Mdf, @"^sectionroot/character/player/(pl\d{4})/", RegexOptions.IgnoreCase) : Match.Empty;
                        if (fm.Success && !string.Equals(fm.Groups[1].Value, g, StringComparison.OrdinalIgnoreCase)) foreignOwner[p.Mdf.ToLowerInvariant()] = g;
                    }
            // (the folders that give parts away are read first, so the parts are there when their owner is read)
            var donors = new HashSet<string>(foreignOwner.Keys.Select(k => k.Split('/')[3]), StringComparer.OrdinalIgnoreCase);
            groups = groups.OrderBy(g => donors.Contains(g) ? 0 : 1).ThenBy(g => g, StringComparer.Ordinal).ToList();
            var externalFiles = Re2Resources.IndexExternal(modRoot);
            string jsonDir = OutfitManifest.DirectoryPath(outRoot);
            if (!dry) Directory.CreateDirectory(jsonDir);
            var outfitParts = new Re2OutfitParts(modRoot, outRoot, paks, opts, report, foreignOwner);
            var pictures = new Re2MenuPictures(modRoot, outRoot, plats, opts, report);
            var manifest = new Re2OutfitManifest(paks, modRoot, jsonDir, slug, displayName, opts, report, pictures);

            foreach (var group in groups)
            {
                var files = new Re2GroupFiles(modRoot, group, slug, plats, opts);
                var resources = new Re2Resources(modRoot, outRoot, paks, opts, report, files, externalFiles);
                resources.CopyGroupFiles();
                var byPart = outfitParts.Build(files, resources);
                resources.CopyReferencedExternalFiles();
                outfitParts.IncludeBorrowedParts(group, byPart);
                manifest.WriteGroup(files, byPart);
            }
            return report;
        }

        /// <summary>The costume-menu picture the mod brings for one of these game costumes (a .tex; the non-RT one first), or null.</summary>
        public static string MenuPictureFile(string modRoot, string character, IEnumerable<int> costumes) =>
            Re2MenuPictures.MenuPictureFile(modRoot, character, costumes);
    }
}
