// Re4.cs - Resident Evil 4 (2023) conversion.
// RE4 has no costume numbers the script could follow (research/re4/NOTES.md): an outfit is worn on the parts whose game files
// the mod replaces, like Fluffy would. So the conversion is simple: every character file of the mod moves to
// custom_outfits/<slug>/<its game path>, the mdf2 point to the moved textures, and one JSON per character lists the parts:
// { game = "re4", id, name, character, package, package_name, addon, parts = [ { game, mesh, mdf_dir, mdfs } ] }.
// A part keeps every mdf2 of its folder: the game uses another one per copy of the character (Ashley in play "_00b", in
// cutscenes "_00c") and the script picks the mod's mdf2 with the same name. The game's paks are encrypted (not read here):
// a part with only a mesh and no mdf2 (in the mod or in the option an add-on is for) keeps the game's material (mdfs empty).
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
using System.Text.RegularExpressions;

namespace CustomOutfits
{
    public static class Re4
    {
        public const string CharRoot = "_chainsaw/character/ch/";
        // character folders of the game (lowercase -> as the game spells them): the story's, and The Mercenaries' (Ada in
        // Separate Ways wears cha8/cha800 from there: her parts are named cha200_00 but load _Mercenaries/.../cha800_00.mesh)
        public static readonly Dictionary<string, string> Roots = new Dictionary<string, string>
        {
            [CharRoot] = "_Chainsaw/Character/ch/", ["_mercenaries/character/ch/"] = "_Mercenaries/Character/ch/",
        };
        private static string RootOf(string virt) => Roots.Keys.FirstOrDefault(r => virt.StartsWith(r));
        private static bool InChar(string virt) => RootOf(virt) != null;
        // character folders (the script has the same table: config.lua RE4_DIRS)
        public static readonly Dictionary<string, string> Dirs = new Dictionary<string, string>
        {
            ["cha0"] = "leon", ["cha1"] = "ashley", ["cha2"] = "ada", ["cha3"] = "luis", ["cha8"] = "ada",
            // The Mercenaries (its Leon uses cha0, its Ada cha8)
            ["chi1"] = "luis", ["chi2"] = "krauser", ["chi3"] = "hunk", ["chj0"] = "wesker",
        };
        public static readonly Dictionary<string, string> Names = new Dictionary<string, string>
        {
            ["leon"] = "Leon", ["ashley"] = "Ashley", ["ada"] = "Ada", ["luis"] = "Luis",
            ["krauser"] = "Krauser", ["hunk"] = "HUNK", ["wesker"] = "Wesker",
        };

        // the game's folders: the story (_chainsaw) and The Mercenaries (_mercenaries; a story outfit may use its textures)
        public static bool IsRe4Mod(string modRoot) =>
            Directory.Exists(Path.Combine(modRoot, "natives", "stm", "_chainsaw"))
            || Directory.Exists(Path.Combine(modRoot, "natives", "stm", "_mercenaries"));

        private static string StripVer(string n) => Regex.Replace(n, @"\.\d+$", "");
        private static string Os(string root, params string[] parts) =>
            Path.Combine(new[] { root }.Concat(parts.Select(x => x.Replace('/', Path.DirectorySeparatorChar))).ToArray());

        private static List<string> ListFiles(string dir, string rel = "")
        {
            var output = new List<string>();
            if (!Directory.Exists(dir)) return output;
            foreach (var e in Directory.EnumerateFileSystemEntries(dir))
            {
                string name = Path.GetFileName(e);
                string r = rel.Length > 0 ? rel + "/" + name : name;
                if (Directory.Exists(e)) output.AddRange(ListFiles(e, r));
                else output.Add(r);
            }
            return output;
        }

        // the mod's files under natives/STM: path without version (lowercase) -> path as in the mod (with version)
        private static Dictionary<string, List<string>> Index(string modRoot)
        {
            var byVirt = new Dictionary<string, List<string>>(StringComparer.OrdinalIgnoreCase);
            string natives = Path.Combine(modRoot, "natives");
            foreach (var plat in Directory.Exists(natives) ? Directory.GetDirectories(natives) : new string[0])
            {
                if (!Path.GetFileName(plat).Equals("stm", StringComparison.OrdinalIgnoreCase)) continue;
                foreach (var rel in ListFiles(plat))
                {
                    string key = StripVer(rel).ToLowerInvariant();
                    if (!byVirt.TryGetValue(key, out var l)) byVirt[key] = l = new List<string>();
                    l.Add(Path.GetFileName(plat) + "/" + rel);
                }
            }
            return byVirt;
        }

