using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text.RegularExpressions;

namespace CustomOutfits
{
    internal sealed class Re2OutfitParts
    {
        private readonly string modRoot, gameDir;
        private readonly Re2Materials materials;
        private readonly ConvertReport report;
        private readonly GamePaks paks;
        private readonly Dictionary<string, string> foreignOwner;
        private readonly Dictionary<string, List<KeyValuePair<string, Variant>>> movedIn =
            new Dictionary<string, List<KeyValuePair<string, Variant>>>(StringComparer.OrdinalIgnoreCase);

        internal Re2OutfitParts(string modRoot, string outRoot, GamePaks paks, ConvertOptions opts,
            ConvertReport report, Dictionary<string, string> foreignOwner)
        {
            this.modRoot = modRoot;
            this.paks = paks;
            this.report = report;
            this.foreignOwner = foreignOwner;
            gameDir = opts.GameDir;
            materials = new Re2Materials(modRoot, outRoot, paks, opts, report);
        }

        private static string PartOf(string baseName, int groupNum)
        {
            int off = int.Parse(baseName.Substring(2, 4)) - groupNum;
            if (off >= 0 && off < 50) return "body";
            if (off >= 50 && off < 70) return "face";
            if (off == 99) return "face"; // pl1099: the default face material (face_default / costume b prefabs)
            if (off >= 70 && off < 100) return "hair";
            return null;
        }

