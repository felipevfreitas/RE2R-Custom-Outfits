using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text.RegularExpressions;

namespace CustomOutfits
{
    // Resource paths and copies for one character group in a converted RE2 option.
    internal sealed class Re2Resources
    {
        private static readonly string[] TexVers = { "10", "34" }; // non-RT, RT
        private readonly string modRoot, baseRoot;
        private readonly GamePaks paks;
        private readonly ConvertReport report;
        private readonly ResourceCopies copies;
        private readonly Re2GroupFiles files;
        private readonly Dictionary<string, List<NativeFile>> extTex;
        private readonly Dictionary<string, string> remap = new Dictionary<string, string>();
        private readonly HashSet<string> extUsed = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        private readonly HashSet<string> rtexKeep = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        private readonly Dictionary<string, bool> absentTex = new Dictionary<string, bool>(StringComparer.OrdinalIgnoreCase);
        private readonly List<string> texFixed = new List<string>();
        internal readonly List<string> DlcSwapped = new List<string>();

        internal Re2Resources(string modRoot, string outRoot, GamePaks paks, ConvertOptions opts, ConvertReport report,
            Re2GroupFiles files, Dictionary<string, List<NativeFile>> extTex)
        {
            this.modRoot = modRoot;
            this.paks = paks;
            this.report = report;
            this.files = files;
            this.extTex = extTex;
            baseRoot = opts.BaseRoot;
            copies = new ResourceCopies(outRoot, report, opts.DryRun);
            // map: original virtual path (lowercase, no version) -> custom path
            foreach (var rel in files.Main.Concat(files.Streaming).Distinct())
            {
                if (ModFiles.IsVersionedTexture(rel))
                    remap[$"{files.GamePath}/{ModFiles.StripVer(rel)}".ToLowerInvariant()] = $"{files.OutfitPath}/{ModFiles.StripVer(rel)}".ToLowerInvariant();
            }
            // textures the add-on needs from the option it is for (it does not bring them): the custom path of that option
            foreach (var rel in files.BaseSources.Keys)
                if (ModFiles.IsVersionedTexture(rel))
                {
                    string vk = $"{files.GamePath}/{ModFiles.StripVer(rel)}".ToLowerInvariant();
                    if (!remap.ContainsKey(vk)) remap[vk] = $"{files.BaseOutfitPath}/{ModFiles.StripVer(rel)}".ToLowerInvariant();
                }
        }

        internal static Dictionary<string, List<NativeFile>> IndexExternal(string modRoot)
        {
            // every .tex (and .mmtr master material, .rtex record texture: mods ported from RE3 bring their own) in the mod:
            // virtual path (lowercase, no version) -> (natives folder, file path relative to it)
            var extTex = new Dictionary<string, List<NativeFile>>(StringComparer.OrdinalIgnoreCase);
            foreach (var pl in Converter.Platforms)
                foreach (var natives in new[] { $"natives/{pl}", $"natives/{pl}/streaming" })
                    foreach (var rel in ModFiles.ListFiles(ModFiles.OsPath(modRoot, natives)))
                    {
                        if (!Regex.IsMatch(rel, @"\.(tex|mmtr|rtex)\.\d+$", RegexOptions.IgnoreCase)) continue;
                        if (!natives.EndsWith("/streaming") && rel.StartsWith("streaming/", StringComparison.OrdinalIgnoreCase)) continue;
                        string key = ModFiles.VirtualPath(rel);
                        if (!extTex.TryGetValue(key, out var files)) extTex[key] = files = new List<NativeFile>();
                        files.Add(new NativeFile(natives, rel));
                    }
            return extTex;
        }

        // where a file the mod keeps outside the character folder goes, inside the outfit folder: _x/<6-char hash of its folder>/<name>.
        // (Was _ext/<full original path>: "CR-AW BDSM Nekomusume" ported from RE3 has textures 9 folders deep, and the path in the
        // temp folder and in the game passed the 260-character limit of Windows: "Could not find a part of the path", 2026-12-10.)
        private static string ExtRel(string lp)
        {
            int cut = lp.LastIndexOf('/');
            string dir = cut < 0 ? "" : lp.Substring(0, cut), name = lp.Substring(cut + 1);
            uint h = ModNames.Hash(dir);
            return $"_x/{h & 0xFFFFFF:x6}/{name}";
        }

        // the engine's neutral texture of the same kind (all in the game itself): normal/roughness, occlusion, a mask (black = no
        // effect), else white
        private static string NeutralTexture(string lp)
        {
            string name = Path.GetFileName(lp);
            if (Regex.IsMatch(name, @"_nrm", RegexOptions.IgnoreCase)) return "systems/rendering/NullNormalRoughness.tex";
            if (Regex.IsMatch(name, @"_atos", RegexOptions.IgnoreCase)) return "systems/rendering/NullATOS.tex";
            if (Regex.IsMatch(name, @"_msk|mask", RegexOptions.IgnoreCase)) return "systems/rendering/NullBlack.tex";
            return "systems/rendering/NullWhite.tex";
        }

        private bool AbsentFromGame(string lp)
        {
            if (absentTex.TryGetValue(lp, out var r)) return r;
            return absentTex[lp] = !TexVers.Any(ver => paks.HasTexture("x64", lp, ver));
        }

