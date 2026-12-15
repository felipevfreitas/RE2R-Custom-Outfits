// Game discovery, archive classification and dispatch to the game converters.
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text.RegularExpressions;
using Microsoft.Win32;
using SharpCompress.Archives;

namespace CustomOutfits
{
    internal static class ConverterGames
    {
        // ------------------------------------------------------------------ game folder
        // games: "re2" (Resident Evil 2 Remake), "re3" (Resident Evil 3 Remake), "re4" (Resident Evil 4, 2023; Lib/Re4.cs)
        // (re9: shown on the game picker, not supported yet)
        internal static readonly Dictionary<string, string> GameNames = new Dictionary<string, string>
        {
            ["re2"] = "Resident Evil 2", ["re3"] = "Resident Evil 3", ["re4"] = "Resident Evil 4", ["re9"] = "Resident Evil Requiem",
        };
        private static readonly Dictionary<string, string> GameFolders = new Dictionary<string, string>
        {
            ["re2"] = "RESIDENT EVIL 2  BIOHAZARD RE2", ["re3"] = "RE3", ["re4"] = "RESIDENT EVIL 4  BIOHAZARD RE4",
        };

        internal static bool IsGameDir(string d, string game = "re2") =>
            !string.IsNullOrEmpty(d) && File.Exists(Path.Combine(d, game + ".exe")) && File.Exists(Path.Combine(d, "re_chunk_000.pak"));

        /// <summary>Which game a mod is for: RE3 keeps its characters under natives/*/escape/, RE4 everything under
        /// natives/stm/_chainsaw/; anything else is taken as RE2.</summary>
        internal static string GameOfMod(string modRoot)
        {
            if (Re3.IsRe3Mod(modRoot)) return "re3";
            if (Re4.IsRe4Mod(modRoot)) return "re4";
            return "re2";
        }

        /// <summary>Whether a mod folder has files for this game (one folder can hold files for two games).</summary>
        internal static bool ModHasGame(string modRoot, string game)
        {
            switch (game)
            {
                case "re3": return Re3.IsRe3Mod(modRoot);
                case "re4": return Re4.IsRe4Mod(modRoot);
                case "re2":
                    // RE2 keeps its characters in sectionroot/character/player/ (costume prefabs in objectroot/prefab/character/),
                    // under natives/x64 or natives/stm (RE3 has some sectionroot/ files too, but not its characters)
                    return new[] { "x64", "stm" }.Any(pl => Directory.Exists(Path.Combine(modRoot, "natives", pl, "sectionroot", "character", "player"))
                        || Directory.Exists(Path.Combine(modRoot, "natives", pl, "objectroot", "prefab", "character")));
                default: return GameOfMod(modRoot) == game;
            }
        }

        /// <summary>Default Steam path or any Steam library (libraryfolders.vdf).</summary>
        internal static string DetectGameDir(string game = "re2")
        {
            var libs = new List<string> { @"C:\Program Files (x86)\Steam" };
            try
            {
                using (var k = Registry.CurrentUser.OpenSubKey(@"Software\Valve\Steam"))
                    if (k?.GetValue("SteamPath") is string sp && sp.Length > 0) libs.Insert(0, sp.Replace('/', '\\'));
            }
            catch { /* Steam not in the registry */ }
            foreach (var steam in libs.ToList())
            {
                string vdf = Path.Combine(steam, "steamapps", "libraryfolders.vdf");
                if (!File.Exists(vdf)) continue;
                foreach (Match m in Regex.Matches(File.ReadAllText(vdf), "\"path\"\\s+\"([^\"]+)\""))
                    libs.Add(m.Groups[1].Value.Replace(@"\\", @"\"));
            }
            foreach (var lib in libs)
            {
                string d = Path.Combine(lib, "steamapps", "common", GameFolders[game]);
                if (IsGameDir(d, game)) return d;
            }
            return null;
        }

        // The legacy Analyze overload only auto-selects between RE2 and RE3.
        internal static string DetectPackGame(IEnumerable<string> roots) => roots.Any(r => GameOfMod(r) == "re3") ? "re3" : "re2";

        // ------------------------------------------------------------------ game of an archive, without extracting it
        // natives/<platform>/<what> -> game (the same folders ModHasGame looks for)
        private static readonly Regex NativesPath = new Regex(@"(^|/)natives/(x64|stm)/(.+)$", RegexOptions.IgnoreCase);

        private static string GameOfPath(string key)
        {
            var m = NativesPath.Match(key.Replace('\\', '/'));
            if (!m.Success) return null;
            string rest = m.Groups[3].Value.ToLowerInvariant();
            if (rest.StartsWith("escape/character/player/")) return "re3";
            if (rest.StartsWith("_chainsaw/") || rest.StartsWith("_mercenaries/")) return "re4";
            if (rest.StartsWith("sectionroot/character/player/") || rest.StartsWith("objectroot/prefab/character/")) return "re2";
            if (rest.StartsWith("custom_outfits/") || rest.StartsWith("streaming/custom_outfits/")) return "wardrobe";
            return "";
        }

        internal const string AlreadyConverted = "Already converted: this is a Wardrobe package. Install it in Fluffy Mod Manager as it is.";

        internal static bool IsConvertedRoot(string root) =>
            new[] { "x64", "stm" }.Any(pl => Directory.Exists(Path.Combine(root, "natives", pl, "custom_outfits")));

        /// <summary>Refuses an archive with no files for this game, reading only its list of files.</summary>
        internal static void CheckArchiveGame(string file, string onlyGame)
        {
            var games = new HashSet<string>();
            bool natives = false;
            try
            {
                using (var archive = ArchiveFactory.OpenArchive(file, null))
                    foreach (var e in archive.Entries)
                    {
                        if (e.IsDirectory || string.IsNullOrEmpty(e.Key)) continue;
                        string g = GameOfPath(e.Key);
                        if (g == null) continue;
                        natives = true;
                        if (g == onlyGame) return; // found one: the mod is for this game
                        if (g.Length > 0) games.Add(g);
                    }
            }
            catch (Exception e) { throw new IOException("Could not open the archive: " + e.Message); }
            if (!natives) throw new IOException("No mod found: there is no 'natives' folder inside.");
            if (games.Remove("wardrobe") && games.Count == 0) throw new IOException(AlreadyConverted);
            if (games.Count == 0) throw new IOException("No character outfit found in this mod (only other files).");
            throw new IOException($"Not a {GameNames[onlyGame]} mod (it is for {string.Join(" / ", games.Select(g => GameNames.TryGetValue(g, out var n) ? n : g))}). Choose that game on the first screen to convert it.");
        }

        internal static ConvertReport ConvertOption(string game, string root, string outRoot, string slug, string name, ConvertOptions o) =>
            game == "re3" ? Re3.Convert(root, outRoot, slug, name, o) : game == "re4" ? Re4.Convert(root, outRoot, slug, name, o)
            : Converter.Convert(root, outRoot, slug, name, o);
    }
}
