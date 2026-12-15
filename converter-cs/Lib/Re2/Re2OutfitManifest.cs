using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text.RegularExpressions;

namespace CustomOutfits
{
    internal sealed class Re2OutfitManifest
    {
        private static readonly string[] MeshVers = { "1808312334", "2109108288" }; // non-RT, RT
        private readonly GamePaks paks;
        private readonly string modRoot, gameDir, jsonDir, slug, displayName;
        private readonly ConvertOptions opts;
        private readonly ConvertReport report;
        private readonly Re2MenuPictures pictures;
        private readonly bool dry;

        internal Re2OutfitManifest(GamePaks paks, string modRoot, string jsonDir, string slug, string displayName,
            ConvertOptions opts, ConvertReport report, Re2MenuPictures pictures)
        {
            this.paks = paks;
            this.modRoot = modRoot;
            this.jsonDir = jsonDir;
            this.slug = slug;
            this.displayName = displayName;
            this.opts = opts;
            this.report = report;
            this.pictures = pictures;
            gameDir = opts.GameDir;
            dry = opts.DryRun;
        }

        internal void WriteGroup(Re2GroupFiles files, List<KeyValuePair<string, List<Variant>>> byPart)
        {
            string character = files.Character, group = files.Group;
            // one outfit per part, with the story variants inside
            var table = Costumes.Table(paks, gameDir, group);
            // prefabs shipped by the mod itself take priority (e.g. PS1 links costume b back to the normal face/hair)
            var modTable = Costumes.ModTable(modRoot, group);
            MoveBodyToItsSkeleton(modTable, modRoot, paks, gameDir, group, report);
            foreach (var kv in modTable)
            {
                if (!table.TryGetValue(kv.Key, out var parts)) table[kv.Key] = parts = new Dictionary<string, CostumePart>();
                foreach (var p in kv.Value) parts[p.Key] = p.Value;
            }
            // files of the versions switched off in the window (before they are taken out below)
            var offReplaces = new HashSet<string>(byPart.SelectMany(kv => kv.Value.Where(v => opts.IsDisabled(character, kv.Key, v.Key)).Select(v => v.Replaces))
                .Where(x => x != null), StringComparer.OrdinalIgnoreCase);
            foreach (var kv in byPart)
            {
                string part = kv.Key;
                var variants = kv.Value;
                // switched off in the window: the part, or some of its versions (their costumes go to the others, else the game)
                if (!opts.KeepEnabledVariants(character, part, variants)) continue;
                int def = AssignCostumes(variants, table, group, part);
                // names the user gave to the outfits of a pack (converter window)
                foreach (var vv in variants)
                    opts.ApplyVariantName(character, part, vv);
                // files the outfit takes from the game that the game doesn't have: the mesh or textures of a DLC costume the
                // player doesn't own (the mod only brought what it changed). Without them that part is invisible or untextured
                // in game, so say so now (a player without the DLC saw "only the hair works", 2026-11-22)
                foreach (var vv in variants)
                {
                    // (installed DLC paks count: a player with the DLC has its mesh)
                    var missing = new List<string>();
                    if (vv.Mesh != null && !vv.Mesh.StartsWith("custom_outfits/") && !MeshVers.Any(ver => paks.ExistsAny($"natives/x64/{vv.Mesh}.{ver}")))
                        missing.Add(vv.Mesh);
                    // (missing textures are swapped for neutral ones above: only a missing mesh is left to say)
                    if (missing.Count > 0)
                        report.Warnings.Add($"{part} \"{vv.Custom ?? vv.Label}\": needs {missing.Count} file(s) that neither the mod nor your game has "
                            + $"(e.g. {missing[0]}). They come from a DLC costume that isn't installed or from another mod: without it, this part will be invisible or look wrong.");
                    if (vv.DlcSwapped.Count > 0)
                        report.DlcSwaps.Add((part, vv.Custom ?? vv.Label, vv.DlcSwapped.Select(Path.GetFileName).ToList()));
                }
                // other characters whose costumes use the same file (the Forgotten Soldier uses Hunk's body)
                foreach (var g2 in Converter.AllTables(paks, gameDir))
                {
                    if (g2.Key == group) continue;
                    foreach (var v in variants)
                    {
                        var cs = g2.Value.Where(c => c.Value.TryGetValue(part, out var cp) && cp.Mdf == v.Replaces).Select(c => c.Key).OrderBy(c => c).ToList();
                        if (cs.Count > 0) (v.Also = v.Also ?? new List<KeyValuePair<string, List<int>>>()).Add(new KeyValuePair<string, List<int>>(Costumes.CharOf(g2.Key), cs));
                    }
                }
                // families the outfit replaces: "normal", "alt" (story) and/or "extra" (unlockable costume)
                var families = new SortedSet<string>(StringComparer.Ordinal);
                foreach (var v in variants) foreach (var c in v.Direct) families.Add(Costumes.StageOf(group, c)?.Item1 ?? "extra");

                string id = $"{character}_{slug}_{part}";
                string name = opts.OutfitName(character, part, displayName);
                bool each = part == "body" && opts.EachEntry.Contains(character + "|body");
                if (each && !dry) pictures.WriteVariants(files, part, variants);
                var (entry, outfit) = OutfitManifest.CreateVariantEntry(id, name, character, part, opts.Package, families, def);
                OutfitManifest.SetVariants(entry, outfit, variants, group, each);
                // an add-on (modinfo addonfor=, the colours of a skin): an option of the outfit it is for, never an entry of its own
                // in the game's costume menu (the script groups it with that outfit by package)
                OutfitManifest.SetAddon(entry, opts.BaseRoot != null);
                OutfitManifest.SetPackageName(entry, opts.GroupName(character, part));
                // body: face/hair that the MOD's prefabs set for each costume (specific costume)
                if (part == "body")
                {
                    var cp = new JObj();
                    foreach (var m in modTable)
                    {
                        JObj perCostume = null;
                        foreach (var p in new[] { "face", "hair" })
                        {
                            if (!m.Value.TryGetValue(p, out var prefab)) continue;
                            // (a version switched off in the window: the mod's prefab no longer gives it)
                            if (opts.IsDisabled(character, p, null) || offReplaces.Contains(prefab.Mdf)) continue;
                            var other = byPart.FirstOrDefault(x => x.Key == p).Value;
                            var conv = other?.FirstOrDefault(x => x.Replaces == prefab.Mdf);
                            var item = conv != null
                                ? new JObj().Set("mdf", conv.Mdf).Set("mesh", conv.Mesh ?? prefab.Mesh).Set("skin", conv.SkinMesh ?? prefab.Skin).Set("chain", conv.Chain ?? prefab.Chain)
                                : prefab.ToJson();
                            (perCostume = perCostume ?? new JObj()).Set(p, item);
                        }
                        if (perCostume != null) cp.Set(m.Key.ToString(), perCostume);
                    }
                    if (cp.Count > 0) entry.Set("costume_parts", cp);
                    if (!dry) pictures.WriteBody(files, families, variants, entry);
                }
                outfit.Also = variants.Where(v => v.Also != null).SelectMany(v => v.Also.Select(a => a.Key)).Distinct().ToList();
                OutfitManifest.Publish(jsonDir, entry, outfit, report, dry);
            }
        }