        // record textures (.rtex: render targets of the blood/dirt effects) the mod brings and the game lacks keep their path
        // (the game may tie them to it) and go in the package as they are; their names (escape/.../pl2000_body.rtex) are the RE3
        // port's own, so no game file is replaced
        internal string MapTexture(string p)
        {
            string lp = p.ToLowerInvariant();
            if (lp.EndsWith(".rtex"))
            {
                if (extTex.TryGetValue(lp, out var rf) && !rf.Any(x => paks.ExistsAny($"natives/x64/{x.Rel}"))) rtexKeep.Add(lp);
                return null;
            }
            if (remap.TryGetValue(lp, out var np)) return np;
            if (extTex.ContainsKey(lp) && !lp.StartsWith(files.GamePath + "/"))
            {
                extUsed.Add(lp);
                return $"{files.OutfitPath}/{ExtRel(lp)}";
            }
            // A texture from an uninstalled DLC can keep the whole material from loading.
            if (lp.EndsWith(".tex") && !lp.StartsWith("custom_outfits/") && !lp.StartsWith("systems/") && AbsentFromGame(lp))
            {
                DlcSwapped.Add(p);
                return NeutralTexture(lp);
            }
            return null;
        }

        // master materials the mod brings (RE3 ports: the RE2 game has no Record_Player_Cloth_RE3.mmtr; without it the
        // material never gets ready and the outfit "does not load", 2026-12-10): copied like the textures above
        internal string MapMasterMaterial(string p)
        {
            string lp = p.ToLowerInvariant();
            if (!extTex.ContainsKey(lp) || lp.StartsWith(files.GamePath + "/")) return null;
            extUsed.Add(lp);
            return $"{files.OutfitPath}/{ExtRel(lp)}";
        }

        private void Copy(string natives, string rel)
        {
            string dst = copies.Prepare(natives, files.OutfitPath, rel.ToLowerInvariant());
            if (dst == null) return;
            string src = ModFiles.OsPath(modRoot, natives, files.GamePath, rel);
            if (Regex.IsMatch(rel, @"\.mesh\.1808312334$", RegexOptions.IgnoreCase))
            {
                // meshes with per-bone bounding boxes missing vanish at some camera angles: completed here
                int added = Mesh.CopyFixed(src, dst);
                if (added > 0)
                    report.Warnings.Add($"{files.Character} {ModFiles.PosixBase(rel)}: the mod's mesh was missing {added} bone bounding box(es); added (otherwise the outfit vanishes at some camera angles).");
            }
            else if (TexFix.CopyFixed(src, dst) is string fixedTex) texFixed.Add($"{ModFiles.PosixBase(rel)} ({fixedTex})");
        }

        internal void CopyGroupFiles()
        {
            foreach (var rel in files.Main)
                if (!Regex.IsMatch(rel, @"\.mdf2\.\d+$", RegexOptions.IgnoreCase))
                    foreach (var pl in files.MainSources[rel]) Copy($"natives/{pl}", rel);
            foreach (var rel in files.Streaming)
                foreach (var pl in files.StreamingSources[rel]) Copy($"natives/{pl}/streaming", rel);
        }

        internal void CopyReferencedExternalFiles()
        {
            foreach (var key in extUsed.OrderBy(k => k, StringComparer.Ordinal))
                foreach (var file in extTex[key])
                {
                    string dst = copies.Prepare(file.Natives, files.OutfitPath, ExtRel(key) + ModFiles.VersionSuffix(file.Rel));
                    if (dst == null) continue;
                    if (TexFix.CopyFixed(file.FullPath(modRoot), dst) is string fixedTex) texFixed.Add($"{ModFiles.PosixBase(file.Rel)} ({fixedTex})");
                }
            if (texFixed.Count > 0)
                report.Warnings.Add($"{files.Character}: {texFixed.Count} texture(s) of the mod had a broken header (the game crashes loading them); fixed: {string.Join(", ", texFixed)}.");

            foreach (var key in rtexKeep.OrderBy(k => k, StringComparer.Ordinal))
                foreach (var file in extTex[key])
                {
                    string dst = copies.Prepare(file.Natives, file.Rel.ToLowerInvariant());
                    if (dst != null) File.Copy(file.FullPath(modRoot), dst, true);
                }
        }

        // An add-on can contain the same file as its base option.
        internal bool SameAsBase(string key, bool stream = false)
        {
            if (key == null) return false;
            var src = stream ? files.StreamingSources : files.MainSources;
            if (!src.TryGetValue(key, out var plats)) return false;
            string sub = stream ? "/streaming" : "";
            return plats.All(pl => Layers.SameFile(
                ModFiles.OsPath(modRoot, $"natives/{pl}{sub}", files.GamePath, key),
                ModFiles.OsPath(baseRoot, $"natives/{pl}{sub}", files.GamePath, key)));
        }

        internal bool SameTextureAsBase(string originalPath)
        {
            if (!originalPath.StartsWith(files.GamePath + "/")) return false;
            string rel = originalPath.Substring(files.GamePath.Length + 1);
            string key = files.Main.FirstOrDefault(r => ModFiles.StripVer(r).ToLowerInvariant() == rel);
            if (key != null) return SameAsBase(key);
            key = files.Streaming.FirstOrDefault(r => ModFiles.StripVer(r).ToLowerInvariant() == rel);
            return key != null && SameAsBase(key, true);
        }
    }
}
