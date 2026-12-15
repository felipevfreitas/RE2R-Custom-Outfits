using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
using System.Text.RegularExpressions;

namespace CustomOutfits
{
    internal sealed class Re4CostumeTables
    {
        private readonly Dictionary<string, PrefabPart> prefabs, ownRedirects, baseRedirects, redirects;
        private readonly HashSet<string> redirectMeshes;
        internal readonly Dictionary<string, List<JObj>> FileParts = new Dictionary<string, List<JObj>>();
        internal readonly Dictionary<string, List<object>> Rules;

        internal Re4CostumeTables(string modRoot, Dictionary<string, List<NativeFile>> byVirt, string slug,
            string baseRoot, Dictionary<string, List<NativeFile>> baseVirt)
        {
            prefabs = PrefabParts(modRoot, byVirt);
            var listed = CostumeTablePrefabs(modRoot, byVirt);
            ownRedirects = CostumeSlotRedirects(prefabs, listed).ToDictionary(p => p.Key, p => p.Value);
            baseRedirects = baseRoot != null
                ? CostumeSlotRedirects(PrefabParts(baseRoot, baseVirt), CostumeTablePrefabs(baseRoot, baseVirt)).ToDictionary(p => p.Key, p => p.Value)
                : new Dictionary<string, PrefabPart>();
            redirects = new Dictionary<string, PrefabPart>(baseRedirects);
            foreach (var p in ownRedirects) redirects[p.Key] = p.Value;
            redirectMeshes = new HashSet<string>(redirects.Values.Select(p => p.Mesh));
            Rules = BuildRules(byVirt, prefabs, listed, FileParts, slug);
        }

        // The prefab can dress a different mesh from the one in this slot (e.g. the figure-viewer mesh in Fiorayne).
        internal bool SuppressMesh(string key, string mesh) => prefabs.ContainsKey(key) && !redirectMeshes.Contains(mesh);

        internal bool IsRedirected(string key) => redirects.ContainsKey(key);
        internal bool IsOwnRedirect(string key) => ownRedirects.ContainsKey(key);

        internal Dictionary<string, List<string>> SlotsByCharacter() =>
            redirects.Keys.Where(k => Re4.Dirs.ContainsKey(k.Split('/')[0])).GroupBy(k => Re4.Dirs[k.Split('/')[0]])
                .ToDictionary(g => g.Key, g => g.ToList());

        internal (PrefabPart Prefab, bool MeshChanged, bool MaterialChanged) RedirectFor(string key, bool isAddon)
        {
            var prefab = redirects[key];
            baseRedirects.TryGetValue(key, out var inherited);
            bool ownRedirect = isAddon && IsOwnRedirect(key);
            return (prefab, ownRedirect && inherited?.Mesh != prefab.Mesh, ownRedirect && inherited?.Mdf != prefab.Mdf);
        }

        // a costume prefab the mod brings (appsystem/character/<x>/costume/cha104_01.pfb) that puts other files on a part: the
        // files it names. Fiorayne's armor makes the armor's piece 01 Ashley's hair (cha100_20 + its chain); its own cha104_01
        // mesh is only for the figure viewer, and putting it on the piece crashed the game (2026-12-12)
        internal sealed class PrefabPart { public string Mesh, Mdf, Chain, Gpuc; }
        private static Dictionary<string, PrefabPart> PrefabParts(string modRoot, Dictionary<string, List<NativeFile>> byVirt)
        {
            var output = new Dictionary<string, PrefabPart>();
            foreach (var k in byVirt.Keys.Where(k => k.EndsWith(".pfb") && k.Contains("/appsystem/character/") && k.Contains("/costume/")))
            {
                var m = Regex.Match(Path.GetFileNameWithoutExtension(k), @"^(cha(\d))(\d\d)_(\d\d)$");
                if (!m.Success) continue;
                string stem = m.Value, key = "cha" + m.Groups[2].Value + "/" + m.Groups[1].Value + m.Groups[3].Value + "/" + m.Groups[4].Value + "/" + stem;
                var pp = ReadPrefab(modRoot, byVirt, k);
                // (a prefab that keeps the part's own mesh changes nothing here)
                if (pp == null || pp.Mesh.Substring(Re4.RootOf(pp.Mesh).Length) == key + ".mesh") continue;
                output[key] = pp;
            }
            return output;
        }

        private static string DirOf(string virt) => virt.Substring(Re4.RootOf(virt).Length).Split('/')[0];

        // the files a prefab names (its first mesh, mdf2, chain, GPU cloth), or null without a mesh
        private static PrefabPart ReadPrefab(string modRoot, Dictionary<string, List<NativeFile>> byVirt, string k)
        {
            byte[] data = File.ReadAllBytes(byVirt[k][0].FullPath(modRoot));
            // (the prefab's objects, after its resource list: that list can keep files the prefab no longer uses; "Ada -
            // Wilhelmina Hair" lists Leon's hair cha000_20 first, its object wears The Mercenaries' Ada hair, 2026-12-13)
            int start = data.Length >= 0x38 ? (int)Math.Min((long)BitConverter.ToUInt64(data, 0x30), data.Length) & ~1 : 0;
            List<string> Strings(int from) => Regex.Matches(Encoding.Unicode.GetString(data, from, (data.Length - from) & ~1), "[ -~]{6,}").Cast<Match>()
                .Select(x => x.Value.TrimStart('@').Replace('\\', '/').ToLowerInvariant()).Where(x => Re4.InChar(x)).ToList();
            var strs = Strings(start);
            if (!strs.Any(x => x.EndsWith(".mesh"))) strs = Strings(0);
            string First(string ext) => strs.FirstOrDefault(x => x.EndsWith(ext));
            string mesh = First(".mesh");
            return mesh == null ? null : new PrefabPart { Mesh = mesh, Mdf = First(".mdf2"), Chain = First(".chain"), Gpuc = First(".gpuc") };
        }

