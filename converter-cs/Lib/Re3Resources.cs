using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text.RegularExpressions;

namespace CustomOutfits
{
    internal sealed class Re3Resources
    {
        internal const string TexVer = "190820018"; // non-RT
        private readonly string modRoot, slug;
        private readonly ConvertOptions opts;
        private readonly ConvertReport report;
        private readonly GamePaks paks;
        private readonly ResourceCopies copies;
        private readonly Dictionary<string, List<NativeFile>> byVirt, baseVirt;
        private readonly HashSet<string> transparentVirt = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        private readonly List<string> texFixed = new List<string>();
        private readonly List<string> meshFixed = new List<string>();
        private readonly Dictionary<string, string> rtexMap = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);

        internal Re3Resources(string modRoot, string outRoot, string slug, ConvertOptions opts, ConvertReport report,
            GamePaks paks, Dictionary<string, List<NativeFile>> byVirt, Dictionary<string, List<NativeFile>> baseVirt)
        {
            this.modRoot = modRoot;
            this.slug = slug;
            this.opts = opts;
            this.report = report;
            this.paks = paks;
            this.byVirt = byVirt;
            this.baseVirt = baseVirt;
            copies = new ResourceCopies(outRoot, report, opts.DryRun);
        }

        internal bool Has(string virt) => virt != null && byVirt.ContainsKey(virt);
        internal bool BaseHas(string virt) => virt != null && !Has(virt) && baseVirt.ContainsKey(virt);
        // the add-on brings this file, but it is a byte-for-byte copy of the option's (it doesn't change it)
        internal bool SameAsBase(string virt)
        {
            if (virt == null || !Has(virt) || !baseVirt.TryGetValue(virt, out var bl)) return false;
            var pairs = byVirt[virt].Select(f => (f, b: bl.FirstOrDefault(x => string.Equals(x.Natives, f.Natives, StringComparison.OrdinalIgnoreCase)
                && string.Equals(x.Rel, f.Rel, StringComparison.OrdinalIgnoreCase)))).Where(p => p.b != null).ToList();
            return pairs.Count > 0 && pairs.All(p => Layers.SameFile(p.f.FullPath(modRoot), p.b.FullPath(opts.BaseRoot)));
        }
        // where a mod file goes: custom_outfits/<menu character>/<slug>/<path after character/player/ (or full path)>
        // (files from outside the character folders go to x/<code>_<name>: their full paths are long, and Windows
        // paths are limited to 260 characters, also where Fluffy extracts the package)
        internal string CustomOf(string menu, string virt) => CustomIn(menu, slug, virt);
        internal string BaseCustom(string menu, string virt) => CustomIn(menu, opts.BaseSlug, virt);
        private static string CustomIn(string menu, string inSlug, string virt)
        {
            string v = virt.ToLowerInvariant();
            string rest = v.StartsWith(Re3.PlayerRoot + "/") ? v.Substring(Re3.PlayerRoot.Length + 1)
                : "x/" + ExternalFolderCode(v.Substring(0, Math.Max(0, v.LastIndexOf('/')))) + "_" + v.Substring(v.LastIndexOf('/') + 1);
            return $"custom_outfits/{menu}/{inSlug}/{rest}";
        }

        // A tiny texture (< 1 KB) that is fully transparent black: the "no dirt" placeholders some mods ship (8x8, old format).
        // Loaded as they are they crashed the game; leaving them out put Jill's dirt, stretched, on the mod's mesh; the
        // engine's NullBlack is opaque and turned the whole outfit pale. So they are rebuilt as a valid transparent texture.
        private bool BlankPlaceholder(NativeFile mf)
        {
            string file = mf.FullPath(modRoot);
            if (!ModFiles.IsVersionedTexture(mf.Rel) || new FileInfo(file).Length >= 1024) return false;
            try
            {
                var px = TexDecode.Mip0(File.ReadAllBytes(file), out _, out _, out _);
                return px != null && px.Length > 0 && px.All(b => b == 0);
            }
            catch { return false; }
        }
        // copies a mod file (all its versions) to dstVirt (without version); a texture also takes its
        // high-resolution copy from streaming/ along
        internal void CopyTo(string virt, string dstVirt)
        {
            foreach (var (src, dst) in new[] { (virt, dstVirt), ("streaming/" + virt, "streaming/" + dstVirt) })
            {
                if (!byVirt.TryGetValue(src, out var files)) continue;
                foreach (var f in files)
                {
                    string ver = ModFiles.VersionSuffix(f.Rel); // ".13", ".1902042334"...
                    string natives = f.Natives.ToLowerInvariant();
                    string path = copies.PrepareOnce(natives + "|" + dst + ver, natives, dst + ver);
                    if (path == null) continue;
                    // a blank placeholder (see BlankPlaceholder) is written again as a valid 16x16 transparent texture
                    if ((BlankPlaceholder(f) || transparentVirt.Contains(virt)) && int.TryParse(ver.TrimStart('.'), out int tv))
                        File.WriteAllBytes(path, Tex.Build(new byte[16 * 16 * 4], 16, 16, tv, true));
                    else if (Regex.IsMatch(path, @"\.mesh\.1902042334$", RegexOptions.IgnoreCase))
                    {
                        // same per-bone box gap as the RE2 meshes (the body vanishes at some camera angles), see Mesh
                        int added = Mesh.CopyFixed(f.FullPath(modRoot), path);
                        if (added > 0) meshFixed.Add($"{Path.GetFileName(ModFiles.StripVer(f.Rel))} ({added})");
                    }
                    else if (TexFix.CopyFixed(f.FullPath(modRoot), path) is string what)
                        texFixed.Add($"{Path.GetFileName(ModFiles.StripVer(f.Rel))} ({what})");
                }
            }
        }
        internal void CopyMod(string menu, string virt) => CopyTo(virt, CustomOf(menu, virt));

