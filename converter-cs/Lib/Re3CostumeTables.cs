// The stock tables come from the game (runtime probe and prefabs). Mod prefabs can override individual slots.
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
using System.Text.RegularExpressions;
using Model = CustomOutfits.Re3.Model;

namespace CustomOutfits
{
    internal static class Re3CostumeTables
    {
        private static CostumePart P(string mesh, string mdf, string skin, string chain)
        {
            string F(string s) => s == null ? null : (s.StartsWith("sectionroot/", StringComparison.OrdinalIgnoreCase) ? s : Re3.PlayerRoot + "/" + s).ToLowerInvariant();
            return new CostumePart { Mesh = F(mesh), Mdf = F(mdf), Skin = F(skin), Chain = F(chain) };
        }

        private static void Add(Model m, int costume, string label, CostumePart body, CostumePart face, CostumePart hair)
        {
            var parts = new Dictionary<string, CostumePart>();
            if (body != null) parts["body"] = body;
            if (face != null) parts["face"] = face;
            if (hair != null) parts["hair"] = hair;
            m.Table[costume] = parts;
            if (label != null) m.Labels[costume] = label;
        }

        internal static List<Model> CreateModels()
        {
            // Jill: runtime probe (costume number -> files); 1, 4 and 6-17 are not real costumes for her
            var jill = new Model { Id = "jill", Menu = "jill", Group = "pl2000" };
            var jFace = P("pl2000/pl2001/mesh/pl2001.mesh", "pl2000/pl2001/mesh/pl2001.mdf2", "pl2000/pl2001/mesh/pl2001_blend.mesh", null);
            var jHair = P("pl2000/pl2005/mesh/pl2005.mesh", "pl2000/pl2005/mesh/pl2005.mdf2", "pl2000/pl2005/mesh/pl2005.mesh", "pl2000/pl2005/mesh/pl2005.chain");
            Add(jill, 0, "Default", P("pl2000/mesh/pl2000.mesh", "pl2000/mesh/pl2000.mdf2", "pl2000/mesh/pl2000.mesh", "pl2000/mesh/pl2000.chain"), jFace, jHair);
            Add(jill, 2, "Default, injured", P("pl2000/mesh/pl2000.mesh", "pl2000/mesh/pl2000_01.mdf2", "pl2000/mesh/pl2000.mesh", "pl2000/mesh/pl2000.chain"),
                P("pl2000/pl2001/mesh/pl2001.mesh", "pl2000/pl2001/mesh/pl2001_01.mdf2", "pl2000/pl2001/mesh/pl2001_blend.mesh", null), jHair);
            Add(jill, 3, "S.T.A.R.S.", P("pl2000/pl2010/mesh/pl2010.mesh", "pl2000/pl2010/mesh/pl2010.mdf2", "pl2000/pl2010/mesh/pl2010.mesh", "pl2000/mesh/pl2000.chain"), jFace,
                P("pl2000/pl2015/mesh/pl2015.mesh", "pl2000/pl2015/mesh/pl2015.mdf2", "pl2000/pl2005/mesh/pl2005.mesh", "pl2000/pl2005/mesh/pl2005.chain"));
            Add(jill, 5, "Classic", P("pl2000/pl2020/mesh/pl2020.mesh", "pl2000/pl2020/mesh/pl2020.mdf2", "pl2000/pl2020/mesh/pl2020.mesh", "pl2000/pl2020/mesh/pl2020.chain"), jFace, jHair);

            // Carlos: prefabs player/pl0000 (00 default, 01 classic: same body, other face and hair)
            var carlos = new Model { Id = "carlos", Menu = "carlos", Group = "pl0000" };
            var cBody = P("pl0000/mesh/pl0000.mesh", "pl0000/mesh/pl0000.mdf2", "pl0000/mesh/pl0000.mesh", "pl0000/mesh/pl0000.chain");
            Add(carlos, 0, "Default", cBody, P("pl0000/pl0001/mesh/pl0001.mesh", "pl0000/pl0001/mesh/pl0001.mdf2", "pl0000/pl0001/mesh/pl0001_blend.mesh", null),
                P("pl0000/pl0005/mesh/pl0005.mesh", "pl0000/pl0005/mesh/pl0005.mdf2", "pl0000/pl0005/mesh/pl0005.mesh", "pl0000/pl0005/mesh/pl0005.chain"));
            Add(carlos, 1, "Classic", cBody, P("pl0000/pl0011/mesh/pl0011.mesh", "pl0000/pl0011/mesh/pl0011.mdf2", "pl0000/pl0001/mesh/pl0001_blend.mesh", null),
                P("pl0000/pl0015/mesh/pl0015.mesh", "pl0000/pl0015/mesh/pl0015.mdf2", "pl0000/pl0015/mesh/pl0015.mesh", "pl0000/pl0015/mesh/pl0015.chain"));

            // Jill after the infection (bandages, parasite damage): prefabs survivor/parts/pl2700, one body per outfit
            var inf = new Model { Id = "jill_infected", Menu = "jill", Group = "pl2700" };
            var iFace = P("pl2700/pl2701/mesh/pl2701.mesh", "pl2700/pl2701/mesh/pl2701.mdf2", "pl2700/pl2701/mesh/pl2701_blend.mesh", null);
            Add(inf, 0, "Infected", P("pl2700/mesh/pl2700.mesh", "pl2700/mesh/pl2700.mdf2", "pl2700/mesh/pl2700.mesh", "pl2000/mesh/pl2000.chain"), iFace, jHair);
            Add(inf, 1, "Infected, S.T.A.R.S.", P("pl2700/pl2710/mesh/pl2710.mesh", "pl2700/pl2710/mesh/pl2710.mdf2", "pl2700/pl2710/mesh/pl2710.mesh", "pl2000/mesh/pl2000.chain"), iFace,
                P("pl2000/pl2015/mesh/pl2015.mesh", "pl2000/pl2015/mesh/pl2015.mdf2", "pl2000/pl2015/mesh/pl2015.mesh", null));
            Add(inf, 2, "Infected, Classic", P("pl2700/pl2720/mesh/pl2720.mesh", "pl2700/pl2720/mesh/pl2720.mdf2", "pl2700/pl2720/mesh/pl2720.mesh", "pl2700/pl2720/mesh/pl2720.chain"), iFace, jHair);

            // Jill in the dream (zombie textures): prefabs survivor/parts/pl2910 (body 00-02, face, hair)
            var dream = new Model { Id = "jill_dream", Menu = "jill", Group = "pl2910" };
            var dFace = P("pl2910/pl2911/mesh/pl2911.mesh", "pl2910/pl2911/mesh/pl2911.mdf2", "pl2910/pl2911/mesh/pl2911_blend.mesh", null);
            var dHair = P("pl2900/pl2905/mesh/pl2905.mesh", "pl2900/pl2905/mesh/pl2905.mdf2", "pl2900/pl2905/mesh/pl2905.mesh", "pl2900/pl2905/mesh/pl2905.chain");
            Add(dream, 0, "Dream", P("pl2910/mesh/pl2910.mesh", "pl2910/mesh/pl2910.mdf2", "pl2910/mesh/pl2910.mesh", "pl2000/mesh/pl2000.chain"), dFace, dHair);
            Add(dream, 1, "Dream", P("pl2920/mesh/pl2920.mesh", "pl2920/mesh/pl2920.mdf2", "pl2920/mesh/pl2920.mesh", null), dFace,
                P("pl2920/pl2925/mesh/pl2925.mesh", "pl2920/pl2925/mesh/pl2925.mdf2", "pl2920/pl2925/mesh/pl2925.mesh", "pl2900/pl2905/mesh/pl2905.chain"));
            Add(dream, 2, "Dream", P("pl2930/mesh/pl2930.mesh", "pl2930/mesh/pl2930.mdf2", "pl2930/mesh/pl2930.mesh", "pl2000/pl2020/mesh/pl2020.chain"), dFace, dHair);

            // Jill in the mirror (prefabs survivor/parts/pl2800; face and hair are Jill's)
            var mirror = new Model { Id = "jill_mirror", Menu = "jill", Group = "pl2800" };
            const string claireChain = "sectionroot/character/player/pl1000/pl1000/pl1000.chain";
            foreach (var kv in new[] { (0, "pl2800"), (7, "pl2800"), (8, "pl2810"), (9, "pl2820") })
                Add(mirror, kv.Item1, "Mirror", P($"{kv.Item2}/mesh/{kv.Item2}.mesh", $"{kv.Item2}/mesh/{kv.Item2}.mdf2", $"{kv.Item2}/mesh/{kv.Item2}.mesh", claireChain), jFace, jHair);

            // Jill of the opening cutscene (ev001_s00): a player prefab that carries its parts itself (body pl2900, face pl2901
            // with a zombie material, hair pl2905), not costume parts
            var intro = new Model { Id = "jill_intro", Menu = "jill", Group = "pl2900" };
            var iBody = P("pl2900/mesh/pl2900.mesh", "pl2900/mesh/pl2900.mdf2", "pl2900/mesh/pl2900.mesh", "pl2900/mesh/pl2900.chain");
            var iHair = P("pl2900/pl2905/mesh/pl2905.mesh", "pl2900/pl2905/mesh/pl2905.mdf2", "pl2900/pl2905/mesh/pl2905.mesh", "pl2900/pl2905/mesh/pl2905.chain");
            Add(intro, 0, "Intro", iBody, P("pl2900/pl2901/mesh/pl2901.mesh", "pl2900/pl2901/mesh/pl2901.mdf2", "pl2900/pl2901/mesh/pl2901_blend.mesh", null), iHair);
            // costume 1 = the zombie face material of that actor (a second face object, pl2901_Zombie): the script wears it too
            Add(intro, 1, "Intro, zombie", iBody, P("pl2900/pl2901/mesh/pl2901.mesh", "pl2900/pl2901/mesh/pl2901_zombie.mdf2", "pl2900/pl2901/mesh/pl2901_blend.mesh", null), iHair);

            return new List<Model> { jill, carlos, inf, dream, mirror, intro };
        }