        private static HashSet<string> CostumeTablePrefabs(string modRoot, Dictionary<string, List<NativeFile>> byVirt)
        {
            var listed = new HashSet<string>();
            foreach (var k in byVirt.Keys.Where(k => k.Contains(".user") && k.Contains("/costume/")))
            {
                byte[] data = File.ReadAllBytes(byVirt[k][0].FullPath(modRoot));
                foreach (Match m in Regex.Matches(Encoding.Unicode.GetString(data, 0, data.Length & ~1), @"(cha\d{3}_\d\d)\.pfb", RegexOptions.IgnoreCase))
                    listed.Add(m.Groups[1].Value.ToLowerInvariant());
            }
            return listed;
        }

        private static IEnumerable<KeyValuePair<string, PrefabPart>> CostumeSlotRedirects(Dictionary<string, PrefabPart> prefabs, HashSet<string> listed)
        {
            // A costume table can list replacements for existing slots. Ada's Evening Gown swaps cha801_00 and _01.
            foreach (var p in prefabs)
                if (listed.Contains(Path.GetFileName(p.Key)) && p.Key.Split('/')[1] == p.Value.Mesh.Substring(Re4.RootOf(p.Value.Mesh).Length).Split('/')[1])
                    yield return p;
        }

        // The runtime replaces the game's prefab with the one the mod names. For strand hair it can use a second prefab
        // from the mod's table for that costume (Fiorayne: cha104_01 -> cha100_20 / cha100_21).
        private static Dictionary<string, List<object>> BuildRules(Dictionary<string, List<NativeFile>> byVirt, Dictionary<string, PrefabPart> prefabs,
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
                if (!Re4.Dirs.TryGetValue(kv.Key.Split('/')[0], out var ch)) continue;
                // files the mod itself brings (Wilhelmina Hair: Ada's story hair cha200_20/21 made The Mercenaries' hair
                // cha800_20, which the mod replaces too): the part wears the mod's copies, converted with their own part
                if (byVirt.ContainsKey(kv.Value.Mesh))
                {
                    string Mine(string virt) => "custom_outfits/" + slug + "/" + Re4.GamePath(virt);
                    var fm = new JObj().Set("game", kv.Key).Set("mesh", Mine(kv.Value.Mesh));
                    string mdf = kv.Value.Mdf;
                    if (mdf != null && byVirt.ContainsKey(mdf))
                    {
                        string md = Mine(mdf);
                        fm.Set("mdf_dir", md.Substring(0, md.LastIndexOf('/') + 1))
                            .Set("mdfs", new List<object> { Path.GetFileNameWithoutExtension(ModFiles.StripVer(Path.GetFileName(byVirt[mdf][0].Rel))) });
                    }
                    else if (mdf != null && Re4.InChar(mdf))
                    {
                        string md = Re4.GamePath(mdf);
                        fm.Set("mdf_dir", md.Substring(0, md.LastIndexOf('/') + 1)).Set("mdfs", new List<object> { Path.GetFileNameWithoutExtension(md) });
                    }
                    else fm.Set("mdfs", new List<object>());
                    if (kv.Value.Chain != null) fm.Set("chain", byVirt.ContainsKey(kv.Value.Chain) ? Mine(kv.Value.Chain) : Re4.GamePath(kv.Value.Chain));
                    if (!fileParts.TryGetValue(ch, out var ml)) fileParts[ch] = ml = new List<JObj>();
                    if (!ml.Any(x => x.Any(p => p.Key == "game" && (string)p.Value == kv.Key))) ml.Add(fm);
                    continue;
                }
                // another character's files (HUNK over Leon's Casual: The Mercenaries' HUNK, chi300): the character's costume table
                // has no prefab of them (the rule found nothing), so the part wears those game files instead
                if (!Re4.Dirs.TryGetValue(DirOf(kv.Value.Mesh), out var tch) || tch != ch)
                {
                    var fp = new JObj().Set("game", kv.Key).Set("mesh", Re4.GamePath(kv.Value.Mesh));
                    if (kv.Value.Mdf != null && Re4.InChar(kv.Value.Mdf))
                    {
                        string md = Re4.GamePath(kv.Value.Mdf);
                        fp.Set("mdf_dir", md.Substring(0, md.LastIndexOf('/') + 1)).Set("mdfs", new List<object> { Path.GetFileNameWithoutExtension(md) });
                    }
                    else fp.Set("mdfs", new List<object>());
                    if (kv.Value.Chain != null) fp.Set("chain", Re4.GamePath(kv.Value.Chain));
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

    }
}