        // the game's spelling of a character path (the mod may have it in lowercase): "_Chainsaw/Character/ch/cha1/cha100/00/x"
        private static string GamePath(string virt) { string r = RootOf(virt); return Roots[r] + virt.Substring(r.Length); }

        private sealed class Part
        {
            public string Key;        // "cha1/cha100/00/cha100_00" (lowercase): the game mesh it replaces
            public string Folder;     // "_chainsaw/character/ch/cha1/cha100/00/"
            public string Root;       // "_chainsaw/character/ch/" (Roots)
            public bool Mesh;         // the mod brings the mesh
            public List<string> Mdfs = new List<string>(); // mdf2 names the mod brings for it (as spelled in the mod)
        }

        // the parts of a mod by character: a part per mesh of a character folder, and per folder with only mdf2 (a recolour)
        private static Dictionary<string, List<Part>> PartsOf(Dictionary<string, List<string>> byVirt, List<string> warnings)
        {
            var byChar = new Dictionary<string, List<Part>>();
            var folders = byVirt.Keys.Where(k => InChar(k) && (k.EndsWith(".mesh") || k.EndsWith(".mdf2")))
                .GroupBy(k => k.Substring(0, k.LastIndexOf('/') + 1));
            var unknown = new HashSet<string>();
            foreach (var g in folders.OrderBy(g => g.Key, StringComparer.Ordinal))
            {
                string root = RootOf(g.Key);
                string dir = g.Key.Substring(root.Length).Split('/')[0];
                if (!Dirs.TryGetValue(dir, out var ch)) { unknown.Add(dir); continue; }
                var meshes = g.Where(k => k.EndsWith(".mesh")).Select(k => Path.GetFileNameWithoutExtension(k)).OrderBy(x => x).ToList();
                var mdfs = g.Where(k => k.EndsWith(".mdf2")).Select(k => Path.GetFileName(StripVer(byVirt[k][0]))).Select(n => n.Substring(0, n.Length - 5)).OrderBy(x => x).ToList();
                var names = meshes.Count > 0 ? meshes : new List<string> { Common(mdfs) };
                foreach (var m in names)
                {
                    var p = new Part { Key = (g.Key + m).Substring(root.Length).ToLowerInvariant(), Folder = g.Key, Root = root, Mesh = meshes.Contains(m) };
                    // several meshes in a folder: each takes the mdf2 named after it (cha000_10b), else all of them
                    var mine = names.Count > 1 ? mdfs.Where(x => x.StartsWith(m, StringComparison.OrdinalIgnoreCase)).ToList() : mdfs;
                    p.Mdfs = mine.Count > 0 ? mine : mdfs;
                    if (!byChar.TryGetValue(ch, out var l)) byChar[ch] = l = new List<Part>();
                    l.Add(p);
                }
            }
            if (unknown.Count > 0)
                warnings.Add("Files of characters not supported yet were left out (" + string.Join(", ", unknown.OrderBy(x => x)) + ").");
            return byChar;
        }

        // a recolour (mdf2 only): the mesh is named like the shortest mdf2 ("cha100_00b", "cha100_00" -> "cha100_00")
        private static string Common(List<string> mdfs) =>
            mdfs.OrderBy(x => x.Length).Select(x => Regex.Replace(x, "(?<=_\\d\\d)[a-z]$", "")).First();

        // a costume prefab the mod brings (appsystem/character/<x>/costume/cha104_01.pfb) that puts other files on a part: the
        // files it names. Fiorayne's armor makes the armor's piece 01 Ashley's hair (cha100_20 + its chain); its own cha104_01
        // mesh is only for the figure viewer, and putting it on the piece crashed the game (2026-12-12)
        private sealed class PrefabPart { public string Mesh, Mdf, Chain, Gpuc; }
        private sealed class MaterialCopy
        {
            public byte[] Source, Data;
        }
        private static Dictionary<string, PrefabPart> PrefabParts(string modRoot, Dictionary<string, List<string>> byVirt)
        {
            var output = new Dictionary<string, PrefabPart>();
            foreach (var k in byVirt.Keys.Where(k => k.EndsWith(".pfb") && k.Contains("/appsystem/character/") && k.Contains("/costume/")))
            {
                var m = Regex.Match(Path.GetFileNameWithoutExtension(k), @"^(cha(\d))(\d\d)_(\d\d)$");
                if (!m.Success) continue;
                string stem = m.Value, key = "cha" + m.Groups[2].Value + "/" + m.Groups[1].Value + m.Groups[3].Value + "/" + m.Groups[4].Value + "/" + stem;
                var pp = ReadPrefab(modRoot, byVirt, k);
                // (a prefab that keeps the part's own mesh changes nothing here)
                if (pp == null || pp.Mesh.Substring(RootOf(pp.Mesh).Length) == key + ".mesh") continue;
                output[key] = pp;
            }
            return output;
        }