        // ------------------------------------------------------------------ game tables for the script
        /// <summary>Writes reframework/data/CustomOutfits/game/&lt;model&gt;.json for every model.</summary>
        internal static void WriteGameTables(string dir, List<Model> models)
        {
            Directory.CreateDirectory(dir);
            foreach (var m in models)
            {
                var costumes = new JObj();
                foreach (var c in m.Table)
                {
                    var parts = new JObj();
                    foreach (var p in new[] { "body", "face", "hair" })
                        if (c.Value.TryGetValue(p, out var cp)) parts.Set(p, cp.ToJson());
                    costumes.Set(c.Key.ToString(), parts);
                }
                var labels = new JObj();
                foreach (var l in m.Labels) labels.Set(l.Key.ToString(), l.Value);
                var j = new JObj().Set("character", m.Id).Set("group", m.Group).Set("labels", labels).Set("costumes", costumes);
                File.WriteAllText(Path.Combine(dir, m.Id + ".json"), Json.Stringify(j), new UTF8Encoding(false));
            }
        }

        // character files named by a prefab (its UTF-16 strings)
        private static List<string> PrefabStrings(string file)
        {
            var buf = File.ReadAllBytes(file);
            string text = Encoding.Unicode.GetString(buf, 0, buf.Length & ~1);
            // (the path is cut out of the printable run: bytes of the field before it can be printable too)
            return Regex.Matches(text.ToLowerInvariant(), @"(?:escape|sectionroot)/character/player/[ -~]+").Cast<Match>().Select(m => m.Value).ToList();
        }

