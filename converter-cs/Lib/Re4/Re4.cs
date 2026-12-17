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
        internal static string RootOf(string virt) => Roots.Keys.FirstOrDefault(r => virt.StartsWith(r));
        internal static bool InChar(string virt) => RootOf(virt) != null;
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

        // the game's spelling of a character path (the mod may have it in lowercase): "_Chainsaw/Character/ch/cha1/cha100/00/x"
        internal static string GamePath(string virt) { string r = RootOf(virt); return Roots[r] + virt.Substring(r.Length); }

        internal static (HashSet<string> SharedBases, HashSet<string> SlotBinders) FindSharedBases(List<string> roots, Dictionary<string, string> baseOf)
        {
            var sharedBases = new HashSet<string>();
            var slotBinders = new HashSet<string>();
            foreach (var b in roots.Where(r => baseOf[r] == null && baseOf.Values.Contains(r)))
            {
                var bVirt = ModFiles.IndexNatives(b, "stm");
                if (Re4OutfitParts.Find(bVirt, new List<string>()).Count > 0 || Re4CostumeTables.PrefabParts(b, bVirt, bVirt.ContainsKey).Count > 0)
                    continue;
                var binders = new List<string>();
                foreach (var c in roots.Where(r => baseOf[r] == b))
                {
                    var cVirt = ModFiles.IndexNatives(c, "stm");
                    var cPrefabs = Re4CostumeTables.PrefabParts(c, cVirt, x => cVirt.ContainsKey(x) || bVirt.ContainsKey(x));
                    if (cPrefabs.Values.Any(pp => bVirt.ContainsKey(pp.Mesh))) binders.Add(c);
                }
                if (binders.Count > 0)
                {
                    sharedBases.Add(b);
                    foreach (var c in binders) slotBinders.Add(c);
                }
            }
            return (sharedBases, slotBinders);
        }

        public static ConvertReport Convert(string modRoot, string outRoot, string slug, string displayName, ConvertOptions opts)
        {
            bool dry = opts.DryRun;
            var report = new ConvertReport();
            var byVirt = ModFiles.IndexNatives(modRoot, "stm");
            var parts = Re4OutfitParts.Find(byVirt, report.Warnings);
            // add-on: the option it is for, converted into the same package (custom_outfits/<BaseSlug>/...); the parts the add-on
            // doesn't bring are that option's, and a part where it brings only the mesh wears that option's mdf2
            bool isAddon = opts.HasBase && !opts.Standalone;
            var baseVirt = opts.HasBase ? ModFiles.IndexNatives(opts.BaseRoot, "stm") : new Dictionary<string, List<NativeFile>>();
            var baseParts = isAddon ? Re4OutfitParts.Find(baseVirt, new List<string>()) : new Dictionary<string, List<Re4OutfitParts.Part>>();
            var resources = new Re4Resources(modRoot, outRoot, slug, opts, report, byVirt, baseVirt);
            var costumeTables = new Re4CostumeTables(modRoot, byVirt, slug, opts.HasBase ? opts.BaseRoot : null, baseVirt, isAddon, opts.SharedBase, opts.OtherRoots);
            foreach (var l in parts.Values)
                l.RemoveAll(x => costumeTables.SuppressMesh(x.Key, x.Root + x.Key + ".mesh"));
            var outfitParts = new Re4OutfitParts(byVirt, baseVirt, resources, costumeTables, report, slug, opts.BaseSlug, isAddon, opts.SharedBase);
            if (parts.Count == 0 && !isAddon && byVirt.Keys.Any(k => InChar(k) && k.EndsWith(".tex")))
                report.Warnings.Add("The mod only replaces textures: this kind of mod is not supported yet in Resident Evil 4.");

            string jsonDir = OutfitManifest.DirectoryPath(outRoot);
            var redirectChars = costumeTables.SlotsByCharacter();
            var chars = parts.Keys.Union(baseParts.Keys).Union(costumeTables.FileParts.Keys).Union(costumeTables.ModFileParts.Keys).Union(redirectChars.Keys).OrderBy(c => c).ToList();
            foreach (var ch in chars)
            {
                if (opts.Disabled.Contains(ch + "|body")) continue;
                var mine = parts.TryGetValue(ch, out var pl) ? pl : new List<Re4OutfitParts.Part>();
                var theirs = baseParts.TryGetValue(ch, out var bl) ? bl : new List<Re4OutfitParts.Part>();
                redirectChars.TryGetValue(ch, out var slots);
                var assembled = outfitParts.Build(ch, mine, theirs, slots);
                if (assembled == null) continue;
                var (entry, outfit) = Re4OutfitManifest.Create(ch, slug, displayName, assembled, opts, isAddon, costumeTables, resources);
                OutfitManifest.Publish(jsonDir, entry, outfit, report, dry, createDirectory: true);
            }
            outfitParts.WarnUnusedPhysics();
            return report;
        }
    }
}
