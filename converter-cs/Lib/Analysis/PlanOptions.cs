using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
using System.Text.RegularExpressions;

namespace CustomOutfits
{
    internal static class PlanOptions
    {
        internal static readonly Dictionary<string, string> CharNames = new Dictionary<string, string>
        {
            ["jill"] = "Jill", ["carlos"] = "Carlos",
            ["claire"] = "Claire", ["leon"] = "Leon", ["ada"] = "Ada", ["sherry"] = "Sherry", ["hunk"] = "Hunk", ["tofu"] = "Tofu",
            ["ashley"] = "Ashley", ["luis"] = "Luis", // RE4
            ["kendo"] = "Robert Kendo", ["katherine"] = "Katherine (Runaway)", ["ghost"] = "Forgotten Soldier",
        };
        internal static readonly Dictionary<string, string> PartNames = new Dictionary<string, string>
        {
            ["body"] = "Body", ["face"] = "Face", ["hair"] = "Hair",
        };
        private static Dictionary<string, string> ReadModinfo(string dir)
        {
            var info = new Dictionary<string, string>();
            string f = Path.Combine(dir, "modinfo.ini");
            if (!File.Exists(f)) return info;
            foreach (var line in File.ReadAllLines(f))
            {
                var m = Regex.Match(line, @"^\s*([^=;#]+?)\s*=\s*(.*?)\s*$");
                if (m.Success) info[m.Groups[1].Value.ToLowerInvariant()] = m.Groups[2].Value;
            }
            return info;
        }