        private static string DirOf(string virt) => virt.Substring(RootOf(virt).Length).Split('/')[0];

        // the files a prefab names (its first mesh, mdf2, chain, GPU cloth), or null without a mesh
        private static PrefabPart ReadPrefab(string modRoot, Dictionary<string, List<string>> byVirt, string k)
        {
            byte[] data = File.ReadAllBytes(Os(modRoot, "natives", byVirt[k][0]));
            // (the prefab's objects, after its resource list: that list can keep files the prefab no longer uses; "Ada -
            // Wilhelmina Hair" lists Leon's hair cha000_20 first, its object wears The Mercenaries' Ada hair, 2026-12-13)
            int start = data.Length >= 0x38 ? (int)Math.Min((long)BitConverter.ToUInt64(data, 0x30), data.Length) & ~1 : 0;
            List<string> Strings(int from) => Regex.Matches(Encoding.Unicode.GetString(data, from, (data.Length - from) & ~1), "[ -~]{6,}").Cast<Match>()
                .Select(x => x.Value.TrimStart('@').Replace('\\', '/').ToLowerInvariant()).Where(x => InChar(x)).ToList();
            var strs = Strings(start);
            if (!strs.Any(x => x.EndsWith(".mesh"))) strs = Strings(0);
            string First(string ext) => strs.FirstOrDefault(x => x.EndsWith(ext));
            string mesh = First(".mesh");
            return mesh == null ? null : new PrefabPart { Mesh = mesh, Mdf = First(".mdf2"), Chain = First(".chain"), Gpuc = First(".gpuc") };
        }

        private static HashSet<string> CostumeTablePrefabs(string modRoot, Dictionary<string, List<string>> byVirt)
        {
            var listed = new HashSet<string>();
            foreach (var k in byVirt.Keys.Where(k => k.Contains(".user") && k.Contains("/costume/")))
            {
                byte[] data = File.ReadAllBytes(Os(modRoot, "natives", byVirt[k][0]));
                foreach (Match m in Regex.Matches(Encoding.Unicode.GetString(data, 0, data.Length & ~1), @"(cha\d{3}_\d\d)\.pfb", RegexOptions.IgnoreCase))
                    listed.Add(m.Groups[1].Value.ToLowerInvariant());
            }
            return listed;
        }

        private static IEnumerable<KeyValuePair<string, PrefabPart>> CostumeSlotRedirects(Dictionary<string, PrefabPart> prefabs, HashSet<string> listed)
        {
            // A costume table can list replacements for existing slots. Ada's Evening Gown swaps cha801_00 and _01.
            foreach (var p in prefabs)
                if (listed.Contains(Path.GetFileName(p.Key)) && p.Key.Split('/')[1] == p.Value.Mesh.Substring(RootOf(p.Value.Mesh).Length).Split('/')[1])
                    yield return p;
        }

