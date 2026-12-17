using System.Collections.Generic;
using System.IO;

namespace CustomOutfits
{
    /// <summary>One outfit of a body (a pack has several): the game costume it replaces and the name it will have.</summary>
    public sealed class PlanVariant
    {
        public PlanOutfit Owner;
        public string Picture; // image chosen for this entry (only used when the pack has one entry per outfit)
        public string Key;
        public string Slot;    // the game costume it replaces (fixed text)
        public string Name;    // name typed by the user; empty = "<body name> - <Slot>"
        public bool PictureDrawn; // Picture is a pose drawn from this outfit (transparent PNG, shown whole) rather than an image of the user's
        public List<int> Costumes = new List<int>(); // the game costumes it replaces directly
        public string Root;    // the mod folder (option) it comes from
        public bool Disabled;  // switched off in the window: left out of the package (its costumes: the other versions, else the game)
        public string Drawn;   // automatic picture drawn from this outfit (plan's pose), when the mod has no costume-menu picture for it
    }

    public sealed class PlanOutfit
    {
        public List<PlanVariant> Pickable = new List<PlanVariant>(); // the variants a game costume points to (body: what the Specific Outfit submenu lists; face/hair: the options of the entry)
        public bool Disabled;    // switched off in the window: left out of the package
        public bool EachEntry;   // body: one entry per outfit in the game's costume menu (else one that follows the campaign)
        public string Character, CharacterName, Part, PartName, Name;
        public List<string> Variants = new List<string>();
        public List<string> Also = new List<string>();
        public string Drawn; // body: picture drawn from the outfit (PNG), used when the mod has no image
    }

    /// <summary>An add-on the user gave a mod in the window (a separate archive: the colours of a skin...).</summary>
    public sealed class PlanAddon
    {
        public string Input, Name, Error; // Error: could not be read (nothing for this game, broken archive)
        public List<string> Roots;        // its mod folders, joined to the mod's as add-on options
    }

    public sealed class PlanOption
    {
        public string AddonInput; // it comes from this add-on (window), else from the mod itself
        public string Root, Name, Slug, Author, Version, Screenshot;
        public bool IsAddon; // modinfo.ini with "addonfor=": add-on (face/hair) of another option of the mod
        public bool SharedBase; // BaseRoot is a shared-asset base folder not emitted as its own option
        public string BaseRoot, BaseSlug; // the option it is an add-on for (its files the add-on does not bring come from there)
        public List<PlanOutfit> Outfits = new List<PlanOutfit>();
        public List<string> Warnings = new List<string>();
    }

    public sealed class Plan
    {
        public string Input, Extracted, Game = "re2", GameDir, BaseName, PackageName;
        public Dictionary<string, string> GroupNames = new Dictionary<string, string>(); // "character|part" -> name in the Wardrobe menu of the outfits of that part (a package with several: the colours of a hair mod)
        public bool IsArchive;
        public bool PicturesDrawn;     // DrawMissingPictures already ran (drawn, or not drawable)
        public List<PlanAddon> Addons = new List<PlanAddon>(); // add-ons the user gave this mod in the window (separate archives)
        public List<string> AddonDirs = new List<string>();    // where they were extracted (deleted with the plan)
        public string ModBuild;        // game version the mod's files are for: "rt", "nonrt", "both" or null (no versioned files)
        public string CustomPicture;  // image the user chose for the game costume menu (wins over the mod's)
        public bool HasMenuPicture;    // the mod brings its own costume-menu picture (ui0601_*_iam.tex)
        public string MenuPictureFile; // one of them (preview in the window)
        public string DrawDir;         // temporary folder of the drawn pictures
        public int Pose;               // pose of the drawn pictures (OutfitRender.PoseNames)
        public string PictureChoice;   // the user's choice in the window: null = automatic, "mod" = the mod's image, "pose" = drawn (Pose); CustomPicture = an image of theirs
        public List<KeyValuePair<PlanOption, ConvertReport>> DrawReports; // what the pictures are drawn from (drawn again with another pose)
        public List<PlanOption> Options = new List<PlanOption>();
        public List<string> Warnings = new List<string>();
    }

    /// <summary>The mod is for a game whose folder is unknown: the window asks for that folder and tries again.</summary>
    public sealed class GameFolderMissingException : IOException
    {
        public string Game { get; }
        public GameFolderMissingException(string game, string message) : base(message) { Game = game; }
    }

    public sealed class BuildResult
    {
        public string Output;
        public int Outfits;
        public List<string> Warnings = new List<string>();
    }
}
