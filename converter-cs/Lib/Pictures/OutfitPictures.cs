using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text.RegularExpressions;

namespace CustomOutfits
{
    internal static class OutfitPictures
    {
        internal static void Prepare(Plan plan, List<string> roots, List<KeyValuePair<PlanOption, ConvertReport>> reports)
        {
            plan.MenuPictureFile = roots.SelectMany(r => Directory.EnumerateFiles(r, "ui0601_*_iam.tex.*", SearchOption.AllDirectories))
                .OrderBy(f => f.EndsWith(".10") ? 0 : 1).FirstOrDefault();
            plan.HasMenuPicture = plan.MenuPictureFile != null;
            if (plan.Game == "re2" || plan.Game == "re3") plan.DrawReports = reports; // (pictures can be drawn later on request, see Redraw)
        }

        /// <summary>A mod without an image (or with one not made for the menu, see FitsMenu): the picture of each body, drawn from the
        /// outfit itself. Nothing to do if already drawn or if the mod has a picture. True when the mod needs this (pictures drawn).</summary>
        internal static bool NeedsDrawnPictures(Plan plan) =>
            (plan.Game == "re2" || plan.Game == "re3") && plan.DrawReports != null && !plan.HasMenuPicture && plan.Options.All(o => !FitsMenu(o.Screenshot));

        internal static void DrawMissingPictures(Plan plan)
        {
            // (the window draws them in the background; saving the mod meanwhile waits here for them)
            lock (plan)
            {
                if (plan.PicturesDrawn || !NeedsDrawnPictures(plan)) return;
                try { DrawPictures(plan, plan.DrawReports, plan.Game == "re3"); }
                catch { /* no picture: the game shows a placeholder */ }
                finally { plan.PicturesDrawn = true; }
            }
        }

        /// <summary>Draws the pictures of a mod in a pose (0 = the first) and makes them the ones used (window: "Change picture").
        /// Pictures already drawn in that pose are reused.</summary>
        internal static void Redraw(Plan plan, int pose)
        {
            if (plan.DrawReports == null) return;
            plan.Pose = Math.Max(0, pose);
            DrawPictures(plan, plan.DrawReports, plan.Game == "re3");
        }

        /// <summary>The picture of the mod in a pose (for the choice in the window), without changing the one used; null if it
        /// can't be drawn.</summary>
        internal static string PosePreview(Plan plan, int pose)
        {
            if (plan.DrawReports == null) return null;
            var all = plan.Options.SelectMany(o => o.Outfits).ToList();
            var keep = all.Select(o => o.Drawn).ToList();
            int keepPose = plan.Pose;
            try
            {
                foreach (var o in all) o.Drawn = null;
                Redraw(plan, pose);
                return (MainOption(plan)?.Outfits ?? new List<PlanOutfit>()).Concat(all).Select(o => o.Drawn).FirstOrDefault(d => d != null && File.Exists(d));
            }
            finally
            {
                for (int i = 0; i < all.Count; i++) all[i].Drawn = keep[i];
                plan.Pose = keepPose;
            }
        }

        /// <summary>How many poses the pictures of this mod can be drawn in (0 = none: no body of a posed character).</summary>
        internal static int PoseCount(Plan plan)
        {
            if (plan.DrawReports == null) return 0;
            var counts = plan.DrawReports.SelectMany(r => r.Value.Outfits).Where(o => o.Part == "body" && o.Variants != null)
                .Select(o => OutfitRender.PoseCount(o.Character)).Where(n => n > 0).ToList();
            return counts.Count == 0 ? 0 : counts.Min();
        }

        // one drawing at a time: the main pictures (read queue) and the pack's pictures (mod screen) can be asked for together
        private static readonly object DrawLock = new object();

