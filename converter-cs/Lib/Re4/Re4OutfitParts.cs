using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text.RegularExpressions;

namespace CustomOutfits
{
    internal sealed class Re4OutfitParts
    {
        private readonly Dictionary<string, List<NativeFile>> byVirt, baseVirt;
        private readonly Re4Resources resources;
        private readonly Re4CostumeTables costumeTables;
        private readonly ConvertReport report;
        private readonly string slug, baseSlug;
        private readonly bool isAddon, sharedBase;
        private readonly HashSet<string> usedChains = new HashSet<string>();

        internal Re4OutfitParts(Dictionary<string, List<NativeFile>> byVirt, Dictionary<string, List<NativeFile>> baseVirt,
            Re4Resources resources, Re4CostumeTables costumeTables, ConvertReport report, string slug, string baseSlug, bool isAddon, bool sharedBase = false)
        {
            this.byVirt = byVirt;
            this.baseVirt = baseVirt;
            this.resources = resources;
            this.costumeTables = costumeTables;
            this.report = report;
            this.slug = slug;
            this.baseSlug = baseSlug;
            this.isAddon = isAddon;
            this.sharedBase = sharedBase;
        }

        internal sealed class Part
        {
            public string Key;        // "cha1/cha100/00/cha100_00" (lowercase): the game mesh it replaces
            public string Folder;     // "_chainsaw/character/ch/cha1/cha100/00/"
            public string Root;       // "_chainsaw/character/ch/" (Roots)
            public bool Mesh;         // the mod brings the mesh
            public List<string> Mdfs = new List<string>(); // mdf2 names the mod brings for it (as spelled in the mod)
        }