        private static Dictionary<string, List<object>> TableRules(Dictionary<string, List<string>> byVirt, Dictionary<string, PrefabPart> prefabs,
            HashSet<string> listed, Dictionary<string, List<JObj>> fileParts, string slug)
        {
            var output = new Dictionary<string, List<object>>();
            string Stem(string path) => Path.GetFileNameWithoutExtension(path);
            foreach (var kv in prefabs.Where(p => !listed.Contains(Stem(p.Key))))
            {
                string stem = Stem(kv.Key), costume = stem.Substring(0, stem.IndexOf('_'));
                var fresh = prefabs.FirstOrDefault(p => listed.Contains(Stem(p.Key)) && Stem(p.Key).StartsWith(costume + "_"));
                var rule = new JObj().Set("replace", stem + ".pfb").Set("normal", Stem(kv.Value.Mesh) + ".pfb")
                    .Set("enhanced", Stem((fresh.Value ?? kv.Value).Mesh) + ".pfb");
                if (!Dirs.TryGetValue(kv.Key.Split('/')[0], out var ch)) continue;
                // files the mod itself brings (Wilhelmina Hair: Ada's story hair cha200_20/21 made The Mercenaries' hair
                // cha800_20, which the mod replaces too): the part wears the mod's copies, converted with their own part
                if (byVirt.ContainsKey(kv.Value.Mesh))
                {
                    string Mine(string virt) => "custom_outfits/" + slug + "/" + GamePath(virt);
                    var fm = new JObj().Set("game", kv.Key).Set("mesh", Mine(kv.Value.Mesh));
                    string mdf = kv.Value.Mdf;
                    if (mdf != null && byVirt.ContainsKey(mdf))
                    {
                        string md = Mine(mdf);
                        fm.Set("mdf_dir", md.Substring(0, md.LastIndexOf('/') + 1))
                            .Set("mdfs", new List<object> { Path.GetFileNameWithoutExtension(StripVer(Path.GetFileName(byVirt[mdf][0]))) });
                    }
                    else if (mdf != null && InChar(mdf))
                    {
                        string md = GamePath(mdf);
                        fm.Set("mdf_dir", md.Substring(0, md.LastIndexOf('/') + 1)).Set("mdfs", new List<object> { Path.GetFileNameWithoutExtension(md) });
                    }
                    else fm.Set("mdfs", new List<object>());
                    if (kv.Value.Chain != null) fm.Set("chain", byVirt.ContainsKey(kv.Value.Chain) ? Mine(kv.Value.Chain) : GamePath(kv.Value.Chain));
                    if (!fileParts.TryGetValue(ch, out var ml)) fileParts[ch] = ml = new List<JObj>();
                    if (!ml.Any(x => x.Any(p => p.Key == "game" && (string)p.Value == kv.Key))) ml.Add(fm);
                    continue;
                }
                // another character's files (HUNK over Leon's Casual: The Mercenaries' HUNK, chi300): the character's costume table
                // has no prefab of them (the rule found nothing), so the part wears those game files instead
                if (!Dirs.TryGetValue(DirOf(kv.Value.Mesh), out var tch) || tch != ch)
                {
                    var fp = new JObj().Set("game", kv.Key).Set("mesh", GamePath(kv.Value.Mesh));
                    if (kv.Value.Mdf != null && InChar(kv.Value.Mdf))
                    {
                        string md = GamePath(kv.Value.Mdf);
                        fp.Set("mdf_dir", md.Substring(0, md.LastIndexOf('/') + 1)).Set("mdfs", new List<object> { Path.GetFileNameWithoutExtension(md) });
                    }
                    else fp.Set("mdfs", new List<object>());
                    if (kv.Value.Chain != null) fp.Set("chain", GamePath(kv.Value.Chain));
                    if (!fileParts.TryGetValue(ch, out var fl)) fileParts[ch] = fl = new List<JObj>();
                    // (a costume's prefab variants, cha004_00c/d, name the same files: once)
                    if (!fl.Any(x => x.Any(p => p.Key == "game" && (string)p.Value == kv.Key))) fl.Add(fp);
                    continue;
                }
                if (!output.TryGetValue(ch, out var l)) output[ch] = l = new List<object>();
                l.Add(rule);
            }
            return output;
        }

