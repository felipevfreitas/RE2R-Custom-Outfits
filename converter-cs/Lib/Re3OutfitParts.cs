using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text.RegularExpressions;
using Model = CustomOutfits.Re3.Model;

namespace CustomOutfits
{
    internal sealed class Re3OutfitParts
    {
        private readonly string slug;
        private readonly ConvertOptions opts;
        private readonly ConvertReport report;
        private readonly Re3Resources resources;
        private readonly Re3Materials materials;
        private readonly Dictionary<Model, CostumeTable> tables;

        internal Re3OutfitParts(string slug, ConvertOptions opts, ConvertReport report, Re3Resources resources,
            Re3Materials materials, Dictionary<Model, CostumeTable> tables)
        {
            this.slug = slug;
            this.opts = opts;
            this.report = report;
            this.resources = resources;
            this.materials = materials;
            this.tables = tables;
        }

        internal (Dictionary<string, List<Variant>> ByPart, Dictionary<Variant, Model> Models,
            Dictionary<Variant, List<string>> Missing) Build(string menu)
        {
            var mapFn = resources.TextureMapper(menu);
            var byPart = new Dictionary<string, List<Variant>>();
            var variantModel = new Dictionary<Variant, Model>();
            var primary = new HashSet<Variant>(); // the mod ships the mesh or the material of this part
            var pending = new Dictionary<Variant, (Re3Materials.Unit Material, Action CopyParts)>();
            var missingOf = new Dictionary<Variant, List<string>>(); // files the material needs that nobody has
            var done = new Dictionary<string, Variant>(StringComparer.OrdinalIgnoreCase); // model|part|mdf -> variant
            foreach (var m in Re3.Models.Where(x => x.Menu == menu))
            {
                foreach (var c in tables[m])
                {
                    foreach (var kv in c.Value)
                    {
                        string part = kv.Key;
                        var e = kv.Value;
                        string dkey = m.Id + "|" + part + "|" + e.Mdf;
                        if (done.TryGetValue(dkey, out var already))
                        {
                            if (already != null) already.Direct.Add(c.Key);
                            continue;
                        }
                        done[dkey] = null;

                        var material = materials.Rewrite(e.Mdf, mapFn);
                        if (material == null) continue;

                        bool modMesh = resources.Has(e.Mesh), modSkin = e.Skin != e.Mesh && resources.Has(e.Skin), modChain = resources.Has(e.Chain);
                        if (!material.FromMod && !modMesh && !modSkin && !modChain && material.Changed == 0) continue;

                        string mdfCustom = resources.CustomOf(menu, e.Mdf);
                        void CopyParts()
                        {
                            if (modMesh) resources.CopyMod(menu, e.Mesh);
                            if (modSkin) resources.CopyMod(menu, e.Skin);
                            if (modChain) resources.CopyMod(menu, e.Chain);
                        }

                        var v = new Variant
                        {
                            Key = VariantKey(e.Mdf) + (m.Id == menu ? "" : "@" + m.Id),
                            Replaces = e.Mdf,
                            SrcMesh = e.Mesh, // (to draw the outfit)
                            Mdf = mdfCustom,
                            Mesh = modMesh ? resources.CustomOf(menu, e.Mesh) : resources.BaseHas(e.Mesh) ? resources.BaseCustom(menu, e.Mesh) : e.Mesh,
                            // the outfit is worn over any costume, so it carries the skin mesh and the physics
                            // (chain) of the body it was made for, not the ones of the costume the game has on
                            SkinMesh = modSkin ? resources.CustomOf(menu, e.Skin) : e.Skin != e.Mesh && resources.BaseHas(e.Skin) ? resources.BaseCustom(menu, e.Skin) : (e.Skin != null && e.Skin != e.Mesh ? e.Skin : null),
                            Chain = modChain ? resources.CustomOf(menu, e.Chain) : resources.BaseHas(e.Chain) ? resources.BaseCustom(menu, e.Chain) : e.Chain,
                            Textures = material.Batch.CustomTexturePaths(requireTexExtension: false),
                        };
                        if (opts.BaseRoot != null)
                            v.Layer = Layers.Make(material.FromMod && !resources.SameAsBase(e.Mdf), modMesh && !resources.SameAsBase(e.Mesh),
                                modSkin && !resources.SameAsBase(e.Skin), modChain && !resources.SameAsBase(e.Chain),
                                material.Batch.Original, material.Batch.FirstRewritten, $"custom_outfits/{menu}/{slug}", resources.SameAsBase);
                        done[dkey] = v;
                        variantModel[v] = m;
                        pending[v] = (material, CopyParts);
                        if (material.FromMod || modMesh || material.FromBase || resources.BaseHas(e.Mesh)) primary.Add(v);
                        v.Direct.Add(c.Key);
                        if (!byPart.TryGetValue(part, out var list)) byPart[part] = list = new List<Variant>();
                        list.Add(v);
                        report.Units.Add(new UnitInfo { Character = menu, Dir = e.Mdf, Part = part, V = v, MdfSource = material.FromMod ? "mod" : "pak", Rewritten = material.Changed, HasChain = modChain, HasBlend = modSkin });
                    }
                }
            }

            // One Body (Face, Hair) selector per character: the chosen outfit is worn over any costume of the game,
            // and the variant follows the story stage. So only the parts the mod really replaces (mesh or
            // material) count; parts touched just because they share a replaced texture are dropped, unless the
            // mod only has textures. Every costume of a model then gets the variant of its own costume, else one
            // of the same stage (clean / injured), else the first.
            foreach (var part in byPart.Keys.ToList())
            {
                var all = byPart[part];
                bool anyPrimary = all.Any(primary.Contains);
                var kept = new List<Variant>();
                foreach (var m in Re3.Models.Where(x => x.Menu == menu))
                {
                    var mine = all.Where(v => variantModel[v] == m && (!anyPrimary || primary.Contains(v))).ToList();
                    if (mine.Count == 0) continue;
                    kept.AddRange(mine);
                    foreach (var c in tables[m].Where(t => t.Value.ContainsKey(part)).Select(t => t.Key))
                    {
                        var v = mine.FirstOrDefault(x => x.Direct.Contains(c))
                            ?? mine.FirstOrDefault(x => x.Direct.Any(d => StageOf(m, d) == StageOf(m, c)))
                            ?? mine[0];
                        Assign(v, m, c);
                    }
                }
                byPart[part] = kept;
                foreach (var v in kept)
                {
                    var (material, copyParts) = pending[v];
                    materials.Write(v.Mdf, material);
                    copyParts();
                }
                foreach (var v in kept)
                {
                    var missing = materials.CheckDependencies(part, pending[v].Material);
                    if (missing.Count > 0)
                        missingOf[v] = missing;
                }
            }
            report.Units.RemoveAll(u => u.Character == menu && !byPart.Values.Any(l => l.Contains(u.V)));

            // Copy textures after selecting which material variants the outfit uses.
            foreach (var list in byPart.Values)
                foreach (var v in list)
                    resources.CopyTextures(menu, v.Textures);

            return (byPart, variantModel, missingOf);
        }