        internal static (List<KeyValuePair<PlanOption, ConvertReport>> Reports,
            List<(string Option, string Part, string Label, List<string> Textures)> DlcSwaps) Populate(
            Plan plan, List<string> roots, List<string> baseRoots, HashSet<string> forcedAddon)
        {
            string game = plan.Game, gameDir = plan.GameDir, input = plan.Input, baseName = plan.BaseName;
            var usedSlugs = new HashSet<string>();
            var reports = new List<KeyValuePair<PlanOption, ConvertReport>>();
            var dlcSwaps = new List<(string Option, string Part, string Label, List<string> Textures)>();
            // name and slug of every option first: an add-on needs the slug of the option it is for
            var metaOf = new Dictionary<string, (Dictionary<string, string> Info, string Name, string Slug)>();
            foreach (var root in roots)
            {
                var info = ReadModinfo(root);
                // (the mod's own folders decide: an add-on given in the window doesn't rename the mod's single option)
                bool single = baseRoots.Count == 1 && baseRoots[0] == root;
                var addonOf = plan.Addons.FirstOrDefault(x => x.Roots != null && x.Roots.Contains(root));
                string optName = ModNames.CleanName(info.TryGetValue("name", out var mn) && mn.Length > 0 ? mn
                    : single ? baseName : addonOf != null && addonOf.Roots.Count == 1 ? addonOf.Name : Path.GetFileName(root));
                string slugBase = ModNames.OptionSlugBase(single ? baseName : optName);
                if (game == "re3" && slugBase.Length > 24) slugBase = slugBase.Substring(0, 24).TrimEnd('_'); // RE3 paths are deeper
                string slug = slugBase + "_" + ModNames.ShortHash(Path.GetFileName(input.TrimEnd('\\', '/')) + "|" + optName);
                while (usedSlugs.Contains(slug)) slug += "_2";
                usedSlugs.Add(slug);
                // (an add-on: its name without "Patch" and "for <the mod>", which the add-on list already says)
                if (info.TryGetValue("addonfor", out var forName)) optName = ModNames.AddonName(optName, forName);
                metaOf[root] = (info, optName, slug);
            }
            var baseOf = new Dictionary<string, string>();
            foreach (var root in roots)
            {
                var info = metaOf[root].Info;
                // add-on: the option named by "addonfor=" (when it is in this mod)
                string baseRoot = null;
                if (info.TryGetValue("addonfor", out var addonFor))
                {
                    var b = roots.Where(r => r != root && string.Equals(metaOf[r].Info.TryGetValue("name", out var bn) ? bn.Trim() : "", addonFor.Trim(), StringComparison.OrdinalIgnoreCase)).ToList();
                    if (b.Count > 0) baseRoot = b[0];
                }
                // an add-on the user gave this mod: for the mod's main folder when its "addonfor=" names none of the mod's
                if (forcedAddon.Contains(root) && baseRoot == null)
                    baseRoot = baseRoots.FirstOrDefault(r => !metaOf[r].Info.ContainsKey("addonfor")) ?? baseRoots.FirstOrDefault();
                baseOf[root] = baseRoot;
            }
            var (sharedBases, slotBinders) = game == "re4" ? Re4.FindSharedBases(roots, baseOf) : (new HashSet<string>(), new HashSet<string>());
            string ScreenshotOf(string r) => metaOf[r].Info.TryGetValue("screenshot", out var sc) && sc.Length > 0 && File.Exists(Path.Combine(r, sc)) ? Path.Combine(r, sc) : null;
            foreach (var root in roots)
            {
                if (sharedBases.Contains(root)) continue;
                var (info, optName, slug) = metaOf[root];
                string baseRoot = baseOf[root];
                string baseSlug = baseRoot != null ? metaOf[baseRoot].Slug : null;
                bool sharedBase = baseRoot != null && sharedBases.Contains(baseRoot);
                bool standalone = slotBinders.Contains(root);
                ConvertReport rep;
                try { rep = ConverterGames.ConvertOption(game, root, null, slug, optName, new ConvertOptions { DryRun = true, GameDir = gameDir, BaseRoot = baseRoot, BaseSlug = baseSlug, SharedBase = sharedBase, Standalone = standalone, OtherRoots = roots.Where(r => r != root).ToList() }); }
                catch (Exception e) { plan.Warnings.Add(optName + ": " + e.Message); continue; }
                string shot = ScreenshotOf(root) ?? (standalone && baseRoot != null ? ScreenshotOf(baseRoot) : null);
                string author = info.TryGetValue("author", out var au) ? au : "";
                string version = info.TryGetValue("version", out var ve) ? ve : "";
                if (standalone && baseRoot != null)
                {
                    if (string.IsNullOrEmpty(author) && metaOf[baseRoot].Info.TryGetValue("author", out var bau)) author = bau;
                    if (string.IsNullOrEmpty(version) && metaOf[baseRoot].Info.TryGetValue("version", out var bve)) version = bve;
                }
                var opt = new PlanOption
                {
                    Root = root, Name = optName, Slug = slug, Screenshot = shot,
                    Author = author,
                    Version = version,
                    IsAddon = !standalone && (info.ContainsKey("addonfor") || forcedAddon.Contains(root)), SharedBase = sharedBase, BaseRoot = baseRoot, BaseSlug = baseSlug,
                    AddonInput = plan.Addons.FirstOrDefault(x => x.Roots != null && x.Roots.Contains(root))?.Input,
                    Warnings = rep.Warnings,
                };
                foreach (var o in rep.Outfits)
                {
                    var po = new PlanOutfit
                    {
                        Character = o.Character, CharacterName = CharNames.TryGetValue(o.Character, out var cn) ? cn : o.Character,
                        Part = o.Part, PartName = PartNames.TryGetValue(o.Part, out var pn) ? pn : o.Part,
                        Name = ModNames.OutfitName(optName, o.Part),
                        Variants = o.VariantLabels,
                        // body: the outfits of a pack; face/hair: the versions a pack brings for different costumes (Noir hair, Elza Walker hair)
                        Pickable = PickableOf(o),
                        // RE2: on for big packs (a small one follows the story); RE3 has no story families, so any pack gets one entry per outfit
                        EachEntry = o.Part == "body" && PickableOf(o).Count > (Re3Menu.ContainsKey(o.Group ?? "") ? 1 : 4),
                        Also = o.Also.Select(c => CharNames.TryGetValue(c, out var an) ? an : c).ToList(),
                    };
                    foreach (var pv in po.Pickable) { pv.Owner = po; pv.Root = root; }
                    opt.Outfits.Add(po);
                }
                if (opt.Outfits.Count == 0) plan.Warnings.Add(optName + ": no character outfit found (only other files), skipped.");
                else { plan.Options.Add(opt); reports.Add(new KeyValuePair<PlanOption, ConvertReport>(opt, rep)); }
                foreach (var w in rep.Warnings) plan.Warnings.Add(optName + ": " + w);
                foreach (var d in rep.DlcSwaps) dlcSwaps.Add((optName, d.Part, d.Label, d.Textures));
            }
            return (reports, dlcSwaps);
        }

        // labels of the story stages of a face/hair (dirt): not a look of its own, never an option to pick
        private static readonly Regex StageLabel = new Regex(@"^(clean|dirty|dirtier|very dirty|all stages|stage \d+)$", RegexOptions.IgnoreCase);