        // the parts of a mod by character: a part per mesh of a character folder, and per folder with only mdf2 (a recolour)
        internal static Dictionary<string, List<Part>> Find(Dictionary<string, List<NativeFile>> byVirt, List<string> warnings)
        {
            var byChar = new Dictionary<string, List<Part>>();
            var folders = byVirt.Keys.Where(k => Re4.InChar(k) && (k.EndsWith(".mesh") || k.EndsWith(".mdf2")))
                .GroupBy(k => k.Substring(0, k.LastIndexOf('/') + 1));
            var unknown = new HashSet<string>();
            foreach (var g in folders.OrderBy(g => g.Key, StringComparer.Ordinal))
            {
                string root = Re4.RootOf(g.Key);
                string dir = g.Key.Substring(root.Length).Split('/')[0];
                if (!Re4.Dirs.TryGetValue(dir, out var ch)) { unknown.Add(dir); continue; }
                var meshes = g.Where(k => k.EndsWith(".mesh")).Select(k => Path.GetFileNameWithoutExtension(k)).OrderBy(x => x).ToList();
                var mdfs = g.Where(k => k.EndsWith(".mdf2"))
                    .Select(k => Path.GetFileName(ModFiles.StripVer(byVirt[k][0].Rel)))
                    .Select(n => n.Substring(0, n.Length - 5)).OrderBy(x => x).ToList();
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

        private JObj WriteRedirectedPart(string key)
        {
            var (prefab, meshChanged, materialChanged) = costumeTables.RedirectFor(key, isAddon);
            var part = new JObj().Set("game", key).Set("mesh", resources.RedirectResource(prefab.Mesh, meshChanged));
            string mdf = prefab.Mdf;
            var names = new List<string>();
            var layer = new List<Re4Resources.MaterialCopy>();
            bool ownMdf = mdf != null && byVirt.ContainsKey(mdf);
            if (mdf != null)
            {
                string file = Re4.GamePath(mdf);
                if (ownMdf || baseVirt.ContainsKey(mdf))
                {
                    var copy = resources.WriteMdf(mdf, resources.ReadMdf(mdf), ownMdf || materialChanged);
                    file = resources.CustomPath(copy != null ? slug : baseSlug, mdf);
                    if (copy != null) layer.Add(copy);
                }
                part.Set("mdf_dir", file.Substring(0, file.LastIndexOf('/') + 1));
                names.Add(Path.GetFileNameWithoutExtension(file));
            }
            part.Set("mdfs", names);
            if (prefab.Chain != null)
            {
                part.Set("chain", resources.RedirectResource(prefab.Chain));
                usedChains.Add(prefab.Chain);
            }
            if (prefab.Gpuc != null) part.Set("gpuc", resources.RedirectResource(prefab.Gpuc));
            if (isAddon)
            {
                var own = new List<string>();
                if (ownMdf || materialChanged) own.Add("mdf");
                if (byVirt.ContainsKey(prefab.Mesh) || meshChanged) own.Add("mesh");
                part.Set("layer", new JObj().Set("own", own).Set("tex", own.Contains("mdf") ? new List<object>() : resources.TextureLayer(layer)));
            }
            return part;
        }

        private (JObj Part, bool Changed) WriteModPrefabPart(Re4CostumeTables.ModPrefabPart item)
        {
            var pp = item.Prefab;
            string key = item.Key;
            bool ownMesh = byVirt.ContainsKey(pp.Mesh);
            string mesh = ownMesh ? resources.CustomPath(slug, pp.Mesh) : resources.CustomPath(baseSlug, pp.Mesh);
            if (ownMesh) resources.Copy(pp.Mesh);

            bool ownMdf = pp.Mdf != null && byVirt.ContainsKey(pp.Mdf);
            bool baseMdf = !ownMdf && pp.Mdf != null && baseVirt.ContainsKey(pp.Mdf);
            var rewritten = new List<Re4Resources.MaterialCopy>();
            string mdfPath = null, mdfName = null;
            if (ownMdf)
            {
                resources.WriteMdf(pp.Mdf, resources.ReadMdf(pp.Mdf), true);
                mdfPath = resources.CustomPath(slug, pp.Mdf);
                mdfName = resources.FileName(pp.Mdf);
            }
            else if (baseMdf)
            {
                var copy = resources.WriteMdf(pp.Mdf, resources.ReadMdf(pp.Mdf), false);
                if (copy != null)
                {
                    rewritten.Add(copy);
                    mdfPath = resources.CustomPath(slug, pp.Mdf);
                }
                else mdfPath = resources.CustomPath(baseSlug, pp.Mdf);
                mdfName = resources.FileName(pp.Mdf);
            }
            else if (pp.Mdf != null && Re4.InChar(pp.Mdf))
            {
                mdfPath = Re4.GamePath(pp.Mdf);
                mdfName = Path.GetFileNameWithoutExtension(mdfPath);
            }

            var part = new JObj().Set("game", key).Set("mesh", mesh);
            if (mdfPath != null)
            {
                part.Set("mdf_dir", mdfPath.Substring(0, mdfPath.LastIndexOf('/') + 1));
                part.Set("mdfs", new List<object> { mdfName });
            }
            else part.Set("mdfs", new List<object>());

            bool ownChain = pp.Chain != null && byVirt.ContainsKey(pp.Chain);
            if (ownChain)
            {
                resources.Copy(pp.Chain);
                usedChains.Add(pp.Chain);
                part.Set("chain", resources.CustomPath(slug, pp.Chain));
            }
            else if (pp.Chain != null && baseVirt.ContainsKey(pp.Chain)) part.Set("chain", resources.CustomPath(baseSlug, pp.Chain));
            else if (pp.Chain != null && Re4.InChar(pp.Chain)) part.Set("chain", Re4.GamePath(pp.Chain));

            bool ownGpuc = pp.Gpuc != null && byVirt.ContainsKey(pp.Gpuc);
            if (ownGpuc)
            {
                resources.Copy(pp.Gpuc);
                part.Set("gpuc", resources.CustomPath(slug, pp.Gpuc));
            }
            else if (pp.Gpuc != null && baseVirt.ContainsKey(pp.Gpuc)) part.Set("gpuc", resources.CustomPath(baseSlug, pp.Gpuc));
            else if (pp.Gpuc != null && Re4.InChar(pp.Gpuc)) part.Set("gpuc", Re4.GamePath(pp.Gpuc));

            if (isAddon)
            {
                var own = new List<object>();
                if (ownMdf) own.Add("mdf");
                if (ownMesh) own.Add("mesh");
                part.Set("layer", new JObj().Set("own", own).Set("tex", ownMdf ? new List<object>() : resources.TextureLayer(rewritten)));
            }
            bool partChanged = item.OwnPrefab || ownMesh || ownMdf || rewritten.Count > 0 || ownChain || ownGpuc;
            return (part, partChanged);
        }

        // A null result means this option makes no changes that warrant an outfit manifest for the character.
        internal List<object> Build(string character, List<Part> mine, List<Part> theirs, List<string> slots)
        {
            var list = new List<object>();
            var emittedKeys = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            bool changed = false;
            var keys = mine.Select(p => p.Key).Union(theirs.Select(p => p.Key)).OrderBy(k => k, StringComparer.Ordinal);
            foreach (var key in keys)
            {
                var p = mine.FirstOrDefault(x => x.Key == key);
                var b = theirs.FirstOrDefault(x => x.Key == key);
                if (p != null) changed = true;
                string meshVirt = (p ?? b).Root + key + ".mesh";
                string mesh = p != null && p.Mesh ? resources.CustomPath(slug, meshVirt)
                    : b != null && b.Mesh ? resources.CustomPath(baseSlug, meshVirt) : Re4.GamePath(meshVirt);
                if (p != null && p.Mesh) resources.Copy(meshVirt);
                List<string> mdfs; string mdfDir;
                string folder = (p ?? b).Folder;
                // the materials: the mod's own, else (add-on) the option's with the textures the add-on brings, else the
                // option's as they are, else the game's
                // (a part the add-on doesn't name may still share an mdf2 it brings: cha002_02 wears cha200_00.mdf2)
                string MdfVirt(string n) => (folder + n + ".mdf2").ToLowerInvariant();
                bool own = p != null && p.Mdfs.Count > 0 || b != null && b.Mdfs.Any(n => byVirt.ContainsKey(MdfVirt(n)));
                var from = p != null && p.Mdfs.Count > 0 ? p.Mdfs : b != null ? b.Mdfs : new List<string>();
                var rewritten = new List<Re4Resources.MaterialCopy>();
                var writtenNames = new List<string>();
                string primary = Path.GetFileName(key);
                foreach (var n in from)
                {
                    string virt = MdfVirt(n);
                    byte[] src = resources.ReadMdf(virt);
                    if (!Mdf2.HasHeader(src) && n.StartsWith(primary + "_", StringComparison.OrdinalIgnoreCase)
                        && from.Contains(primary, StringComparer.OrdinalIgnoreCase) && Mdf2.HasHeader(resources.ReadMdf(MdfVirt(primary))))
                    {
                        report.Warnings.Add($"{virt}: unreadable material variant. The part will use {primary}.mdf2 instead.");
                        continue;
                    }
                    var copy = resources.WriteMdf(virt, src, own);
                    if (copy == null) continue; // the add-on brings none of its textures
                    rewritten.Add(copy);
                    writtenNames.Add(n);
                }
                if (writtenNames.Count > 0)
                {
                    mdfs = writtenNames;
                    mdfDir = resources.CustomPath(slug, folder);
                    changed = true;
                }
                else if (b != null && b.Mdfs.Count > 0)
                {
                    mdfs = b.Mdfs.Where(n => Mdf2.HasHeader(resources.ReadMdf(MdfVirt(n)))).ToList();
                    mdfDir = resources.CustomPath(baseSlug, folder);
                }
                else { mdfs = new List<string>(); mdfDir = null; }
                var e = new JObj().Set("game", key).Set("mesh", mesh);
                if (mdfDir != null) e.Set("mdf_dir", mdfDir);
                e.Set("mdfs", mdfs.Cast<object>().ToList());
                // the GPU cloth the mod brings for its mesh ("cha1/cha104/cha104_01.gpuc", or in the part's folder): the game's
                // cloth left on a mesh that differs crashed the game (Fiorayne armor, 2026-12-12); also next to the character
                // folder ("cha1/cha100_01.gpuc": the Lady's jacket, dropped before, 2026-12-15)
                if (p != null && p.Mesh)
                {
                    string file = key.Substring(key.LastIndexOf('/') + 1);
                    string up = folder.Substring(0, folder.TrimEnd('/').LastIndexOf('/') + 1);
                    string top = up.Substring(0, up.TrimEnd('/').LastIndexOf('/') + 1);
                    string gv = new[] { up + file + ".gpuc", folder + file + ".gpuc", top + file + ".gpuc" }
                        .Select(x => x.ToLowerInvariant()).FirstOrDefault(byVirt.ContainsKey);
                    if (gv != null) { resources.Copy(gv); e.Set("gpuc", resources.CustomPath(slug, gv)); }
                    // its physics (chain): the game's copy is next to the character folder (cha1/cha104_00.chain, the path the
                    // costume prefab names); also in the costume or the part's folder. Fiorayne's armor cape, 2026-12-12
                    string cv = new[] { top + file + ".chain", up + file + ".chain", folder + file + ".chain" }
                        .Select(x => x.ToLowerInvariant()).FirstOrDefault(byVirt.ContainsKey);
                    if (cv != null)
                    {
                        resources.Copy(cv);
                        e.Set("chain", resources.CustomPath(slug, cv));
                        foreach (var dir in new[] { top, up, folder }) usedChains.Add((dir + file + ".chain").ToLowerInvariant());
                    }
                }
                // add-on: what it changes over the option, so several can be worn at once (Lib/Layers.cs)
                if (isAddon)
                {
                    var ownList = new List<object>();
                    if (own) ownList.Add("mdf");
                    if (p != null && p.Mesh) ownList.Add("mesh");
                    e.Set("layer", new JObj().Set("own", ownList).Set("tex", own ? new List<object>() : resources.TextureLayer(rewritten)));
                }
                if (!costumeTables.IsRedirected(key)) { list.Add(e); emittedKeys.Add(key); }
            }
            if (slots != null)
            {
                list.InsertRange(0, slots.Select(WriteRedirectedPart));
                foreach (var s in slots) emittedKeys.Add(s);
                changed |= slots.Any(costumeTables.IsOwnRedirect);
            }
            // parts that wear other character files (from the mod or the game)
            if (costumeTables.FileParts.TryGetValue(character, out var fileParts))
            {
                list.AddRange(fileParts);
                foreach (var fp in fileParts)
                    if (fp.FirstOrDefault(p => p.Key == "game").Value is string gk) emittedKeys.Add(gk);
                changed = true;
            }
            if (costumeTables.ModFileParts.TryGetValue(character, out var modFileParts))
            {
                var pending = modFileParts.Where(x => !emittedKeys.Contains(x.Key)).ToList();
                var built = pending.Select(x => (Item: x, Built: WriteModPrefabPart(x))).ToList();
                foreach (var x in built)
                {
                    list.Add(x.Built.Part);
                    emittedKeys.Add(x.Item.Key);
                    changed |= x.Built.Changed;
                }
                if (changed && sharedBase)
                {
                    foreach (var x in pending)
                    {
                        var pp = x.Prefab;
                        if (!byVirt.ContainsKey(pp.Mesh) && baseVirt.ContainsKey(pp.Mesh)) resources.CopyBase(pp.Mesh);
                        if (pp.Mdf != null && baseVirt.ContainsKey(pp.Mdf)) resources.WriteBaseMdf(pp.Mdf);
                        if (pp.Chain != null && baseVirt.ContainsKey(pp.Chain)) resources.CopyBase(pp.Chain);
                        if (pp.Gpuc != null && baseVirt.ContainsKey(pp.Gpuc)) resources.CopyBase(pp.Gpuc);
                    }
                }
            }
            return changed ? list : null;
        }

        internal void WarnUnusedPhysics()
        {
            if (byVirt.Keys.Any(k => Re4.InChar(k) && k.EndsWith(".chain") && !usedChains.Contains(k)))
                report.Warnings.Add("Some physics files (.chain) of the mod are not used: those parts move with the game's physics.");
            if (byVirt.Keys.Any(k => Re4.InChar(k) && k.EndsWith(".jcns")))
                report.Warnings.Add("The mod brings joint constraints (.jcns): they are not used, the game's are kept.");
        }
    }
}
