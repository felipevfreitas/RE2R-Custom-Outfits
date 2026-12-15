using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text.RegularExpressions;

namespace CustomOutfits
{
    internal sealed class Re2Materials
    {
        internal sealed class Unit
        {
            internal readonly bool FromMod;
            internal readonly string Source;
            internal readonly MaterialBatch Batch;

            internal Unit(bool fromMod, string source, MaterialBatch batch)
            {
                FromMod = fromMod;
                Source = source;
                Batch = batch;
            }
        }

        private readonly string modRoot, outRoot;
        private readonly GamePaks paks;
        private readonly ConvertOptions opts;
        private readonly ConvertReport report;
        private readonly bool dry;

        internal Re2Materials(string modRoot, string outRoot, GamePaks paks, ConvertOptions opts, ConvertReport report)
        {
            this.modRoot = modRoot;
            this.outRoot = outRoot;
            this.paks = paks;
            this.opts = opts;
            this.report = report;
            dry = opts.DryRun;
        }

        internal Unit Rewrite(Re2GroupFiles files, Re2Resources resources, string dir, string bas, string escapedBase)
        {
            // mdf2: from the mod (every version it ships: non-RT and/or RT) or from the pak
            var mdfs = new List<(string Natives, string Version, byte[] Data)>();
            foreach (var f in files.Main.Where(r => ModFiles.PosixDir(r) == dir && Regex.IsMatch(ModFiles.PosixBase(r), $"^{escapedBase}\\.mdf2\\.\\d+$", RegexOptions.IgnoreCase)))
                foreach (var pl in files.MainSources[f])
                    mdfs.Add(($"natives/{pl}", f.Substring(f.LastIndexOf('.') + 1), File.ReadAllBytes(ModFiles.OsPath(modRoot, $"natives/{pl}", files.GamePath, f))));
            bool modMdf = mdfs.Count > 0;
            string mdfSource = modMdf ? "mod" : "pak";
            // an add-on that brings only textures (the colours of "TFD Nell TFO"): the material of the option it is for, which
            // is what the original mod uses once both are installed (its textures are mapped to the add-on's own below)
            if (!modMdf && files.BaseOutfitPath != null)
            {
                foreach (var f in files.BaseSources.Keys.Where(r => ModFiles.PosixDir(r) == dir && Regex.IsMatch(ModFiles.PosixBase(r), $"^{escapedBase}\\.mdf2\\.\\d+$", RegexOptions.IgnoreCase)))
                    foreach (var pl in files.BaseSources[f])
                        mdfs.Add(($"natives/{pl}", f.Substring(f.LastIndexOf('.') + 1), File.ReadAllBytes(ModFiles.OsPath(opts.BaseRoot, $"natives/{pl}", files.GamePath, f))));
                if (mdfs.Count > 0) mdfSource = "base";
            }
            if (mdfs.Count == 0)
            {
                // every version the game has, written to every platform folder the mod uses
                foreach (var ver in Converter.MdfVers)
                {
                    var buf = paks.ReadAny($"natives/x64/{files.GamePath}/{dir}/{bas}.mdf2.{ver}");
                    if (buf != null) foreach (var pl in files.Platforms) mdfs.Add(($"natives/{pl}", ver, buf));
                }
                if (mdfs.Count == 0)
                {
                    report.Warnings.Add($"{files.Character} {dir}: the mod doesn't bring this material (mdf2) and your game doesn't have it: it belongs to a DLC costume you don't own (that part can't work without it), or another mod installed in Fluffy replaces it (uninstall it and try again).");
                    return null;
                }
            }
            resources.DlcSwapped.Clear();
            var batch = new MaterialBatch(mdfs, resources.MapTexture, resources.MapMasterMaterial);
            return new Unit(modMdf, mdfSource, batch);
        }

        internal void Write(Re2GroupFiles files, string dir, string bas, Unit material)
        {
            if (dry) return;
            material.Batch.Write((natives, version) => ModFiles.OsPath(outRoot, natives, files.OutfitPath, dir, $"{bas}.mdf2.{version}".ToLowerInvariant()));
        }
    }
}
