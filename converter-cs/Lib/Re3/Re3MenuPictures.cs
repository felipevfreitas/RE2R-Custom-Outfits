using System;
using System.Collections.Generic;
using System.Linq;
using System.Text.RegularExpressions;

namespace CustomOutfits
{
    internal sealed class Re3MenuPictures
    {
        private readonly string modRoot, slug;
        private readonly MenuThumbnails thumbnails;
        private readonly Dictionary<string, List<NativeFile>> byVirt;
        private readonly int[] thumbVers;

        internal Re3MenuPictures(string modRoot, string outRoot, string slug, ConvertOptions opts, ConvertReport report,
            Dictionary<string, List<NativeFile>> byVirt)
        {
            this.modRoot = modRoot;
            this.slug = slug;
            this.byVirt = byVirt;
            // Menu pictures: both builds of RE3 read natives/stm, so a picture is written only in the version of the installed
            // game (.190820018 non-RT, .34 RT); both only when the version is unknown. A thumbnail.tex.34 next to the
            // .190820018 one crashed non-RT games of players ("createTexture2D failed"; deleting the .34 fixed it, 2026-12-12).
            string build = GameBuilds.Detect("re3", opts.GameDir);
            thumbVers = build == GameBuilds.NonRt ? new[] { 190820018 } : build == GameBuilds.Rt ? new[] { 34 } : new[] { 190820018, 34 };
            thumbnails = new MenuThumbnails(outRoot, thumbVers.Select(ver => ("natives/stm", ver)).ToArray(), opts, report);
        }

        // the menu picture of the mod for this outfit: Jill's pictures are 00_00 (default), 00_01 (S.T.A.R.S.), 00_02 (classic)
        private List<NativeFile> MenuPicture(string character, Variant v)
        {
            if (character != "jill" || v == null) return null;
            int c = v.Direct.Count > 0 ? v.Direct[0] : v.Costumes.Count > 0 ? v.Costumes[0] : 0; // the costume whose files the mod replaces (S.T.A.R.S. = 3)
            string idx = c == 3 ? "01" : c == 5 ? "02" : "00";
            if (!byVirt.TryGetValue($"escape/ui/ui0600/tex/ui0601_00_{idx}_iam.tex", out var l)) return null;
            l = l.Where(x => Regex.IsMatch(x.Rel, @"\.tex\.\d+$")).ToList();
            return l.Count > 0 ? l : null;
        }

        // the mod's own pictures: only those of the installed version, when the mod has one
        private List<NativeFile> ForBuild(List<NativeFile> pics)
        {
            var mine = pics.Where(p => thumbVers.Any(v => p.Rel.EndsWith(".tex." + v, StringComparison.OrdinalIgnoreCase))).ToList();
            return mine.Count > 0 ? mine : pics;
        }

        private IEnumerable<(string Natives, string File)> NativeSources(string menu, Variant variant)
        {
            var pictures = MenuPicture(menu, variant);
            return pictures == null ? null : ForBuild(pictures).Select(p => ("natives/stm", p.FullPath(modRoot)));
        }

        internal void WriteVariants(string menu, List<Variant> variants)
        {
            foreach (var variant in variants.Where(v => !(v.Key ?? "").Contains("@")
                && v.Direct.Any(c => Core.Re3Menu.TryGetValue(menu, out var costumes) && Array.IndexOf(costumes, c) >= 0)))
            {
                thumbnails.WriteVariant($"custom_outfits/{menu}/{slug}", $"{menu}|body|{variant.Key}", variant,
                    () => NativeSources(menu, variant), useDrawnVariants: false);
            }
        }

        internal void WriteBody(string menu, Variant variant, JObj entry) =>
            thumbnails.WriteBody($"custom_outfits/{menu}/{slug}", menu, entry, () => NativeSources(menu, variant));
    }
}
