using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;

namespace CustomOutfits
{
    // A material supplied in one or more platform and file version combinations.
    internal sealed class MaterialBatch
    {
        private readonly List<(string Natives, string Version, byte[] Data)> rewritten = new List<(string, string, byte[])>();
        internal readonly int Changed;
        internal readonly byte[] Original;
        internal byte[] FirstRewritten => rewritten[0].Data;

        internal MaterialBatch(List<(string Natives, string Version, byte[] Data)> source,
            Func<string, string> mapTexture, Func<string, string> mapMasterMaterial = null)
        {
            Original = source[0].Data;
            foreach (var file in source)
            {
                byte[] data = Mdf2.RewriteTexturePaths(file.Data, mapTexture, out int count, mapMasterMaterial);
                rewritten.Add((file.Natives, file.Version, data));
                Changed = Math.Max(Changed, count);
            }
        }

        internal List<string> CustomTexturePaths(bool requireTexExtension) => rewritten
            .SelectMany(file => Mdf2.TexturePaths(file.Data))
            .Where(path => path.StartsWith("custom_outfits/", StringComparison.OrdinalIgnoreCase)
                && (!requireTexExtension || path.EndsWith(".tex", StringComparison.OrdinalIgnoreCase)))
            .Select(path => path.ToLowerInvariant()).Distinct().OrderBy(path => path, StringComparer.Ordinal).ToList();

        internal void Write(Func<string, string, string> outputPath)
        {
            foreach (var file in rewritten)
            {
                string path = outputPath(file.Natives, file.Version);
                Directory.CreateDirectory(Path.GetDirectoryName(path));
                File.WriteAllBytes(path, file.Data);
            }
        }
    }
}