        public static ConvertReport Convert(string modRoot, string outRoot, string slug, string displayName, ConvertOptions opts)
        {
            bool dry = opts.DryRun;
            var report = new ConvertReport();
            var byVirt = Index(modRoot);
            var parts = PartsOf(byVirt, report.Warnings);
            // add-on: the option it is for, converted into the same package (custom_outfits/<BaseSlug>/...); the parts the add-on
            // doesn't bring are that option's, and a part where it brings only the mesh wears that option's mdf2
            bool isAddon = opts.BaseRoot != null && opts.BaseSlug != null;
            var baseVirt = isAddon ? Index(opts.BaseRoot) : new Dictionary<string, List<string>>();
            var baseParts = isAddon ? PartsOf(baseVirt, new List<string>()) : new Dictionary<string, List<Part>>();
            // textures of the mod's other options (the style B colours name the bellyband add-on's heels: under Fluffy all options
            // share one folder, so a texture an add-on lacks is found in another one); copied into this option (Ada cheongsam, 2026-12-13)
            var otherVirt = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase); // virt -> its file
            foreach (var r in opts.OtherRoots ?? new List<string>())
            {
                if (r == opts.BaseRoot || r == modRoot) continue;
                foreach (var kv in Index(r))
                    if (kv.Key.EndsWith(".tex") && !otherVirt.ContainsKey(kv.Key)) otherVirt[kv.Key] = Os(r, "natives", kv.Value[0]);
            }
            var prefabs = PrefabParts(modRoot, byVirt);
            var listed = CostumeTablePrefabs(modRoot, byVirt);
            var ownRedirects = CostumeSlotRedirects(prefabs, listed).ToDictionary(p => p.Key, p => p.Value);
            var baseRedirects = isAddon
                ? CostumeSlotRedirects(PrefabParts(opts.BaseRoot, baseVirt), CostumeTablePrefabs(opts.BaseRoot, baseVirt)).ToDictionary(p => p.Key, p => p.Value)
                : new Dictionary<string, PrefabPart>();
            var redirects = new Dictionary<string, PrefabPart>(baseRedirects);
            foreach (var p in ownRedirects) redirects[p.Key] = p.Value;
            var redirectMeshes = new HashSet<string>(redirects.Values.Select(p => p.Mesh));
            // the mod changes how the game builds a costume (its own costume prefabs): the part is not dressed (the mod's mesh
            // there is not what the game shows; Fiorayne's cha104_01 is for the figure viewer only, and putting it on the part
            // crashed the game), the costume table is changed at runtime instead (game/re4/table.lua): a prefab of the game that
            // the mod overrides (not in the mod's own table files) becomes the game's prefab of the part it puts there; in the
            // list with strand hair, the one of the mod's new prefab of the same costume (Fiorayne: cha104_01 -> cha100_20 / cha100_21)
            var fileParts = new Dictionary<string, List<JObj>>();
            var tableRules = TableRules(byVirt, prefabs, listed, fileParts, slug);
            foreach (var l in parts.Values)
                l.RemoveAll(x => prefabs.ContainsKey(x.Key) && !redirectMeshes.Contains(x.Root + x.Key + ".mesh"));
            // where a file goes: custom_outfits/<slug>/<its game path> (character files in the game's spelling, others as in the mod)
            string Spell(string virt)
            {
                if (InChar(virt)) return GamePath(virt);
                var l = byVirt.TryGetValue(virt, out var a) ? a : baseVirt.TryGetValue(virt, out var b) ? b : null;
                return l != null ? StripVer(l[0]).Substring(l[0].IndexOf('/') + 1) : virt;
            }
            string Custom(string inSlug, string virt) => "custom_outfits/" + inSlug + "/" + Spell(virt);

            var usedChains = new HashSet<string>();
            if (parts.Count == 0 && !isAddon && byVirt.Keys.Any(k => InChar(k) && k.EndsWith(".tex")))
                report.Warnings.Add("The mod only replaces textures: this kind of mod is not supported yet in Resident Evil 4.");

            // texture path in an mdf2 -> where it goes: the mod's copy, else the option's (add-on), else the game's
            string MapTex(string path)
            {
                string virt = path.Replace('\\', '/').ToLowerInvariant();
                if (byVirt.ContainsKey(virt)) return Custom(slug, virt);
                if (baseVirt.ContainsKey(virt)) return Custom(opts.BaseSlug, virt);
                if (otherVirt.ContainsKey(virt)) { CopyOther(virt); return Custom(slug, virt); }
                return null;
            }
            var copied = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            var usedTex = new HashSet<string>();
            void Copy(string virt, byte[] data = null)
            {
                bool mine = byVirt.TryGetValue(virt, out var files);
                foreach (var rel in mine ? files : baseVirt[virt])
                {
                    string ver = Path.GetFileName(rel).Substring(Path.GetFileName(StripVer(rel)).Length);
                    string dst = "natives/STM/" + Custom(slug, virt) + ver;
                    if (!copied.Add(dst)) continue;
                    report.Copied++;
                    if (dry) continue;
                    string path = Os(outRoot, dst);
                    Directory.CreateDirectory(Path.GetDirectoryName(path));
                    if (data != null) File.WriteAllBytes(path, data);
                    else File.Copy(Os(mine ? modRoot : opts.BaseRoot, "natives", rel), path, true);
                }
            }

