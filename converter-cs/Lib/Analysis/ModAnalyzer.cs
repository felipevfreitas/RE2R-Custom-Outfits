using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;

namespace CustomOutfits
{
    internal static class ModAnalyzer
    {
        // ------------------------------------------------------------------ analyze
        /// <summary>re2Dir: the RE2 folder; the RE3 folder is detected through Steam.</summary>
        internal static Plan Analyze(string input, string re2Dir) => Analyze(input, g => g == "re2" ? re2Dir : ConverterGames.DetectGameDir(g));

        /// <summary>gameDirOf("re2"/"re3") gives the game folder (null when unknown).</summary>
        internal static Plan Analyze(string input, Func<string, string> gameDirOf) => Analyze(input, gameDirOf, null, false, null, null);

        /// <summary>Only the parts of the mod for onlyGame (the game picked in the window): a mod of another game is refused,
        /// and the folders of a pack that are for another game are left out (with a warning).</summary>
        /// drawLater: the pictures of a mod without one are not drawn here (the window shows the mod at once and calls DrawMissingPictures).
        /// addons: archives/folders the user gave this mod as add-ons; reuseExtracted: the mod already extracted (read again with add-ons).
        internal static Plan Analyze(string input, string onlyGame, string gameDir, bool drawLater = false, IList<string> addons = null, string reuseExtracted = null) =>
            Analyze(input, g => g == onlyGame ? gameDir : null, onlyGame, drawLater, addons, reuseExtracted);