        /// <summary>Body: the outfits a game costume points to. Face/hair: its looks for different costumes (the Noir hair and the
        /// Elza Walker hair of a pack), when there are 2 or more; story stages (clean/dirty) are not options.</summary>
        // a costume the game's costume menu lists: an extra (outside the families), or a clean stage of a family
        private static bool InGameMenu(string group, int costume)
        {
            // RE3 (outfits grouped by menu character): Jill's menu has Default, S.T.A.R.S., Classic; Carlos's Default, Classic
            if (Re3Menu.TryGetValue(group ?? "", out var re3)) return Array.IndexOf(re3, costume) >= 0;
            var st = Costumes.StageOf(group ?? "", costume);
            if (st == null) return true;
            if (!Costumes.Stages.TryGetValue(group, out var byFam) || !byFam.TryGetValue(st.Item1, out var stages) || st.Item2 >= stages.Length) return true;
            return stages[st.Item2].Dirt == 0;
        }

        internal static readonly Dictionary<string, int[]> Re3Menu = new Dictionary<string, int[]>
        {
            ["jill"] = new[] { 0, 3, 5 }, ["carlos"] = new[] { 0, 1 },
        };

        private static List<PlanVariant> PickableOf(OutfitInfo o)
        {
            if (o.Variants == null) return new List<PlanVariant>();
            // only what the game's costume menu offers: the dirty / injured stages (Claire 1, 2, 4; Jill 2) come with the campaign,
            // and the variants of Jill's other models in RE3 (key "...@jill_infected") go along with her own
            var direct = o.Variants.Where(v => v.Direct != null && v.Direct.Count > 0 && !(v.Key ?? "").Contains("@")
                && v.Direct.Any(c => InGameMenu(o.Group, c))).ToList();
            if (o.Part != "body")
            {
                direct = direct.Where(v => !StageLabel.IsMatch(v.Label ?? "")).ToList();
                if (direct.Count < 2) return new List<PlanVariant>();
            }
            return direct.Select(v => new PlanVariant { Key = v.Key, Slot = v.Label, Name = "", Costumes = v.Direct.ToList() }).ToList();
        }

        /// <summary>One warning for every outfit of the mod whose DLC-only textures were swapped for neutral ones (it repeated, the
        /// same, once per colour add-on).</summary>
        internal static string DlcSwapWarning(List<(string Option, string Part, string Label, List<string> Textures)> swaps)
        {
            var sb = new StringBuilder();
            sb.Append("Some textures come from a DLC costume that isn't installed in your game, so they were replaced with neutral ones: these outfits work, only that small detail won't show. If you install that DLC later, convert the mod again to get them.");
            foreach (var g in swaps.GroupBy(s => s.Option))
                sb.Append("\n   – ").Append(g.Key).Append(": ").Append(string.Join(", ", g.Select(s => s.Part + " (" + s.Label + ")").Distinct()));
            sb.Append("\n   Textures replaced: ").Append(string.Join(", ", swaps.SelectMany(s => s.Textures).Distinct(StringComparer.OrdinalIgnoreCase)));
            return sb.ToString();
        }

        /// <summary>A mod read again (add-ons given or removed in the window): what the user had set on it stays, by option name,
        /// part and version key (names, pictures, one entry per outfit, parts and versions switched off).</summary>
        internal static void CarryOver(Plan from, Plan to)
        {
            to.PackageName = from.PackageName;
            to.CustomPicture = from.CustomPicture;
            to.PictureChoice = from.PictureChoice;
            to.Pose = from.Pose;
            foreach (var kv in from.GroupNames) to.GroupNames[kv.Key] = kv.Value;
            foreach (var opt in to.Options)
            {
                var old = from.Options.FirstOrDefault(o => o.Name == opt.Name);
                if (old == null) continue;
                foreach (var o in opt.Outfits)
                {
                    var oo = old.Outfits.FirstOrDefault(x => x.Character == o.Character && x.Part == o.Part);
                    if (oo == null) continue;
                    o.Name = oo.Name; o.EachEntry = oo.EachEntry; o.Disabled = oo.Disabled;
                    foreach (var pv in o.Pickable)
                    {
                        var op = oo.Pickable.FirstOrDefault(x => x.Key == pv.Key);
                        if (op == null) continue;
                        pv.Name = op.Name; pv.Disabled = op.Disabled;
                        if (op.Picture != null && !op.PictureDrawn) pv.Picture = op.Picture; // (drawn ones were in the old plan's folder)
                    }
                }
            }
        }
    }
}
