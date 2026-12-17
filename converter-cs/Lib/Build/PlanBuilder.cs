using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;

namespace CustomOutfits
{
    internal static class PlanBuilder
    {
        /// <summary>overwrite: writes the new file and deletes the original (no backup; the user already confirmed a warning).</summary>
        internal static BuildResult Build(Plan plan, string outZip, bool overwrite)
        {
            // everything switched off in the window: nothing to convert
            if (plan.Options.SelectMany(o => o.Outfits).All(x => x.Disabled || x.Pickable.Count > 0 && x.Pickable.All(p => p.Disabled)))
                throw new IOException("every part of this mod is switched off");
            OutfitPictures.DrawMissingPictures(plan); // (the window may still be drawing it: waits for it)
            string staging = TempFolders.Create("build");
            try
            {
                string pkgName = PackageWriter.SafeFileName(plan.PackageName);
                // staged under a short folder name ("p"): the package name is only given inside the .zip, so the
                // staging paths stay under Windows' 260-character limit
                string pkgDir = Path.Combine(staging, "p");
                Directory.CreateDirectory(pkgDir);
                var result = new BuildResult();
                var dlcSwaps = new List<(string Option, string Part, string Label, List<string> Textures)>();
                foreach (var opt in plan.Options)
                {
                    var names = new Dictionary<string, string>();
                    var variantNames = new Dictionary<string, string>();
                    var each = new HashSet<string>();
                    var pictures = new Dictionary<string, string>();
                    var picturesDrawn = new HashSet<string>();
                    var autoDrawn = new Dictionary<string, string>();
                    var disabled = new HashSet<string>();
                    foreach (var o in opt.Outfits)
                    {
                        // parts and versions switched off in the window: left out of the package
                        if (o.Disabled) disabled.Add(o.Character + "|" + o.Part);
                        foreach (var pv in o.Pickable) if (pv.Disabled) disabled.Add(o.Character + "|" + o.Part + "|" + pv.Key);
                        names[o.Character + "|" + o.Part] = (string.IsNullOrWhiteSpace(o.Name) ? opt.Name : o.Name).Trim();
                        foreach (var pv in o.Pickable) if (!string.IsNullOrWhiteSpace(pv.Name)) variantNames[o.Character + "|" + o.Part + "|" + pv.Key] = pv.Name.Trim();
                        if (o.EachEntry)
                        {
                            each.Add(o.Character + "|" + o.Part);
                            OutfitPictures.CollectVariantPictures(plan, o, pictures, picturesDrawn, autoDrawn);
                        }
                    }
                    var rep = ConverterGames.ConvertOption(plan.Game, opt.Root, pkgDir, opt.Slug, opt.Name,
                        OutfitPictures.WithConversionPictures(plan, opt, new ConvertOptions
                        {
                            Names = names,
                            VariantNames = variantNames,
                            VariantPictures = pictures,
                            VariantPicturesDrawn = picturesDrawn,
                            VariantDrawn = autoDrawn,
                            Disabled = disabled,
                            EachEntry = each,
                            PackageName = ModNames.GroupDefault(plan),
                            GroupNames = plan.GroupNames,
                            GameDir = plan.GameDir,
                            BaseRoot = opt.BaseRoot,
                            BaseSlug = opt.BaseSlug,
                            SharedBase = opt.SharedBase,
                            Standalone = !opt.IsAddon && opt.BaseRoot != null,
                            ParentSlug = plan.Options.FirstOrDefault(o => o.Root == opt.BaseRoot && o.IsAddon)?.Slug,
                            OtherRoots = plan.Options.Select(o => o.Root).Where(r => r != opt.Root).ToList(),
                            Package = ModNames.ShortHash(Path.GetFileName(plan.Input.TrimEnd('\\', '/'))),
                        }));
                    result.Outfits += rep.Outfits.Count;
                    foreach (var w in rep.Warnings) result.Warnings.Add(opt.Name + ": " + w);
                    foreach (var d in rep.DlcSwaps) dlcSwaps.Add((opt.Name, d.Part, d.Label, d.Textures));
                }
                if (dlcSwaps.Count > 0) result.Warnings.Add(PlanOptions.DlcSwapWarning(dlcSwaps));
                PackageWriter.WriteMetadata(plan, OutfitPictures.MainOption(plan) ?? new PlanOption(), pkgDir);
                PackageWriter.WriteZip(staging, pkgDir, pkgName, outZip, plan, overwrite);
                result.Output = outZip;
                return result;
            }
            finally { TempFolders.TryDelete(staging); }
        }
    }
}
