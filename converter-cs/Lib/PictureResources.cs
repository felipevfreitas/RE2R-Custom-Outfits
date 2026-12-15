using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;

namespace CustomOutfits
{
    internal sealed class PictureResources
    {
        private readonly string platform;
        private readonly IReadOnlyDictionary<string, string> versions;
        private readonly string[] modPlatforms;
        private readonly bool rejectRtMaterial;

        internal PictureResources(string platform, IReadOnlyDictionary<string, string> versions, string[] modPlatforms, bool rejectRtMaterial)
        {
            this.platform = platform;
            this.versions = versions;
            this.modPlatforms = modPlatforms;
            this.rejectRtMaterial = rejectRtMaterial;
        }

        // A file only supplied in another build must not be replaced by a game's file in the picture.
        private byte[] Read(string root, string gameDir, GamePaks paks, string virt, string prefix = "")
        {
            string ext = virt.Substring(virt.LastIndexOf('.') + 1).ToLowerInvariant();
            if (!versions.TryGetValue(ext, out var ver)) return null;
            string rel = (prefix + virt + "." + ver).Replace('/', Path.DirectorySeparatorChar);
            if (root != null)
            {
                string file = Path.Combine(root, "natives", platform, rel);
                if (File.Exists(file)) return File.ReadAllBytes(file);
                foreach (var pl in modPlatforms)
                {
                    string dir = Path.GetDirectoryName(Path.Combine(root, "natives", pl, (prefix + virt).Replace('/', Path.DirectorySeparatorChar)));
                    if (Directory.Exists(dir) && Directory.EnumerateFiles(dir, Path.GetFileName(prefix + virt) + ".*").Any())
                        throw new NotSupportedException("the mod has " + virt + " only for the RT build");
                }
            }
            if (gameDir == null) return null;
            string loose = Path.Combine(gameDir, "natives", platform, rel);
            if (File.Exists(loose)) return File.ReadAllBytes(loose);
            return paks?.Read("natives/" + platform + "/" + (prefix + virt + "." + ver).ToLowerInvariant());
        }

        internal RenderPart DrawPart(string root, string gameDir, GamePaks paks, string mdf, string mesh, string baseRoot = null)
        {
            if (mdf == null || mesh == null) return null;
            var material = Read(root, null, null, mdf) ?? Read(baseRoot, gameDir, paks, mdf);
            var geometry = Read(root, null, null, mesh) ?? Read(baseRoot, gameDir, paks, mesh);
            if (material == null || geometry == null || rejectRtMaterial && Mdf2.IsRT(material)) return null;
            return new RenderPart
            {
                Mdf = material,
                Mesh = geometry,
                // Prefer the streaming copy within each source.
                Texture = t => Read(root, null, null, t, "streaming/") ?? Read(root, null, null, t)
                    ?? Read(baseRoot, null, null, t, "streaming/") ?? Read(baseRoot, null, null, t)
                    ?? Read(null, gameDir, paks, t, "streaming/") ?? Read(null, gameDir, paks, t),
            };
        }

        internal RenderPart DrawVariant(PlanOption option, string gameDir, GamePaks paks, Variant variant) =>
            DrawPart(option.Root, gameDir, paks, variant.Replaces, variant.SrcMesh, option.BaseRoot);

        internal static (PlanOption Option, Variant Variant) FindModPart(
            List<KeyValuePair<PlanOption, ConvertReport>> reports, PlanOption current, string character, string part, int costume)
        {
            // A single variant applies to every costume. Otherwise use the matching one, preferring the current option.
            return reports.OrderBy(r => r.Key == current ? 0 : 1)
                .SelectMany(r => r.Value.Outfits.Where(o => o.Character == character && o.Part == part && o.Variants != null && o.Variants.Count > 0)
                    .Select(o => (Option: r.Key, Variant: o.Variants.Count == 1 ? o.Variants[0] : o.Variants.FirstOrDefault(v => v.Costumes.Contains(costume)))))
                .FirstOrDefault(x => x.Variant != null);
        }
    }
}