            void CopyOther(string virt)
            {
                string src = otherVirt[virt];
                string ver = Path.GetFileName(src).Substring(Path.GetFileName(StripVer(src)).Length);
                string dst = "natives/STM/" + Custom(slug, virt) + ver;
                if (!copied.Add(dst)) return;
                report.Copied++;
                if (dry) return;
                string path = Os(outRoot, dst);
                Directory.CreateDirectory(Path.GetDirectoryName(path));
                File.Copy(src, path, true);
            }

            byte[] ReadMdf(string virt) => byVirt.TryGetValue(virt, out var rel)
                ? File.ReadAllBytes(Os(modRoot, "natives", rel[0]))
                : File.ReadAllBytes(Os(opts.BaseRoot, "natives", baseVirt[virt][0]));

            var materialCopies = new Dictionary<string, MaterialCopy>();
            MaterialCopy WriteMdf(string virt, byte[] src, bool own)
            {
                if (materialCopies.TryGetValue(virt, out var existing)) return existing;
                try
                {
                    var textures = Mdf2.Parse(src).SelectMany(m => m.Textures).Select(t => t.Path.Replace('\\', '/').ToLowerInvariant()).ToList();
                    if (!own && !textures.Any(byVirt.ContainsKey)) return null;
                    var material = new MaterialCopy { Source = src, Data = Mdf2.RewriteTexturePaths(src, MapTex, out _) };
                    Copy(virt, material.Data);
                    foreach (var texture in textures.Where(byVirt.ContainsKey)) { Copy(texture); usedTex.Add(texture); }
                    materialCopies.Add(virt, material);
                    return material;
                }
                catch (Exception ex) { throw new IOException(virt + ": " + ex.Message, ex); }
            }

            List<object> TextureLayer(IEnumerable<MaterialCopy> materials)
            {
                var tex = new List<object>();
                foreach (var material in materials)
                    tex.AddRange((List<object>)Layers.Make(false, false, false, false, material.Source, material.Data,
                        "custom_outfits/" + slug, _ => false).First(kv => kv.Key == "tex").Value);
                return tex;
            }

            string RedirectResource(string virt, bool copyBase = false)
            {
                if (byVirt.ContainsKey(virt) || (copyBase && baseVirt.ContainsKey(virt)))
                {
                    Copy(virt);
                    return Custom(slug, virt);
                }
                return baseVirt.ContainsKey(virt) ? Custom(opts.BaseSlug, virt) : GamePath(virt);
            }

            JObj RedirectedPart(string key, PrefabPart prefab)
            {
                baseRedirects.TryGetValue(key, out var inherited);
                bool ownRedirect = isAddon && ownRedirects.ContainsKey(key);
                bool meshChanged = ownRedirect && inherited?.Mesh != prefab.Mesh;
                bool materialChanged = ownRedirect && inherited?.Mdf != prefab.Mdf;
                var part = new JObj().Set("game", key).Set("mesh", RedirectResource(prefab.Mesh, meshChanged));
                string mdf = prefab.Mdf;
                var names = new List<string>();
                var layer = new List<MaterialCopy>();
                bool ownMdf = mdf != null && byVirt.ContainsKey(mdf);
                if (mdf != null)
                {
                    string file = GamePath(mdf);
                    if (ownMdf || baseVirt.ContainsKey(mdf))
                    {
                        var copy = WriteMdf(mdf, ReadMdf(mdf), ownMdf || materialChanged);
                        file = Custom(copy != null ? slug : opts.BaseSlug, mdf);
                        if (copy != null) layer.Add(copy);
                    }
                    part.Set("mdf_dir", file.Substring(0, file.LastIndexOf('/') + 1));
                    names.Add(Path.GetFileNameWithoutExtension(file));
                }
                part.Set("mdfs", names);
                if (prefab.Chain != null)
                {
                    part.Set("chain", RedirectResource(prefab.Chain));
                    usedChains.Add(prefab.Chain);
                }
                if (prefab.Gpuc != null) part.Set("gpuc", RedirectResource(prefab.Gpuc));
                if (isAddon)
                {
                    var own = new List<string>();
                    if (ownMdf || materialChanged) own.Add("mdf");
                    if (byVirt.ContainsKey(prefab.Mesh) || meshChanged) own.Add("mesh");
                    part.Set("layer", new JObj().Set("own", own).Set("tex", own.Contains("mdf") ? new List<object>() : TextureLayer(layer)));
                }
                return part;
            }