        internal void CopyTextures(string menu, IEnumerable<string> textures)
        {
            foreach (var texture in textures)
            {
                string original = byVirt.Keys.FirstOrDefault(k => CustomOf(menu, k).Equals(texture, StringComparison.OrdinalIgnoreCase));
                if (original != null) CopyMod(menu, original);
            }
        }

        // Record textures (.rtex: render targets the game draws into, like the face's pressure map) the mod brings under a
        // folder of its own (escape/character/player/wap100/pl2001/mesh/pl2001_rtt.rtex in "Jill The Girl in Red"): the game
        // only fills its own path, so the copy never got ready and the face never showed (2026-12-11, confirmed in game).
        // When the game has the same file under one of its character folders, the material points there; otherwise the
        // file goes in the package at its original path (like RE2's Converter), the game may tie it to that path.
        private string GameRtex(string lp)
        {
            if (rtexMap.TryGetValue(lp, out var known)) return known;
            string found = null;
            var mod = byVirt[lp];
            string ver = ModFiles.VersionSuffix(mod[0].Rel);
            if (!paks.ExistsAny($"natives/stm/{lp}{ver}"))
            {
                byte[] mine = File.ReadAllBytes(mod[0].FullPath(modRoot));
                var seg = lp.Split('/');
                if (seg.Length > 4 && seg[0] == "escape" && seg[1] == "character" && seg[2] == "player")
                    foreach (var g in Re3.Models.Select(m => m.Group).Distinct())
                    {
                        if (g == seg[3]) continue;
                        seg[3] = g;
                        string cand = string.Join("/", seg);
                        var game = paks.ReadAny($"natives/stm/{cand}{ver}");
                        if (game != null && game.AsSpan().SequenceEqual(mine)) { found = cand; break; }
                    }
                if (found == null)
                    foreach (var f in mod)
                    {
                        string natives = f.Natives.ToLowerInvariant(), relative = f.Rel.ToLowerInvariant();
                        string path = copies.PrepareOnce(natives + "|" + relative, natives, relative);
                        if (path != null) File.Copy(f.FullPath(modRoot), path, true);
                    }
            }
            return rtexMap[lp] = found;
        }

        internal Func<string, string> TextureMapper(string menu)
        {
            // textures of the mod (any folder) -> custom path; used by every material of this character
            // (a texture of the mod that is only a tiny placeholder, like the 104-byte 8x8 "blank" face_dirt some mods ship to
            // remove the dirt, is left out: the material keeps the game's own texture. Those placeholders crashed the game when
            // loaded as a resource of their own.)
            bool IsPlaceholder(NativeFile mf) => new FileInfo(mf.FullPath(modRoot)).Length < 1024;
            // (blank placeholders are kept: CopyTo rebuilds them, see BlankPlaceholder)
            return p =>
            {
                string lp = p.ToLowerInvariant();
                if (lp.EndsWith(".rtex") && Has(lp)) return GameRtex(lp);
                if (BaseHas(lp)) return ModFiles.IsVersionedTexture(baseVirt[lp][0].Rel) ? BaseCustom(menu, p) : null;
                if (!Has(lp) || !ModFiles.IsVersionedTexture(byVirt[lp][0].Rel)) return null;
                if (byVirt[lp].All(f => IsPlaceholder(f) && !BlankPlaceholder(f)))
                {
                    if (paks.HasTexture("stm", p, TexVer)) return null;
                    transparentVirt.Add(lp);
                }
                return CustomOf(menu, p);
            };

        }

        internal void WarnFileFixes()
        {
            if (meshFixed.Count > 0)
                report.Warnings.Add($"{meshFixed.Count} mesh(es) of the mod were missing bone bounding boxes; added (otherwise the outfit vanishes at some camera angles): {string.Join(", ", meshFixed)}.");
            if (texFixed.Count > 0)
                report.Warnings.Add($"{texFixed.Count} texture(s) of the mod had a broken header (the game crashes loading them); fixed: {string.Join(", ", texFixed)}.");
        }

        private static string ExternalFolderCode(string folder) => (ModNames.Hash(folder) % 1679616).ToString("x5");
    }
}