        /// <summary>A mod prefab that puts a body built on another costume's skeleton (Claire Elegant Dress: the default body's
        /// bones, with the holstered pistol and a necklace, in costume c, Elza Walker). The mod's prefab made the game build the
        /// right skeleton; Wardrobe wears the mesh on the costume's own one, and parts on bones it lacks fell to the floor
        /// (2026-12-12). Such a body goes to the game costumes whose body has all its bones (the closest skeleton).</summary>
        private static void MoveBodyToItsSkeleton(CostumeTable modTable, string modRoot, GamePaks paks, string gameDir, string group, ConvertReport report)
        {
            if (paks == null) return;
            CostumeTable game = null;
            var cache = new Dictionary<string, HashSet<string>>(StringComparer.Ordinal);
            HashSet<string> GameBones(string mesh)
            {
                if (mesh == null) return null;
                if (!cache.TryGetValue(mesh, out var s))
                    cache[mesh] = s = MeshVers.Select(ver => Mesh.BoneNames(paks.ReadAny($"natives/x64/{mesh}.{ver}"))).FirstOrDefault(x => x != null);
                return s;
            }
            foreach (var kv in modTable.ToList())
            {
                if (!kv.Value.TryGetValue("body", out var mb) || mb.Mesh == null) continue;
                var modBones = MeshVers.SelectMany(ver => Converter.Platforms.Select(pl => ModFiles.OsPath(modRoot, $"natives/{pl}", $"{mb.Mesh}.{ver}")))
                    .Where(File.Exists).Select(f => Mesh.BoneNames(File.ReadAllBytes(f))).FirstOrDefault(x => x != null);
                if (modBones == null) continue; // (the game's own mesh: nothing to check)
                game = game ?? Costumes.Table(paks, gameDir, group, looseFiles: false); // (not an installed mod's prefabs)
                var own = game.TryGetValue(kv.Key, out var gp) && gp.TryGetValue("body", out var gb) ? GameBones(gb.Mesh) : null;
                if (own == null || modBones.IsSubsetOf(own)) continue;
                var best = game.Where(c => c.Value.TryGetValue("body", out var cb) && cb.Mesh != null)
                    .Select(c => new { c.Key, c.Value["body"].Mesh, Bones = GameBones(c.Value["body"].Mesh) })
                    .Where(c => c.Bones != null && modBones.IsSubsetOf(c.Bones))
                    .OrderBy(c => c.Bones.Count).ThenBy(c => c.Key).FirstOrDefault();
                if (best == null) continue;
                var to = game.Where(c => c.Value.TryGetValue("body", out var cb) && cb.Mesh == best.Mesh).Select(c => c.Key).ToList();
                kv.Value.Remove("body");
                foreach (int c in to)
                {
                    if (!modTable.TryGetValue(c, out var parts)) modTable[c] = parts = new Dictionary<string, CostumePart>();
                    parts["body"] = mb;
                }
                Costumes.MenuNames.TryGetValue(group, out var menuNames);
                string from = menuNames != null && menuNames.TryGetValue(kv.Key, out var n) ? n : "costume " + System.Convert.ToString(kv.Key, 16);
                report.Warnings.Add($"The mod puts its body on {from}, but the body is built on the skeleton of another costume: it is worn as that costume "
                    + "(otherwise what hangs on bones the costume lacks, like the holstered pistol, falls to the floor).");
            }
        }

