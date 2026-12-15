using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text.RegularExpressions;

namespace CustomOutfits
{
    internal sealed class NativeFile
    {
        internal readonly string Natives, Rel;

        internal NativeFile(string natives, string rel)
        {
            Natives = natives;
            Rel = rel;
        }

        internal string FullPath(string root) => ModFiles.OsPath(root, Natives, Rel);
    }

    internal static class ModFiles
    {
        private const string TextureVersionPattern = @"\.tex\.(\d+)$";

        internal static bool IsVersionedTexture(string path) => Regex.IsMatch(path, TextureVersionPattern, RegexOptions.IgnoreCase);

        internal static bool TryTextureVersion(string path, out int version) =>
            int.TryParse(Regex.Match(path, TextureVersionPattern, RegexOptions.IgnoreCase).Groups[1].Value, out version);

        // Versionless virtual path -> original paths in enumeration order, with platform spelling intact.
        internal static Dictionary<string, List<NativeFile>> IndexNatives(string root, string platform = null)
        {
            var index = new Dictionary<string, List<NativeFile>>(StringComparer.OrdinalIgnoreCase);
            string nativesDir = Path.Combine(root, "natives");
            if (!Directory.Exists(nativesDir)) return index;
            foreach (var folder in Directory.GetDirectories(nativesDir))
            {
                string name = Path.GetFileName(folder);
                if (platform != null && !name.Equals(platform, StringComparison.OrdinalIgnoreCase)) continue;
                foreach (var rel in ListFiles(folder))
                {
                    string key = VirtualPath(rel);
                    if (!index.TryGetValue(key, out var files)) index[key] = files = new List<NativeFile>();
                    files.Add(new NativeFile("natives/" + name, rel));
                }
            }
            return index;
        }

        /// <summary>Files in a folder, with relative paths using "/".</summary>
        internal static List<string> ListFiles(string dir, string rel = "")
        {
            var output = new List<string>();
            if (!Directory.Exists(dir)) return output;
            foreach (var e in Directory.EnumerateFileSystemEntries(dir))
            {
                string name = Path.GetFileName(e);
                string r = rel.Length > 0 ? rel + "/" + name : name;
                if (Directory.Exists(e)) output.AddRange(ListFiles(e, r));
                else output.Add(r);
            }
            return output;
        }

        internal static string StripVer(string n) => Regex.Replace(n, @"\.\d+$", "");

        internal static string VirtualPath(string relative) => StripVer(relative).ToLowerInvariant();

        internal static string PosixBase(string path) => path.Substring(path.LastIndexOf('/') + 1);

        internal static string PosixDir(string path)
        {
            int separator = path.LastIndexOf('/');
            return separator < 0 ? "." : path.Substring(0, separator);
        }

        internal static string VersionSuffix(string path)
        {
            string name = Path.GetFileName(path);
            return name.Substring(StripVer(name).Length);
        }

        internal static string OsPath(string root, params string[] parts) =>
            Path.Combine(new[] { root }.Concat(parts.Select(x => x.Replace('/', Path.DirectorySeparatorChar))).ToArray());
    }
}