        /// <summary>Picture of one outfit of a pack, drawn in a pose (cached per outfit and pose); null if it can't be drawn.</summary>
        internal static string DrawVariant(Plan plan, PlanVariant pv, int pose)
        {
            try
            {
                if (plan.DrawReports == null || pv?.Owner == null) return null;
                var kv = plan.DrawReports.FirstOrDefault(r => r.Key.Outfits.Contains(pv.Owner));
                if (kv.Key == null) return null;
                var body = kv.Value.Outfits.FirstOrDefault(o => o.Character == pv.Owner.Character && o.Part == "body" && o.Variants != null);
                var bv = body?.Variants.FirstOrDefault(v => v.Key == pv.Key);
                if (bv == null) return null;
                lock (DrawLock)
                {
                    if (plan.DrawDir == null) plan.DrawDir = TempFolders.Create("draw");
                    string safe = Regex.Replace(pv.Key ?? "v", "[^a-z0-9_]", "_", RegexOptions.IgnoreCase).ToLowerInvariant();
                    string file = Path.Combine(plan.DrawDir, kv.Key.Slug + "_" + body.Character + "_v_" + safe + "_pose" + pose + ".png");
                    if (File.Exists(file)) return file;
                    var paks = Converter.Paks(plan.GameDir);
                    var rgba = plan.Game == "re3" ? Re3PictureRenderer.RenderBody(plan, paks, plan.DrawReports, kv, body, bv, pose) : Re2PictureRenderer.RenderBody(plan, paks, plan.DrawReports, kv, body, bv, pose);
                    if (rgba == null) return null;
                    OutfitRender.SavePng(rgba, 1024, 1024, file);
                    return file;
                }
            }
            catch { return null; } // this outfit can't be drawn (RT-only files, unknown format): automatic falls back to the mod's picture
        }

        internal static void CollectVariantPictures(Plan plan, PlanOutfit outfit, Dictionary<string, string> pictures,
            HashSet<string> picturesDrawn, Dictionary<string, string> autoDrawn)
        {
            foreach (var pv in outfit.Pickable)
            {
                string key = outfit.Character + "|" + outfit.Part + "|" + pv.Key;
                if (pv.Picture != null)
                {
                    pictures[key] = pv.Picture;
                    if (pv.PictureDrawn) picturesDrawn.Add(key);
                    continue;
                }
                // Automatic: the mod's own picture of that costume, else one drawn from this outfit.
                if (Converter.MenuPictureFile(pv.Root, outfit.Character, pv.Costumes) != null) continue;
                if (pv.Drawn == null || !File.Exists(pv.Drawn)) pv.Drawn = DrawVariant(plan, pv, plan.Pose);
                if (pv.Drawn != null) autoDrawn[key] = pv.Drawn;
            }
        }

        internal static ConvertOptions WithConversionPictures(Plan plan, PlanOption opt, ConvertOptions options)
        {
            options.Thumbnail = plan.CustomPicture ?? (plan.PictureChoice == "pose" ? null
                : plan.PictureChoice == "mod" ? ModPicture(plan, opt) : MenuShot(plan, opt));
            options.ThumbnailForced = plan.CustomPicture != null || plan.PictureChoice == "pose";
            options.Drawn = plan.CustomPicture == null && plan.PictureChoice == "mod" ? null
                : opt.Outfits.Where(o => o.Drawn != null).GroupBy(o => o.Character).ToDictionary(g => g.Key, g => g.First().Drawn);
            return options;
        }

        internal static byte[] RenderFramed(List<RenderPart> parts, Dictionary<string, double[]> pose, string poseKey, RenderOptions options)
        {
            if (OutfitRender.Camera(poseKey, out var camera, out var fovY))
            {
                options.Camera = camera;
                options.FovX = fovY;
            }
            var rgba = OutfitRender.Render(parts, pose, 1024, 1024, options);
            // Back up the same camera if the outfit is cut off, keeping its angle.
            for (int k = 0; k < 4 && options.Camera != null && OutfitRender.TouchesBorder(rgba, 1024, 1024); k++)
            {
                options.FovX *= 1.12;
                rgba = OutfitRender.Render(parts, pose, 1024, 1024, options);
            }
            return rgba;
        }

