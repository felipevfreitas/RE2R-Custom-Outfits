// Core.cs - converter core.
// Analyze(input): opens the mod (.zip/.rar/.7z or folder), finds its options (folders with natives/, each with
//   its own modinfo.ini), runs a dry conversion and returns the plan with suggested names.
// Build(plan, outZip): converts each option with the chosen names, writes modinfo.ini and creates the .zip
//   ready for Fluffy Mod Manager (one folder with modinfo.ini + natives/ + reframework/).
using System;
using System.Collections.Generic;

namespace CustomOutfits
{
    public static class Core
    {
        public static readonly Dictionary<string, string> CharNames = PlanOptions.CharNames;
        public static readonly Dictionary<string, string> PartNames = PlanOptions.PartNames;
        public static readonly Dictionary<string, string> GameNames = ConverterGames.GameNames;

        public static bool IsGameDir(string d, string game = "re2") => ConverterGames.IsGameDir(d, game);
        public static string GameOfMod(string modRoot) => ConverterGames.GameOfMod(modRoot);
        public static bool ModHasGame(string modRoot, string game) => ConverterGames.ModHasGame(modRoot, game);
        public static string DetectGameDir(string game = "re2") => ConverterGames.DetectGameDir(game);

        // ------------------------------------------------------------------ utilities
        public static void SweepOldTemp() => TempFolders.SweepOld();

        public static string CleanName(string s) => ModNames.CleanName(s);
        public static string AddonName(string name, string forName) => ModNames.AddonName(name, forName);
        public static Plan Analyze(string input, string re2Dir) => ModAnalyzer.Analyze(input, re2Dir);
        public static Plan Analyze(string input, Func<string, string> gameDirOf) => ModAnalyzer.Analyze(input, gameDirOf);
        public static Plan Analyze(string input, string onlyGame, string gameDir, bool drawLater = false, IList<string> addons = null, string reuseExtracted = null) =>
            ModAnalyzer.Analyze(input, onlyGame, gameDir, drawLater, addons, reuseExtracted);

        public static bool NeedsDrawnPictures(Plan plan) => OutfitPictures.NeedsDrawnPictures(plan);
        public static void DrawMissingPictures(Plan plan) => OutfitPictures.DrawMissingPictures(plan);
        public static void Redraw(Plan plan, int pose) => OutfitPictures.Redraw(plan, pose);
        public static string PosePreview(Plan plan, int pose) => OutfitPictures.PosePreview(plan, pose);
        public static int PoseCount(Plan plan) => OutfitPictures.PoseCount(plan);
        public static string DrawVariant(Plan plan, PlanVariant pv, int pose) => OutfitPictures.DrawVariant(plan, pv, pose);
        public static bool FitsMenu(string img) => OutfitPictures.FitsMenu(img);
        public static string MenuShot(Plan plan, PlanOption opt) => OutfitPictures.MenuShot(plan, opt);
        public static string ModPicture(Plan plan, PlanOption opt) => OutfitPictures.ModPicture(plan, opt);
        public static PlanOption MainOption(Plan plan) => OutfitPictures.MainOption(plan);

        // ------------------------------------------------------------------ build
        public static readonly Dictionary<string, int[]> Re3Menu = PlanOptions.Re3Menu;
        public static string GroupDefault(Plan plan) => ModNames.GroupDefault(plan);
        public static string DlcSwapWarning(List<(string Option, string Part, string Label, List<string> Textures)> swaps) => PlanOptions.DlcSwapWarning(swaps);

        /// <summary>Builds the package from the selected options in a conversion plan.</summary>
        public static BuildResult Build(Plan plan, string outZip, bool overwrite) => PlanBuilder.Build(plan, outZip, overwrite);

        public static string FluffyCategory(Plan plan, PlanOption main) => PackageWriter.FluffyCategory(plan, main);

        public static void CarryOver(Plan from, Plan to) => PlanOptions.CarryOver(from, to);
        public static void Cleanup(Plan plan) => ModAnalyzer.Cleanup(plan);
    }
}