        // Assign variants by prefab first, then by story stage. The default is costume 0, stage 0, or the first variant.
        private static int AssignCostumes(List<Variant> variants, CostumeTable table, string group, string part)
        {
            var assign = new SortedDictionary<int, int>();
            foreach (var c in table)
            {
                int vi = c.Value.TryGetValue(part, out var cp) ? variants.FindIndex(v => v.Replaces == cp.Mdf) : -1;
                if (vi >= 0) assign[c.Key] = vi;
            }
            // costumes the variant replaces directly -> label and family of the outfit
            Costumes.MenuNames.TryGetValue(group, out var menuNames);
            for (int i = 0; i < variants.Count; i++)
            {
                var v = variants[i];
                v.Direct = assign.Where(a => a.Value == i).Select(a => a.Key).ToList();
                var stages = v.Direct.Select(c => Costumes.StageOf(group, c)).ToList();
                v.MinStage = Math.Min(stages.Select(s => s?.Item2 ?? 99).DefaultIfEmpty(99).Min(), 99);
                if (part == "body")
                {
                    var pairs = stages.Where(s => s != null).ToList();
                    var names = v.Direct.Select(c => menuNames != null && menuNames.TryGetValue(c, out var n) ? n : null).Where(n => n != null).ToList();
                    v.Label = Costumes.StageLabel(group, pairs)
                        ?? (names.Count > 0 ? string.Join(" / ", names)
                        : v.Direct.Count > 0 ? "costume " + string.Join("/", v.Direct.Select(c => System.Convert.ToString(c, 16))) : null);
                    if (v.Label != null) v.Label = Regex.Replace(v.Label, @"costume ([0-9a-f])(?![0-9a-z])", m => "Costume " + m.Groups[1].Value.ToUpperInvariant());
                }
            }
            // a variant no game costume points to (pl1001_01: the same body with other material) is named after the one it belongs to
            if (part == "body")
                foreach (var v in variants.Where(x => x.Label == null))
                {
                    var pm = Regex.Match(v.Key ?? "", @"^(pl\d{4})_\d+$", RegexOptions.IgnoreCase);
                    var parent = pm.Success ? variants.FirstOrDefault(x => string.Equals(x.Key, pm.Groups[1].Value, StringComparison.OrdinalIgnoreCase)) : null;
                    v.Label = parent?.Label != null ? parent.Label + " (other material)" : "Extra material";
                }
            // face/hair: only the dirt changes -> named by the order of the stage where they start
            if (part != "body")
            {
                string[] dirtNames = { "clean", "dirty", "dirtier", "very dirty" };
                var ranked = variants.Where(v => v.MinStage < 99).OrderBy(v => v.MinStage).ToList(); // OrderBy is stable
                foreach (var v in variants)
                {
                    int r = ranked.IndexOf(v);
                    v.Label = r < 0 ? (v.Direct.Count > 0 ? string.Join(" / ", v.Direct.Select(c => menuNames != null && menuNames.TryGetValue(c, out var nn) ? nn : "Costume " + System.Convert.ToString(c, 16).ToUpperInvariant())) : "Other") : ranked.Count == 1 ? "all stages" : r < dirtNames.Length ? dirtNames[r] : "stage " + v.MinStage;
                }
            }
            var byStage = new Dictionary<int, int>();
            foreach (var a in assign)
            {
                var st = Costumes.StageOf(group, a.Key);
                if (st != null && !byStage.ContainsKey(st.Item2)) byStage[st.Item2] = a.Value;
            }
            foreach (var c in table.Keys.ToList())
            {
                var st = Costumes.StageOf(group, c);
                if (!assign.ContainsKey(c) && st != null && byStage.TryGetValue(st.Item2, out var vi)) assign[c] = vi;
            }
            for (int i = 0; i < variants.Count; i++) variants[i].Costumes = assign.Where(a => a.Value == i).Select(a => a.Key).ToList();
            if (assign.TryGetValue(0, out var d0)) return d0;
            if (byStage.TryGetValue(0, out var s0)) return s0;
            return 0;
        }
    }
}