        private static void DrawPictures(Plan plan, List<KeyValuePair<PlanOption, ConvertReport>> reports, bool re3)
        {
            var paks = Converter.Paks(plan.GameDir);
            foreach (var kv in reports)
                foreach (var body in kv.Value.Outfits.Where(o => o.Part == "body" && o.Variants != null))
                {
                    string poseKey = re3 ? body.Character : OutfitRender.PoseKey(body.Character, plan.Pose) ?? body.Character;
                    var pose = OutfitRender.Pose(poseKey);
                    var po = kv.Key.Outfits.FirstOrDefault(x => x.Character == body.Character && x.Part == "body");
                    if (re3)
                    {
                        var model = Re3.Models.FirstOrDefault(m => m.Id == body.Character);
                        if (pose == null || po == null || model == null)
                        {
                            if (Environment.GetEnvironmentVariable("CO_DEBUG") != null)
                                plan.Warnings.Add("picture skipped: pose " + (pose != null) + ", plan outfit " + (po != null) + ", model " + (model != null));
                            continue;
                        }
                    }
                    else if (pose == null || po == null) continue;
                    if (plan.DrawDir != null)
                    {
                        string done = Path.Combine(plan.DrawDir, kv.Key.Slug + "_" + body.Character + "_pose" + plan.Pose + ".png");
                        if (File.Exists(done)) { po.Drawn = done; continue; } // drawn before in this pose
                    }
                    try
                    {
                        byte[] rgba;
                        lock (DrawLock)
                            rgba = re3 ? Re3PictureRenderer.RenderBody(plan, paks, reports, kv, body, body.Variants[body.Default], plan.Pose)
                                : Re2PictureRenderer.RenderBody(plan, paks, reports, kv, body, body.Variants[body.Default], plan.Pose);
                        if (rgba == null)
                        {
                            if (re3 && Environment.GetEnvironmentVariable("CO_DEBUG") != null) plan.Warnings.Add("picture skipped: body files not found");
                            continue;
                        }
                        if (plan.DrawDir == null) plan.DrawDir = TempFolders.Create("draw");
                        string file = Path.Combine(plan.DrawDir, kv.Key.Slug + "_" + body.Character + "_pose" + plan.Pose + ".png");
                        OutfitRender.SavePng(rgba, 1024, 1024, file);
                        po.Drawn = file;
                    }
                    catch (Exception ex)
                    {
                        if (re3 && Environment.GetEnvironmentVariable("CO_DEBUG") != null) plan.Warnings.Add("picture: " + ex);
                    }
                }
        }

        private static readonly Dictionary<string, bool> FitsCache = new Dictionary<string, bool>(StringComparer.OrdinalIgnoreCase);
        /// <summary>The mod's image is made for the costume menu: it has a transparent background, like the game's own pictures.
        /// Other images (a banner with the mod's name, a screenshot of a scene) end up cropped in the menu's frame, so the
        /// picture is drawn from the outfit instead.</summary>
        internal static bool FitsMenu(string img)
        {
            if (img == null || !File.Exists(img)) return false;
            lock (FitsCache)
                if (FitsCache.TryGetValue(img, out var known)) return known;
            bool fits = false;
            try
            {
                using (var bmp = new System.Drawing.Bitmap(img))
                    if (System.Drawing.Image.IsAlphaPixelFormat(bmp.PixelFormat))
                        for (int y = 0; y < bmp.Height && !fits; y += Math.Max(1, bmp.Height / 64))
                            for (int x = 0; x < bmp.Width && !fits; x += Math.Max(1, bmp.Width / 64))
                                if (bmp.GetPixel(x, y).A < 250) fits = true;
            }
            catch { fits = false; }
            lock (FitsCache) FitsCache[img] = fits;
            return fits;
        }

        /// <summary>The image of an option for the costume menu: its screenshot (or the mod's) when it is made for the menu;
        /// otherwise null, so the picture drawn from the outfit is used (or still the screenshot, when nothing was drawn).</summary>
        internal static string MenuShot(Plan plan, PlanOption opt)
        {
            string main = MainOption(plan)?.Screenshot;
            if (FitsMenu(opt.Screenshot)) return opt.Screenshot;
            if (FitsMenu(main)) return main;
            bool drawn = plan.Options.Any(o => o.Outfits.Any(x => x.Drawn != null && File.Exists(x.Drawn)));
            return drawn ? null : opt.Screenshot ?? main;
        }

        /// <summary>The mod's own image for an option (when the user picks it, even if it isn't made for the menu).</summary>
        internal static string ModPicture(Plan plan, PlanOption opt) => MenuShot(plan, opt) ?? opt.Screenshot ?? MainOption(plan)?.Screenshot;

        /// <summary>Option that represents the mod: main (no addonfor) with body and screenshot, then
        /// main with screenshot, then any with body and screenshot, then the first.</summary>
        internal static PlanOption MainOption(Plan plan)
        {
            bool HasBody(PlanOption o) => o.Outfits.Any(x => x.Part == "body");
            return plan.Options.FirstOrDefault(o => !o.IsAddon && HasBody(o) && o.Screenshot != null)
                ?? plan.Options.FirstOrDefault(o => !o.IsAddon && o.Screenshot != null)
                ?? plan.Options.FirstOrDefault(o => HasBody(o) && o.Screenshot != null)
                ?? plan.Options.FirstOrDefault(o => o.Screenshot != null)
                ?? plan.Options.FirstOrDefault();
        }
    }
}
