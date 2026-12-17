using System.Collections.Generic;

namespace CustomOutfits
{
    public sealed class Variant
    {
        public string Key, Replaces, Mdf, Mesh, SkinMesh, Chain, Label;
        public string Custom;                  // name the user typed in the converter (else the game menu shows "<outfit> - <label>")
        internal List<string> DlcSwapped = new List<string>();   // textures nowhere in this game (a DLC that isn't installed): swapped for neutral ones
        public string Thumb; public int ThumbW, ThumbH; public bool ThumbFull; // own picture of this outfit's game-menu entry
        public List<string> Textures = new List<string>();
        public List<int> Direct = new List<int>();
        public List<int> Costumes = new List<int>();
        public List<KeyValuePair<string, List<int>>> Also; // other characters that use the same file
        internal int MinStage;
        public JObj Layer; // add-on: what it changes over the option it is for (see Layers)
        internal string SrcMesh; // mesh at its original path (the mod's file there, else the game's): to draw the outfit

        public JObj ToJson()
        {
            var o = new JObj().Set("key", Key).Set("replaces", Replaces).Set("mdf", Mdf);
            if (Mesh != null) o.Set("mesh", Mesh);
            if (SkinMesh != null) o.Set("skin_mesh", SkinMesh);
            if (Chain != null) o.Set("chain", Chain);
            o.Set("textures", Textures).Set("direct", Direct).Set("label", Label).Set("costumes", Costumes);
            if (!string.IsNullOrWhiteSpace(Custom)) o.Set("custom", Custom);
            if (Layer != null) o.Set("layer", Layer);
            if (Thumb != null)
            {
                o.Set("thumbnail", Thumb).Set("thumbnail_size", new List<int> { ThumbW, ThumbH });
                if (ThumbFull) o.Set("thumbnail_full", true);
            }
            if (Also != null)
            {
                var a = new JObj();
                foreach (var kv in Also) a.Set(kv.Key, kv.Value);
                o.Set("also", a);
            }
            return o;
        }
    }

    public sealed class UnitInfo
    {
        public string Character, Dir, Part, MdfSource;
        public Variant V;
        public int Rewritten;
        public bool HasChain, HasBlend;
    }

    public sealed class OutfitInfo
    {
        public string Id, Character, Part, Name;
        public List<string> Families = new List<string>();
        public List<string> Also = new List<string>();
        public List<string> VariantLabels = new List<string>();
        internal string Group;
        internal List<Variant> Variants;
        internal int Default;
    }

    public sealed class ConvertReport
    {
        public List<UnitInfo> Units = new List<UnitInfo>();
        public List<OutfitInfo> Outfits = new List<OutfitInfo>();
        public int Copied;
        public List<string> Warnings = new List<string>();
        // outfits whose DLC-only textures were swapped for neutral ones (part, outfit label, texture names): reported once for the
        // whole mod (Core.DlcSwapWarning), not once per outfit
        public List<(string Part, string Label, List<string> Textures)> DlcSwaps = new List<(string, string, List<string>)>();
    }

    public sealed class ConvertOptions
    {
        public bool DryRun;                                                    // analyze only, write nothing
        public Dictionary<string, string> Names = new Dictionary<string, string>(); // "character|part" -> name
        public string GameDir;
        public Dictionary<string, string> VariantPictures = new Dictionary<string, string>(); // "character|part|variant key" -> image of its entry
        public HashSet<string> VariantPicturesDrawn = new HashSet<string>(); // keys of VariantPictures that are drawn poses (transparent, shown whole)
        public HashSet<string> Disabled = new HashSet<string>(); // "character|part" and "character|part|variant key" switched off: left out
        public Dictionary<string, string> VariantDrawn = new Dictionary<string, string>(); // automatic picture drawn from the outfit, used when the mod has none for that costume
        public string PackageName; // name of the group when a package has several outfits of the same part
        public Dictionary<string, string> GroupNames = new Dictionary<string, string>(); // "character|part" -> name of that group in the Wardrobe menu (wins over PackageName)
        public HashSet<string> EachEntry = new HashSet<string>(); // "character|body": an entry per outfit in the game's costume menu
        public Dictionary<string, string> VariantNames = new Dictionary<string, string>(); // "character|part|variant key" -> name
        public string BaseRoot, BaseSlug; // add-on (modinfo addonfor=): the option it is for; files the add-on lacks are that option's
        public bool SharedBase; // BaseRoot is a shared-asset base folder not emitted as its own option
        public bool Standalone; // uses BaseRoot/BaseSlug for shared assets, but is a standalone outfit rather than an add-on
        public string ParentSlug; // RE4: the add-on is for another add-on (its addonfor= names one): shown inside it, as Fluffy does
        public List<string> OtherRoots = new List<string>(); // the other options of the same mod (RE4: a texture an add-on names but lacks may be another add-on's, as all of them sit in one folder under Fluffy)
        public string Package; // id of the converted package: face/hair of the same mod follow its body in game
        public string Thumbnail; // image of the mod (modinfo screenshot): body thumbnail in the game's costume menu
        public bool ThumbnailForced; // Thumbnail was chosen by the user: used even if the mod has a costume-menu picture
        public Dictionary<string, string> Drawn; // character -> picture drawn from the outfit (PNG with transparency), when the mod has no image

        internal bool HasBase => BaseRoot != null && BaseSlug != null;

        /// <summary>A part or one of its versions switched off in the window. RE3 model variants follow the main look.</summary>
        internal bool IsDisabled(string character, string part, string key)
        {
            if (Disabled == null || Disabled.Count == 0) return false;
            if (key == null) return Disabled.Contains(character + "|" + part);
            int at = key.IndexOf('@');
            return Disabled.Contains(character + "|" + part + "|" + key) || at > 0 && Disabled.Contains(character + "|" + part + "|" + key.Substring(0, at));
        }

        internal bool KeepEnabledVariants(string character, string part, List<Variant> variants)
        {
            if (IsDisabled(character, part, null)) return false;
            variants.RemoveAll(variant => IsDisabled(character, part, variant.Key));
            return variants.Count > 0;
        }

        internal void ApplyVariantName(string character, string part, Variant variant)
        {
            if (VariantNames != null && VariantNames.TryGetValue($"{character}|{part}|{variant.Key}", out var custom) && !string.IsNullOrWhiteSpace(custom))
                variant.Custom = custom.Trim();
        }

        internal string OutfitName(string character, string part, string displayName) =>
            Names.TryGetValue($"{character}|{part}", out var name) && !string.IsNullOrWhiteSpace(name) ? name : displayName;

        internal string GroupName(string character, string part) =>
            GroupNames != null && GroupNames.TryGetValue(character + "|" + part, out var name) && !string.IsNullOrWhiteSpace(name)
                ? name.Trim() : PackageName;
    }
}