        internal List<KeyValuePair<string, List<Variant>>> Build(Re2GroupFiles files, Re2Resources resources)
        {
            string group = files.Group, character = files.Character;
            string virtGroup = files.GamePath, newVirtBase = files.OutfitPath, baseVirt = files.BaseOutfitPath;
            int groupNum = int.Parse(group.Substring(2));
            var main = files.Main;
            var streaming = files.Streaming;
            var baseMain = files.BaseSources;
            var byPart = new List<KeyValuePair<string, List<Variant>>>();
            // units: every folder with files (pl1070, pl1050/pl1050_01, ...)
            var dirs = new HashSet<string>(main.Where(r => r.Contains("/")).Select(ModFiles.PosixDir));
            foreach (var s in streaming) if (s.Contains("/")) dirs.Add(ModFiles.PosixDir(s));
            string Has(string rel, string pattern) =>
                main.FirstOrDefault(r => ModFiles.PosixDir(r) == rel && Regex.IsMatch(ModFiles.PosixBase(r), pattern, RegexOptions.IgnoreCase));

            // Units: normally the files of a folder are named after it (pl1070/pl1070.mdf2). Some mods put a part under another
            // folder (pl1079/pl1070.mdf2: the hair of costume c): the unit is then named after its files.
            var units = new List<(string Dir, string Bas)>();
            foreach (var d in dirs.OrderBy(d => d, StringComparer.Ordinal))
            {
                string folder = ModFiles.PosixBase(d);
                var own = main.Where(r => ModFiles.PosixDir(r) == d)
                    .Select(r => Regex.Match(ModFiles.PosixBase(r), @"^(pl\d{4}(?:_\d+)?)\.(?:mdf2|mesh)\.\d+$", RegexOptions.IgnoreCase))
                    .Where(m => m.Success).Select(m => m.Groups[1].Value).Distinct(StringComparer.OrdinalIgnoreCase).ToList();
                // a folder of the mod's own name (Claire Elegant Dress: pl100O, letter O, linked to costume c by the mod's
                // prefab) counts when it holds part files (pl1000.mdf2/.mesh); before, it was skipped and the body lost
                if (!Regex.IsMatch(folder, @"^pl\d{4}(_\d+)?$", RegexOptions.IgnoreCase) && own.Count == 0) continue;
                // (a folder can hold more than one: pl1099/pl1099.mdf2 is the default face, pl1099/pl1000.mdf2 the body of costume c)
                if (own.Count == 0) units.Add((d, folder));
                else foreach (var n in own) if (PartOf(n, groupNum) != null) units.Add((d, n));
            }
            // whether a costume of this character (the game's or the mod's prefabs) uses an mdf2
            CostumeTable hereGame = null, hereMod = null;
            bool UsedHere(string mdf)
            {
                hereGame = hereGame ?? Costumes.Table(paks, gameDir, group, looseFiles: false);
                hereMod = hereMod ?? Costumes.ModTable(modRoot, group);
                return hereGame.Concat(hereMod).Any(c => c.Value.Values.Any(p => string.Equals(p.Mdf, mdf, StringComparison.OrdinalIgnoreCase)));
            }
            foreach (var (dir, bas) in units)
            {
                string part = PartOf(bas, groupNum);
                if (part == null) { report.Warnings.Add($"{character} {dir}: unknown part, skipped"); continue; }
                string esc = Regex.Escape(bas);

                var material = materials.Rewrite(files, resources, dir, bas, esc);
                if (material == null) continue;

                // mesh: from the mod in the same folder, or from the parent folder (_NN variants), or the original
                string parentDir = Regex.IsMatch(bas, @"_\d+$") ? ModFiles.PosixDir(dir) : null;
                string parentBase = parentDir != null ? ModFiles.PosixBase(parentDir) : null;
                string modMesh = Has(dir, $"^{esc}\\.mesh\\.\\d+$");
                string parentMesh = parentDir != null ? Has(parentDir, $"^{Regex.Escape(parentBase)}\\.mesh\\.\\d+$") : null;
                string mesh = null;
                // add-on: the mesh of the option it is for (the add-on only brings the material)
                string baseMesh = baseVirt != null && modMesh == null && parentMesh == null
                    ? baseMain.Keys.FirstOrDefault(r => ModFiles.PosixDir(r) == dir && Regex.IsMatch(ModFiles.PosixBase(r), $"^{esc}\\.mesh\\.\\d+$", RegexOptions.IgnoreCase)) : null;
                if (modMesh != null) mesh = $"{newVirtBase}/{dir}/{bas}.mesh";
                else if (parentMesh != null) mesh = $"{newVirtBase}/{parentDir}/{parentBase}.mesh";
                else if (baseMesh != null) mesh = $"{baseVirt}/{dir}/{bas}.mesh";

                // only create an outfit if the mod changes something in this unit
                if (!material.FromMod && modMesh == null && parentMesh == null && material.Batch.Changed == 0) continue;

                materials.Write(files, dir, bas, material);

                // no custom mesh: path of the original mesh (the game always resolves it, from the pak or a loose file)
                if (mesh == null)
                {
                    string origBase = parentBase ?? bas, origDir = parentDir ?? dir;
                    mesh = $"{virtGroup}/{origDir}/{origBase}.mesh";
                }
                // (a unit named differently from its folder, pl1099/pl1000, takes the folder's chain: pl1099.chain; a face has no chain)
                string folderChain = main.FirstOrDefault(f => Regex.IsMatch(f, $"^{Regex.Escape(ModFiles.PosixBase(dir))}\\.chain\\.\\d+$", RegexOptions.IgnoreCase));
                string ownChain = main.FirstOrDefault(f => Regex.IsMatch(f, $"^{esc}\\.chain\\.\\d+$", RegexOptions.IgnoreCase));
                string chain = part == "face" ? null : ModFiles.PosixBase(dir) != bas ? (folderChain ?? ownChain) : (ownChain ?? folderChain);
                bool chainFromBase = false;
                if (chain == null && baseVirt != null)
                {
                    chain = baseMain.Keys.FirstOrDefault(f => Regex.IsMatch(f, $"^{esc}\\.chain\\.\\d+$", RegexOptions.IgnoreCase))
                        ?? baseMain.Keys.FirstOrDefault(f => Regex.IsMatch(f, $"^{Regex.Escape(ModFiles.PosixBase(dir))}\\.chain\\.\\d+$", RegexOptions.IgnoreCase));
                    chainFromBase = chain != null;
                }
                // face: ComputeSkinning uses <base>_blend.mesh (expressions); if the mod ships one, use it
                string srcMesh = modMesh != null ? $"{virtGroup}/{dir}/{bas}.mesh" : parentMesh != null ? $"{virtGroup}/{parentDir}/{parentBase}.mesh" : baseMesh != null ? $"{virtGroup}/{dir}/{bas}.mesh" : mesh;
                string meshDir = modMesh != null ? dir : parentMesh != null ? parentDir : null;
                string meshBase = modMesh != null ? bas : parentBase;
                string blend = meshDir != null ? Has(meshDir, $"^{Regex.Escape(meshBase)}_blend\\.mesh\\.\\d+$") : null;
                bool blendFromBase = false;
                if (blend == null && baseMesh != null)
                {
                    blend = baseMain.Keys.FirstOrDefault(r => ModFiles.PosixDir(r) == dir && Regex.IsMatch(ModFiles.PosixBase(r), $"^{esc}_blend\\.mesh\\.\\d+$", RegexOptions.IgnoreCase));
                    blendFromBase = blend != null;
                    meshDir = dir;
                }

                var v = new Variant
                {
                    Key = ModFiles.PosixBase(dir) == bas ? bas : ModFiles.PosixBase(dir) + "_" + bas, // (two units can share a name in different folders: pl1000/pl1000 and pl1099/pl1000)
                    Replaces = $"{virtGroup}/{dir}/{bas}.mdf2".ToLowerInvariant(), // original mdf2 that this variant replaces
                    Mdf = $"{newVirtBase}/{dir}/{bas}.mdf2".ToLowerInvariant(),
                    Mesh = mesh?.ToLowerInvariant(),
                    SrcMesh = srcMesh.ToLowerInvariant(),
                    SkinMesh = blend != null ? $"{(blendFromBase ? baseVirt : newVirtBase)}/{meshDir}/{ModFiles.StripVer(ModFiles.PosixBase(blend))}".ToLowerInvariant() : null,
                    Chain = chain != null ? $"{(chainFromBase ? baseVirt : newVirtBase)}/{ModFiles.StripVer(chain)}".ToLowerInvariant() : null,
                    Textures = material.Batch.CustomTexturePaths(requireTexExtension: true),
                    DlcSwapped = resources.DlcSwapped.Distinct(StringComparer.OrdinalIgnoreCase).ToList(),
                };
                // add-on: what it really changes over the option it is for (stacked add-ons, see Layers)
                if (baseVirt != null)
                {
                    string mdfKey = material.FromMod ? main.FirstOrDefault(r => ModFiles.PosixDir(r) == dir && Regex.IsMatch(ModFiles.PosixBase(r), $"^{esc}\\.mdf2\\.\\d+$", RegexOptions.IgnoreCase)) : null;
                    string meshKey = modMesh ?? parentMesh;
                    v.Layer = Layers.Make(material.FromMod && !resources.SameAsBase(mdfKey), meshKey != null && !resources.SameAsBase(meshKey),
                        blend != null && !blendFromBase && !resources.SameAsBase(blend), chain != null && !chainFromBase && !resources.SameAsBase(chain),
                        material.Batch.Original, material.Batch.FirstRewritten, newVirtBase, resources.SameTextureAsBase);
                }
                // (a part another character's prefab uses and no costume of this character does: that character's)
                if (foreignOwner.TryGetValue(v.Replaces, out var owner) && !UsedHere(v.Replaces))
                {
                    if (!movedIn.TryGetValue(owner, out var ml)) movedIn[owner] = ml = new List<KeyValuePair<string, Variant>>();
                    ml.Add(new KeyValuePair<string, Variant>(part, v));
                    report.Units.Add(new UnitInfo { Character = Costumes.CharOf(owner), Dir = dir, Part = part, V = v, MdfSource = material.Source, Rewritten = material.Batch.Changed, HasChain = chain != null, HasBlend = blend != null });
                    continue;
                }
                var list = byPart.FirstOrDefault(kv => kv.Key == part).Value;
                if (list == null) { list = new List<Variant>(); byPart.Add(new KeyValuePair<string, List<Variant>>(part, list)); }
                list.Add(v);
                report.Units.Add(new UnitInfo { Character = character, Dir = dir, Part = part, V = v, MdfSource = material.Source, Rewritten = material.Batch.Changed, HasChain = chain != null, HasBlend = blend != null });
            }

            return byPart;
        }

        internal void IncludeBorrowedParts(string group, List<KeyValuePair<string, List<Variant>>> byPart)
        {
            // parts of this character found in another character's folder (see foreignOwner)
            if (movedIn.TryGetValue(group, out var came))
                foreach (var kv in came)
                {
                    // (no physics of its own: the one the prefab gives it, e.g. Ada's pl2000.chain for that body)
                    if (kv.Value.Chain == null)
                        kv.Value.Chain = Costumes.ModTable(modRoot, group).SelectMany(c => c.Value.Values)
                            .FirstOrDefault(p => string.Equals(p.Mdf, kv.Value.Replaces, StringComparison.OrdinalIgnoreCase) && p.Chain != null)?.Chain?.ToLowerInvariant();
                    var list = byPart.FirstOrDefault(x => x.Key == kv.Key).Value;
                    if (list == null) { list = new List<Variant>(); byPart.Add(new KeyValuePair<string, List<Variant>>(kv.Key, list)); }
                    list.Add(kv.Value);
                }
        }
    }
}