        private static Plan Analyze(string input, Func<string, string> gameDirOf, string onlyGame, bool drawLater, IList<string> addons, string reuseExtracted)
        {
            // (CO_TIMING: how long each step took, as a warning of the mod)
            var clock = System.Diagnostics.Stopwatch.StartNew();
            var steps = new List<string>();
            void Step(string what) { steps.Add(what + " " + clock.ElapsedMilliseconds + " ms"); clock.Restart(); }
            if (!File.Exists(input) && !Directory.Exists(input)) throw new IOException("File or folder not found: " + input);
            bool isArchive = File.Exists(input);
            if (isArchive && !ModArchive.IsSupported(input)) throw new IOException("Unsupported file. Use .zip, .rar, .7z or a folder.");
            // the game first: from the archive's list of files (no extraction, a fraction of a second), so a mod of another game
            // is refused before the slow part (extracting can take a minute for big mods)
            if (isArchive && onlyGame != null && reuseExtracted == null) ConverterGames.CheckArchiveGame(input, onlyGame);
            string workDir = input, extracted = null;
            if (isArchive && reuseExtracted != null && Directory.Exists(reuseExtracted)) workDir = extracted = reuseExtracted; // (read again: no new extraction)
            else if (isArchive)
            {
                extracted = TempFolders.Create("extract");
                try { Step("check"); ModArchive.Extract(input, extracted); Step("extract"); }
                catch (Exception e) { TempFolders.TryDelete(extracted); throw new IOException("Could not open the archive: " + e.Message); }
                workDir = extracted;
            }
            var roots = new List<string>();
            FindModRoots(workDir, 0, roots);
            if (roots.Count == 0) { TempFolders.TryDelete(extracted); throw new IOException("No mod found: there is no 'natives' folder inside."); }
            string game;
            var otherGames = new List<string>();
            if (onlyGame != null)
            {
                var gameOf = roots.ToDictionary(r => r, ConverterGames.GameOfMod);
                var mine = roots.Where(r => ConverterGames.ModHasGame(r, onlyGame)).ToList();
                foreach (var r in mine) gameOf[r] = onlyGame;
                if (mine.Count == 0)
                {
                    TempFolders.TryDelete(extracted);
                    var found = gameOf.Values.Distinct().Where(g => g != onlyGame).Select(g => ConverterGames.GameNames.TryGetValue(g, out var gn) ? gn : g).ToList();
                    if (found.Count == 0 && roots.Any(ConverterGames.IsConvertedRoot)) throw new IOException(ConverterGames.AlreadyConverted);
                    if (found.Count == 0) throw new IOException("No character outfit found in this mod (only other files).");
                    throw new IOException($"Not a {ConverterGames.GameNames[onlyGame]} mod (it is for {string.Join(" / ", found)}). Choose that game on the first screen to convert it.");
                }
                // a pack with folders for other games: those are left out
                foreach (var r in roots.Where(r => gameOf[r] != onlyGame))
                    otherGames.Add($"{Path.GetFileName(r)} ({(ConverterGames.GameNames.TryGetValue(gameOf[r], out var gn) ? gn : gameOf[r])})");
                roots = mine;
                game = onlyGame;
            }
            else game = ConverterGames.DetectPackGame(roots);
            string gameDir = gameDirOf(game);
            if (!ConverterGames.IsGameDir(gameDir, game))
            {
                TempFolders.TryDelete(extracted);
                throw new GameFolderMissingException(game, $"This is a {ConverterGames.GameNames[game]} mod, but the game folder was not found. Choose the {ConverterGames.GameNames[game]} folder (the one with {game}.exe).");
            }

            string baseName = ModNames.CleanName(Path.GetFileName(input.TrimEnd('\\', '/')));
            var plan = new Plan
            {
                Input = input, IsArchive = isArchive, Extracted = extracted, Game = game, GameDir = gameDir, BaseName = baseName,
                PackageName = baseName + " (Wardrobe)",
            };
            // add-ons the user gave this mod (converter window: a separate archive, e.g. the colours of a skin): their folders join
            // the mod's as add-on options of it, whatever their modinfo "addonfor=" says (the user picked the mod)
            var baseRoots = roots.ToList();
            var forcedAddon = new HashSet<string>();
            foreach (var a in addons ?? new List<string>())
            {
                string aName = Path.GetFileName(a.TrimEnd('\\', '/'));
                try
                {
                    bool aArchive = File.Exists(a);
                    if (aArchive && !ModArchive.IsSupported(a)) throw new IOException("unsupported file (use .zip, .rar, .7z or a folder)");
                    if (aArchive) ConverterGames.CheckArchiveGame(a, game);
                    string aDir = a;
                    if (aArchive)
                    {
                        aDir = TempFolders.Create("addon");
                        plan.AddonDirs.Add(aDir);
                        ModArchive.Extract(a, aDir);
                    }
                    var aRoots = new List<string>();
                    FindModRoots(aDir, 0, aRoots);
                    aRoots = aRoots.Where(r => ConverterGames.ModHasGame(r, game)).ToList();
                    if (aRoots.Count == 0) throw new IOException("no " + ConverterGames.GameNames[game] + " files in it");
                    foreach (var r in aRoots) { roots.Add(r); forcedAddon.Add(r); }
                    plan.Addons.Add(new PlanAddon { Input = a, Name = ModNames.CleanName(aName), Roots = aRoots });
                }
                catch (Exception e)
                {
                    plan.Addons.Add(new PlanAddon { Input = a, Name = ModNames.CleanName(aName), Error = e.Message });
                    plan.Warnings.Add("Add-on " + ModNames.CleanName(aName) + ": " + e.Message);
                }
            }
            // DX11 (non-RT) or DX12 (RT): from the versions of its files (the window compares it with the installed game)
            plan.ModBuild = GameBuilds.OfFiles(roots.SelectMany(r => Directory.Exists(Path.Combine(r, "natives"))
                ? Directory.EnumerateFiles(Path.Combine(r, "natives"), "*", SearchOption.AllDirectories) : Enumerable.Empty<string>()));
            if (otherGames.Count > 0)
                plan.Warnings.Add($"Left out (not for {ConverterGames.GameNames[game]}): " + string.Join(", ", otherGames) + ".");
            var (reports, dlcSwaps) = PlanOptions.Populate(plan, roots, baseRoots, forcedAddon);
            Step("analyze");
            if (dlcSwaps.Count > 0) plan.Warnings.Add(PlanOptions.DlcSwapWarning(dlcSwaps));
            OutfitPictures.Prepare(plan, roots, reports);
            if (!drawLater) { OutfitPictures.DrawMissingPictures(plan); Step("draw"); }
            if (Environment.GetEnvironmentVariable("CO_TIMING") != null) plan.Warnings.Add("timing: " + string.Join(", ", steps));
            if (plan.Options.Count == 0)
            {
                TempFolders.TryDelete(extracted);
                throw new IOException("This mod has no character outfits that can be converted.\n" + string.Join("\n", plan.Warnings));
            }
            return plan;
        }

        // folders that contain natives/ (mod options); skips the ones inside another option
        private static void FindModRoots(string dir, int depth, List<string> output)
        {
            if (depth > 5) return;
            var subdirs = Directory.GetDirectories(dir).OrderBy(d => d, StringComparer.OrdinalIgnoreCase).ToList();
            if (subdirs.Any(d => Path.GetFileName(d).Equals("natives", StringComparison.OrdinalIgnoreCase))) { output.Add(dir); return; }
            foreach (var d in subdirs) FindModRoots(d, depth + 1, output);
        }

        internal static void Cleanup(Plan plan)
        {
            if (plan?.Extracted != null && plan.Extracted.Contains("CustomOutfitsConverter")) TempFolders.TryDelete(plan.Extracted);
            if (plan?.DrawDir != null && plan.DrawDir.Contains("CustomOutfitsConverter")) TempFolders.TryDelete(plan.DrawDir);
            foreach (var d in plan?.AddonDirs ?? new List<string>()) if (d.Contains("CustomOutfitsConverter")) TempFolders.TryDelete(d);
        }
    }
}
