using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;

namespace CustomOutfits
{
    internal sealed class Re3Materials
    {
        internal sealed class Unit
        {
            internal readonly bool FromMod, FromBase;
            internal readonly int Changed;
            internal readonly MaterialBatch Batch;

            internal Unit(bool fromMod, bool fromBase, int changed, MaterialBatch batch)
            {
                FromMod = fromMod;
                FromBase = fromBase;
                Changed = changed;
                Batch = batch;
            }
        }

        private const string MmtrVer = "1905100741"; // non-RT
        private readonly string modRoot, outRoot;
        private readonly ConvertOptions opts;
        private readonly ConvertReport report;
        private readonly GamePaks paks;
        private readonly bool dry;
        private readonly Re3Resources resources;
        private readonly Dictionary<string, List<NativeFile>> byVirt, baseVirt;

        internal Re3Materials(string modRoot, string outRoot, ConvertOptions opts, ConvertReport report,
            GamePaks paks, Re3Resources resources, Dictionary<string, List<NativeFile>> byVirt, Dictionary<string, List<NativeFile>> baseVirt)
        {
            this.modRoot = modRoot;
            this.outRoot = outRoot;
            this.opts = opts;
            this.report = report;
            this.paks = paks;
            this.resources = resources;
            this.byVirt = byVirt;
            this.baseVirt = baseVirt;
            dry = opts.DryRun;
        }

        internal Unit Rewrite(string virt, Func<string, string> mapTexture)
        {
            var source = new List<(string Natives, string Version, byte[] Data)>();
            bool fromMod = byVirt.TryGetValue(virt, out var files);
            bool fromBase = !fromMod && resources.BaseHas(virt);
            if (fromMod || fromBase)
            {
                string root = fromMod ? modRoot : opts.BaseRoot;
                foreach (var f in fromMod ? files : baseVirt[virt])
                    source.Add((f.Natives.ToLowerInvariant(), f.Rel.Substring(f.Rel.LastIndexOf('.') + 1), File.ReadAllBytes(f.FullPath(root))));
            }
            else
                foreach (var ver in Re3.MdfVers)
                {
                    var data = paks.ReadAny($"natives/stm/{virt}.{ver}");
                    if (data != null) source.Add(("natives/stm", ver, data));
                }
            if (source.Count == 0) return null;

            var batch = new MaterialBatch(source, mapTexture);
            int changed = batch.Changed;
            // An add-on only counts changes it makes itself. Its output still points to textures inherited from the base.
            if (opts.BaseRoot != null && changed > 0)
                Mdf2.RewriteTexturePaths(batch.Original, p => resources.BaseHas(p.ToLowerInvariant()) ? null : mapTexture(p), out changed);
            return new Unit(fromMod, fromBase, changed, batch);
        }

        internal void Write(string path, Unit material)
        {
            if (dry) return;
            material.Batch.Write((natives, version) => ModFiles.OsPath(outRoot, natives, path + "." + version));
        }

        internal List<string> CheckDependencies(string part, Unit material)
        {
            var missing = new List<string>();
            foreach (var mat in Mdf2.Parse(material.Batch.FirstRewritten))
            {
                // Copy new master materials to the path the rewritten material already expects.
                if (!string.IsNullOrEmpty(mat.Mmtr))
                {
                    string mm = mat.Mmtr.ToLowerInvariant();
                    bool inGame = paks.ExistsAny($"natives/stm/{mat.Mmtr}.{MmtrVer}");
                    if (resources.Has(mm) && !inGame) resources.CopyTo(mm, mm);
                    else if (resources.Has(mm)) report.Warnings.Add($"{part}: the mod changes the game's master material {mat.Mmtr}; that change is not carried over.");
                    else if (!inGame) missing.Add(mat.Mmtr);
                }
                foreach (var t in mat.Textures)
                    if (t.Path.EndsWith(".tex", StringComparison.OrdinalIgnoreCase) && !t.Path.StartsWith("custom_outfits/", StringComparison.OrdinalIgnoreCase)
                        && !paks.HasTexture("stm", t.Path, Re3Resources.TexVer))
                        missing.Add(t.Path);
            }
            return missing.Distinct(StringComparer.OrdinalIgnoreCase).ToList();
        }
    }
}