        // part a character file belongs to, by its folder: <group>/mesh = body, pl…1 = face, pl…5 = hair (also in a mod's own
        // folder: ac201a/mesh = body, ac201a/pl2001 = face)
        private static string PartOfPath(string p)
        {
            var m = Regex.Match(p, @"character/player/[^/]+/(?:(mesh)|pl\d{3}([15])[^/]*/mesh)/");
            return !m.Success ? null : m.Groups[1].Success ? "body" : m.Groups[2].Value == "1" ? "face" : "hair";
        }

        /// <summary>A copy of every model's costume table, with the files the mod's own prefabs give each costume. A pack can keep its
        /// outfits in folders of its own (ac201a/, kgmali/) and point the game's costumes to them through prefabs
        /// (escape/prefab/character/player/pl2000/body/pl2000_body_03.pfb = Jill's costume 3, survivor/parts/pl2700/... = infected).</summary>
        internal static Dictionary<Model, CostumeTable> ReadModTables(string modRoot, Dictionary<string, List<NativeFile>> byVirt,
            List<Model> models)
        {
            var tables = new Dictionary<Model, CostumeTable>();
            foreach (var m in models)
            {
                var t = new CostumeTable();
                foreach (var c in m.Table) t[c.Key] = new Dictionary<string, CostumePart>(c.Value);
                tables[m] = t;
            }
            CostumePart With(CostumePart old, string part, List<string> s)
            {
                string mesh = s.Where(x => x.EndsWith(".mesh") && !x.EndsWith("_blend.mesh")).FirstOrDefault();
                string mdf = s.Where(x => x.EndsWith(".mdf2")).FirstOrDefault();
                string blend = s.FirstOrDefault(x => x.EndsWith("_blend.mesh"));
                string chain = s.FirstOrDefault(x => x.EndsWith(".chain"));
                return new CostumePart
                {
                    Mesh = mesh ?? old.Mesh, Mdf = mdf ?? old.Mdf,
                    Skin = part == "face" ? (blend ?? old.Skin) : (mesh ?? old.Skin),
                    Chain = part == "face" ? old.Chain : (chain ?? old.Chain),
                };
            }
            foreach (var kv in byVirt)
            {
                // the prefab in the game's own version (a mod can leave stray copies like ".pfb.171")
                var file = kv.Value.FirstOrDefault(f => Regex.IsMatch(f.Rel, @"\.pfb\.(16|17)$", RegexOptions.IgnoreCase));
                if (file == null) continue;
                if (kv.Key == "escape/prefab/character/player/pl2900.pfb")
                {
                    // the opening-cutscene actor carries body, face and hair itself: each file goes to its part by its folder
                    var intro = models.First(x => x.Id == "jill_intro");
                    var s = PrefabStrings(file.FullPath(modRoot));
                    foreach (var c in tables[intro].Keys.ToList())
                    {
                        var parts = tables[intro][c];
                        var parts2 = new Dictionary<string, CostumePart>(parts);
                        foreach (var part in new[] { "body", "face", "hair" })
                        {
                            if (!parts.TryGetValue(part, out var old)) continue;
                            var mine = s.Where(x => PartOfPath(x) == part).ToList();
                            if (!mine.Any(x => x.EndsWith(".mesh") || x.EndsWith(".mdf2"))) continue;
                            var np = With(old, part, mine);
                            if (part == "face" && c != 0) np.Mdf = old.Mdf; // (costume 1 = the zombie material of that face: the game's)
                            parts2[part] = np;
                        }
                        tables[intro][c] = parts2;
                    }
                    continue;
                }
                var mm = Regex.Match(kv.Key, @"^escape/prefab/character/(player|survivor/parts)/(pl\d{4})/(body|face|hair)/pl\d{4}_(?:body|face|hair)_([0-9a-f]{2})\.pfb$");
                if (!mm.Success) continue;
                string grp = mm.Groups[2].Value, prt = mm.Groups[3].Value;
                int costume = System.Convert.ToInt32(mm.Groups[4].Value, 16);
                // player/<group>: the character itself; survivor/parts/<group>: a special model (survivor/parts/pl2000 = the face and
                // hair of Jill in the mirror, whose body is survivor/parts/pl2800)
                var model = mm.Groups[1].Value == "player" ? models.FirstOrDefault(x => x.Group == grp && x.Id == x.Menu)
                    : grp == "pl2000" ? models.FirstOrDefault(x => x.Id == "jill_mirror")
                    : models.FirstOrDefault(x => x.Group == grp);
                if (model == null || !tables[model].TryGetValue(costume, out var cparts) || !cparts.TryGetValue(prt, out var cur)) continue;
                var strs = PrefabStrings(file.FullPath(modRoot));
                if (!strs.Any(x => x.EndsWith(".mdf2") || x.EndsWith(".mesh"))) continue;
                var copy = new Dictionary<string, CostumePart>(cparts) { [prt] = With(cur, prt, strs) };
                tables[model][costume] = copy;
            }
            return tables;
        }
    }
}
