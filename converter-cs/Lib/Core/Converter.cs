// Converter.cs - shared helpers of every game conversion: platform folders, mdf2 versions, the game paks and costume tables
// (cached per game folder), the switched-off parts, the RE2 menu picture lookup. The RE2 conversion itself is Re2/Re2.cs.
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

        /// <summary>The costume-menu picture the mod brings for one of these game costumes (a .tex; the non-RT one first), or null.</summary>
        public static string MenuPictureFile(string modRoot, string character, IEnumerable<int> costumes) =>
            Re2MenuPictures.MenuPictureFile(modRoot, character, costumes);
    }
}