        // variant key: the material's name ("pl2010"); a material in a folder of the mod's own gets that folder in front
        // ("ac201a_pl2001", "kgmali_pl2001": a pack can have one per costume with the same file name)
        private static string VariantKey(string mdf)
        {
            string name = Path.GetFileName(mdf).Replace(".mdf2", "");
            if (!mdf.StartsWith(Re3.PlayerRoot + "/", StringComparison.OrdinalIgnoreCase)) return name;
            string top = mdf.Substring(Re3.PlayerRoot.Length + 1).Split('/')[0];
            return Regex.IsMatch(top, @"^pl\d{4}$", RegexOptions.IgnoreCase) ? name : top.ToLowerInvariant() + "_" + name;
        }

        // story stage of a costume: Jill's costume 2 is the injured one, everything else is clean
        private static string StageOf(Model m, int costume) => m.Id == "jill" && costume == 2 ? "injured" : "clean";

        // main model: the variant's own costumes; other models of the same character (infected, dream...): "also"
        private static void Assign(Variant v, Model m, int costume)
        {
            if (m.Id == m.Menu) { if (!v.Costumes.Contains(costume)) v.Costumes.Add(costume); return; }
            v.Also = v.Also ?? new List<KeyValuePair<string, List<int>>>();
            var e = v.Also.FirstOrDefault(a => a.Key == m.Id);
            if (e.Key == null) v.Also.Add(e = new KeyValuePair<string, List<int>>(m.Id, new List<int>()));
            e.Value.Add(costume);
        }

    }
}