            string jsonDir = Os(outRoot ?? ".", "reframework/data/CustomOutfits/outfits");
            var redirectChars = redirects.Keys.Where(k => Dirs.ContainsKey(k.Split('/')[0])).GroupBy(k => Dirs[k.Split('/')[0]])
                .ToDictionary(g => g.Key, g => g.ToList());
            var chars = parts.Keys.Union(baseParts.Keys).Union(fileParts.Keys).Union(redirectChars.Keys).OrderBy(c => c).ToList();
            foreach (var ch in chars)
            {
                if (opts.Disabled.Contains(ch + "|body")) continue;
                var mine = parts.TryGetValue(ch, out var pl) ? pl : new List<Part>();
                var theirs = baseParts.TryGetValue(ch, out var bl) ? bl : new List<Part>();
                var list = new List<object>();
                bool changed = false; // (an add-on of another character's outfit changes nothing here: no JSON)
                var keys = mine.Select(p => p.Key).Union(theirs.Select(p => p.Key)).OrderBy(k => k, StringComparer.Ordinal);
                foreach (var key in keys)
                {
                    var p = mine.FirstOrDefault(x => x.Key == key);
                    var b = theirs.FirstOrDefault(x => x.Key == key);
                    if (p != null) changed = true;
                    string meshVirt = (p ?? b).Root + key + ".mesh";
                    string mesh = p != null && p.Mesh ? Custom(slug, meshVirt) : b != null && b.Mesh ? Custom(opts.BaseSlug, meshVirt) : GamePath(meshVirt);
                    if (p != null && p.Mesh) Copy(meshVirt);
                    List<string> mdfs; string mdfDir;
                    string folder = (p ?? b).Folder;
                    // the materials: the mod's own, else (add-on) the option's with the textures the add-on brings, else the
                    // option's as they are, else the game's
                    // (a part the add-on doesn't name may still share an mdf2 it brings: cha002_02 wears cha200_00.mdf2)
                    string MdfVirt(string n) => (folder + n + ".mdf2").ToLowerInvariant();
                    bool own = p != null && p.Mdfs.Count > 0 || b != null && b.Mdfs.Any(n => byVirt.ContainsKey(MdfVirt(n)));
                    var from = p != null && p.Mdfs.Count > 0 ? p.Mdfs : b != null ? b.Mdfs : new List<string>();
                    var rewritten = new List<MaterialCopy>();
                    var writtenNames = new List<string>();
                    string primary = Path.GetFileName(key);
                    foreach (var n in from)
                    {
                        string virt = MdfVirt(n);
                        byte[] src = ReadMdf(virt);
                        if (!Mdf2.HasHeader(src) && n.StartsWith(primary + "_", StringComparison.OrdinalIgnoreCase)
                            && from.Contains(primary, StringComparer.OrdinalIgnoreCase) && Mdf2.HasHeader(ReadMdf(MdfVirt(primary))))
                        {
                            report.Warnings.Add($"{virt}: unreadable material variant. The part will use {primary}.mdf2 instead.");
                            continue;
                        }
                        var copy = WriteMdf(virt, src, own);
                        if (copy == null) continue; // the add-on brings none of its textures
                        rewritten.Add(copy);
                        writtenNames.Add(n);
                    }
                    if (writtenNames.Count > 0) { mdfs = writtenNames; mdfDir = Custom(slug, folder); changed = true; }
                    else if (b != null && b.Mdfs.Count > 0)
                    {
                        mdfs = b.Mdfs.Where(n => Mdf2.HasHeader(ReadMdf(MdfVirt(n)))).ToList();
                        mdfDir = Custom(opts.BaseSlug, folder);
                    }
                    else { mdfs = new List<string>(); mdfDir = null; }
                    var e = new JObj().Set("game", key).Set("mesh", mesh);
                    if (mdfDir != null) e.Set("mdf_dir", mdfDir);
                    e.Set("mdfs", mdfs.Cast<object>().ToList());
                    // the GPU cloth the mod brings for its mesh ("cha1/cha104/cha104_01.gpuc", or in the part's folder): the game's
                    // cloth left on a mesh that differs crashed the game (Fiorayne armor, 2026-12-12)
                    if (p != null && p.Mesh)
                    {
                        string file = key.Substring(key.LastIndexOf('/') + 1);
                        string up = folder.Substring(0, folder.TrimEnd('/').LastIndexOf('/') + 1);
                        string gv = new[] { (up + file + ".gpuc").ToLowerInvariant(), (folder + file + ".gpuc").ToLowerInvariant() }
                            .FirstOrDefault(byVirt.ContainsKey);
                        if (gv != null) { Copy(gv); e.Set("gpuc", Custom(slug, gv)); }
                        // its physics (chain): the game's copy is next to the character folder (cha1/cha104_00.chain, the path the
                        // costume prefab names); also in the costume or the part's folder. Fiorayne's armor cape, 2026-12-12
                        string top = up.Substring(0, up.TrimEnd('/').LastIndexOf('/') + 1);
                        string cv = new[] { top + file + ".chain", up + file + ".chain", folder + file + ".chain" }
                            .Select(x => x.ToLowerInvariant()).FirstOrDefault(byVirt.ContainsKey);
                        if (cv != null) { Copy(cv); e.Set("chain", Custom(slug, cv)); foreach (var x in new[] { top, up, folder }) usedChains.Add((x + file + ".chain").ToLowerInvariant()); }
                    }
                    // add-on: what it changes over the option, so several can be worn at once (Lib/Layers.cs)
                    if (isAddon)
                    {
                        var ownList = new List<object>();
                        if (own) ownList.Add("mdf");
                        if (p != null && p.Mesh) ownList.Add("mesh");
                        e.Set("layer", new JObj().Set("own", ownList).Set("tex", own ? new List<object>() : TextureLayer(rewritten)));
                    }
                    if (!redirects.ContainsKey(key)) list.Add(e);
                }
                if (redirectChars.TryGetValue(ch, out var slots))
                {
                    list.InsertRange(0, slots.Select(key => RedirectedPart(key, redirects[key])));
                    changed |= slots.Any(ownRedirects.ContainsKey);
                }
                // parts that wear other game files (see TableRules)
                if (fileParts.TryGetValue(ch, out var fps)) { list.AddRange(fps); changed = true; }
                if (!changed) continue;
                string id = slug + "_" + ch;
                string name = opts.Names.TryGetValue(ch + "|body", out var nn) && nn.Length > 0 ? nn : displayName;
                var j = new JObj().Set("game", "re4").Set("id", id).Set("name", name).Set("character", ch).Set("part", "body");
                if (opts.Package != null) j.Set("package", opts.Package);
                if (!string.IsNullOrEmpty(opts.PackageName)) j.Set("package_name", opts.PackageName);
                if (isAddon) j.Set("addon", true);
                // (an add-on for another add-on: listed inside it in the window, as Fluffy nests them by addonfor=)
                if (isAddon && opts.ParentSlug != null) j.Set("addon_parent", opts.ParentSlug + "_" + ch);
                j.Set("parts", list);
                if (tableRules.TryGetValue(ch, out var rules)) { j.Set("table", rules); changed = true; }
                // textures for the game's own materials (the mod brings no .mdf2 for them: Ada's face skin). The game's mdf2
                // can't be read (encrypted paks), so the script swaps them by path in the parts it dresses, as Fluffy would:
                // "retex" = { game texture path = our copy }
                var retex = new JObj();
                foreach (var k in byVirt.Keys.Where(k => InChar(k) && k.EndsWith(".tex") && !usedTex.Contains(k)
                    && (Dirs.TryGetValue(k.Substring(RootOf(k).Length).Split('/')[0], out var kc) ? kc : null) == ch).OrderBy(k => k, StringComparer.Ordinal))
                {
                    Copy(k);
                    usedTex.Add(k);
                    retex.Set(GamePath(k), Custom(slug, k));
                }
                if (retex.Count > 0) j.Set("retex", retex);
                report.Outfits.Add(new OutfitInfo { Id = id, Character = ch, Part = "body", Name = name });
                if (!dry)
                {
                    Directory.CreateDirectory(jsonDir);
                    File.WriteAllText(Path.Combine(jsonDir, id + ".json"), Json.Stringify(j), new UTF8Encoding(false));
                }
            }
            if (byVirt.Keys.Any(k => InChar(k) && k.EndsWith(".chain") && !usedChains.Contains(k)))
                report.Warnings.Add("Some physics files (.chain) of the mod are not used: those parts move with the game's physics.");
            if (byVirt.Keys.Any(k => InChar(k) && k.EndsWith(".jcns")))
                report.Warnings.Add("The mod brings joint constraints (.jcns): they are not used, the game's are kept.");
            return report;
        }
    }
}
