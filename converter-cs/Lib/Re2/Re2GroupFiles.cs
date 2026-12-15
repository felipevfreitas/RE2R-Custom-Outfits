using System;
using System.Collections.Generic;
using System.Linq;

namespace CustomOutfits
{
    internal sealed class Re2GroupFiles
    {
        internal readonly string Group, Character, GamePath, OutfitPath, BaseOutfitPath;
        internal readonly Dictionary<string, List<string>> MainSources, StreamingSources, BaseSources;
        internal readonly List<string> Main, Streaming, Platforms;

        internal Re2GroupFiles(string modRoot, string group, string slug, List<string> plats, ConvertOptions opts)
        {
            Group = group;
            Character = Costumes.CharOf(group);
            GamePath = $"sectionroot/character/player/{group}";
            OutfitPath = $"custom_outfits/{Character}/{slug}";
            BaseOutfitPath = opts.HasBase ? $"custom_outfits/{Character}/{opts.BaseSlug}" : null;
            // files of the group in every platform folder: relative path -> platforms that have it
            MainSources = new Dictionary<string, List<string>>();
            StreamingSources = new Dictionary<string, List<string>>();
            void Collect(Dictionary<string, List<string>> into, string plat, string dirPath)
            {
                foreach (var r in ModFiles.ListFiles(dirPath))
                {
                    if (!into.TryGetValue(r, out var l)) into[r] = l = new List<string>();
                    l.Add(plat);
                }
            }
            foreach (var pl in plats)
            {
                Collect(MainSources, pl, ModFiles.OsPath(modRoot, $"natives/{pl}", GamePath));
                Collect(StreamingSources, pl, ModFiles.OsPath(modRoot, $"natives/{pl}/streaming", GamePath));
            }
            // the option this one is an add-on for: its files (relative to the group folder), and where they end up in the package
            BaseSources = new Dictionary<string, List<string>>();
            if (BaseOutfitPath != null)
                foreach (var pl in Converter.Platforms)
                    foreach (var r in ModFiles.ListFiles(ModFiles.OsPath(opts.BaseRoot, $"natives/{pl}", GamePath)))
                    {
                        if (!BaseSources.TryGetValue(r, out var bl)) BaseSources[r] = bl = new List<string>();
                        bl.Add(pl);
                    }
            Platforms = plats.Where(pl => MainSources.Values.Any(l => l.Contains(pl)) || StreamingSources.Values.Any(l => l.Contains(pl))).ToList();
            Main = MainSources.Keys.OrderBy(r => r, StringComparer.Ordinal).ToList();
            Streaming = StreamingSources.Keys.OrderBy(r => r, StringComparer.Ordinal).ToList();
        }
    }
}
