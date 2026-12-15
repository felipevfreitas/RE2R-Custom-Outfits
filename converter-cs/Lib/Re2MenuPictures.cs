using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text.RegularExpressions;

namespace CustomOutfits
{
    internal sealed class Re2MenuPictures
    {
        private readonly string modRoot;
        private readonly MenuThumbnails thumbnails;

        internal Re2MenuPictures(string modRoot, string outRoot, List<string> plats, ConvertOptions opts, ConvertReport report)
        {
            this.modRoot = modRoot;
            var formats = plats.Select(pl => ($"natives/{pl}", pl == "stm" ? 34 : 10)).ToArray();
            thumbnails = new MenuThumbnails(outRoot, formats, opts, report);
        }

        internal void WriteVariants(Re2GroupFiles files, string part, List<Variant> variants)
        {
            foreach (var variant in variants.Where(v => v.Direct.Count > 0))
                thumbnails.WriteVariant(files.OutfitPath, $"{files.Character}|{part}|{variant.Key}", variant,
                    () => NativeSources(MenuPictureOf(modRoot, files.Character, variant.Direct)), useDrawnVariants: true);
        }

        internal void WriteBody(Re2GroupFiles files, ICollection<string> families, List<Variant> variants, JObj entry) =>
            thumbnails.WriteBody(files.OutfitPath, files.Character, entry,
                () => NativeSources(MenuPicture(modRoot, files.Character, families, variants)));

        private static IEnumerable<(string Natives, string File)> NativeSources(List<(string Plat, string File)> pictures) =>
            pictures?.Select(p => ($"natives/{p.Plat}", p.File));

        // Character code in the costume-menu picture names (ui0601_<code>_<costume>): only Leon and Claire have them.
        private static readonly Dictionary<string, string> MenuPictureChar = new Dictionary<string, string> { ["leon"] = "00", ["claire"] = "01" };

        // The number in ui0601_<code>_<NN> is the entry's place in the game's costume menu, not the costume: 00 and 01 are the two
        // story entries (normal, alternative), then the costumes the menu lists, in its order (normal, alternative, extras).
        // Claire (checked with two mods, 2026-11-21): 02 Jacket (0), 03 Tank top (3), 04 Classic Jacket (5), 05 Classic Tank top (8),
        // 06 Noir (a), 07 Military (b), 08 Elza Walker (c). Leon: same rule over his menu list (not checked with a mod).
        private const int StoryNormal = 16, StoryAlt = 17; // the game's own numbers of the two story entries
        private static readonly Dictionary<string, int[]> MenuOrder = new Dictionary<string, int[]>
        {
            // the DLC costumes come in the order of the game's menu, not by number: Claire 06 = Military (b), 07 = Noir (a)
            // (testarossa's pictures, 2026-11-26: 06 dated like its Military files, 07 like its Noir files; TFD Nell, a
            // Military skin, names its picture 06). Leon by the same rule, b (Arklay Sheriff) before a (Noir): not verified.
            ["claire"] = new[] { 0, 3, 5, 8, 11, 10, 12, 13 },
            ["leon"] = new[] { 0, 1, 3, 5, 8, 11, 10, 13 },
        };

        // picture number of a game costume (or a story entry), or -1 when the menu has no entry for it (the dirty stages)
        private static int MenuPictureIndex(string character, int costume)
        {
            if (costume == StoryNormal) return 0;
            if (costume == StoryAlt) return 1;
            if (!MenuOrder.TryGetValue(character, out var order)) return -1;
            int i = Array.IndexOf(order, costume);
            return i < 0 ? -1 : i + 2;
        }

        /// <summary>The costume-menu picture the mod brings for the costume its game-menu entry stands for:
        /// normal outfit = the story entry's picture (else its costumes), alternative = the same, extra = the costume it replaces.
        /// One file per platform folder (x64/stm), or null.</summary>
        private static List<(string Plat, string File)> MenuPicture(string modRoot, string character, ICollection<string> families, List<Variant> variants)
        {
            var order = new List<int>();
            if (families.Contains("normal")) order.AddRange(new[] { StoryNormal, 0, 1, 2, 3, 4 });
            else if (families.Contains("alt")) order.AddRange(new[] { StoryAlt, 5, 6, 7, 8, 9 });
            else order.AddRange(variants.SelectMany(v => v.Direct).Distinct().OrderBy(c => c));
            // a mod with a single costume-menu picture under another number (TFD Nell TFO replaces Military, 07, but names its
            // picture 06): that picture is still the outfit's, rather than the mod's screenshot cropped
            return MenuPictureOf(modRoot, character, order, true);
        }

        /// <summary>The costume-menu picture the mod brings for one of these game costumes (a .tex; the non-RT one first), or null.</summary>
        internal static string MenuPictureFile(string modRoot, string character, IEnumerable<int> costumes)
        {
            if (modRoot == null || character == null) return null;
            return MenuPictureOf(modRoot, character, costumes)?.Select(x => x.File).OrderBy(f => f.EndsWith(".10") ? 0 : 1).FirstOrDefault();
        }

        /// <summary>The mod's costume-menu picture for the first of these game costumes that has one.</summary>
        private static List<(string Plat, string File)> MenuPictureOf(string modRoot, string character, IEnumerable<int> order, bool loneFallback = false)
        {
            if (!MenuPictureChar.TryGetValue(character, out var code)) return null;
            var found = new Dictionary<int, List<(string, string)>>();
            foreach (var pl in Converter.Platforms)
            {
                string dir = ModFiles.OsPath(modRoot, $"natives/{pl}/sectionroot/ui/ui0600/tex");
                if (!Directory.Exists(dir)) continue;
                foreach (var f in Directory.GetFiles(dir))
                {
                    var m = Regex.Match(Path.GetFileName(f), $@"^ui0601_{code}_(\d\d)_iam\.tex\.\d+$", RegexOptions.IgnoreCase);
                    if (!m.Success) continue;
                    int c = int.Parse(m.Groups[1].Value);
                    if (!found.TryGetValue(c, out var l)) found[c] = l = new List<(string, string)>();
                    l.Add((pl, f));
                }
            }
            foreach (int c in order)
            {
                int n = MenuPictureIndex(character, c);
                if (n >= 0 && found.TryGetValue(n, out var files)) return files;
            }
            return loneFallback && found.Count == 1 ? found.Values.First() : null;
        }

    }
}
