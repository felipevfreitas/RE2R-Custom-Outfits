using System;
using System.IO;
using System.Text.RegularExpressions;
using SharpCompress.Archives;

namespace CustomOutfits
{
    internal static class ModArchive
    {
        private static readonly Regex Archive = new Regex(@"\.(zip|rar|7z)$", RegexOptions.IgnoreCase);

        internal static bool IsSupported(string file) => Archive.IsMatch(file);
        internal static string StripExtension(string name) => Archive.Replace(name, "");

        /// <summary>Extracts .zip/.rar/.7z. Every path is checked: nothing can be written outside dest.</summary>
        internal static void Extract(string file, string dest)
        {
            string root = Path.GetFullPath(dest).TrimEnd(Path.DirectorySeparatorChar) + Path.DirectorySeparatorChar;
            // .zip: Windows' own decompressor (native zlib) is ~5x faster than SharpCompress (527 MB pack: 1.8 s vs 9.7 s);
            // a zip it can't read (Deflate64, odd headers) goes to SharpCompress below
            if (file.EndsWith(".zip", StringComparison.OrdinalIgnoreCase))
            {
                try
                {
                    using (var zip = System.IO.Compression.ZipFile.OpenRead(file))
                        foreach (var e in zip.Entries)
                        {
                            if (!Needed(e.FullName)) continue;
                            string target = SafeTarget(root, e.FullName, e.FullName.EndsWith("/") || e.FullName.EndsWith("\\"));
                            if (target == null) continue;
                            using (var src = e.Open())
                            using (var fs = File.Create(target)) src.CopyTo(fs);
                        }
                    return;
                }
                catch (Exception ex) when (ex is NotSupportedException || ex is InvalidDataException)
                {
                    foreach (var d in Directory.GetDirectories(dest)) TempFolders.TryDelete(d); // start again with SharpCompress
                    foreach (var f in Directory.GetFiles(dest)) File.Delete(f);
                }
            }
            using (var archive = ArchiveFactory.OpenArchive(file, null))
            {
                if (archive.IsSolid || archive.Type == SharpCompress.Common.ArchiveType.SevenZip)
                {
                    // solid archives and .7z: sequential reading (much faster than opening entry by entry)
                    using (var reader = archive.ExtractAllEntries())
                    {
                        while (reader.MoveToNextEntry())
                        {
                            string target = SafeTarget(root, reader.Entry.Key, reader.Entry.IsDirectory);
                            if (target == null) continue;
                            using (var fs = File.Create(target)) reader.WriteEntryTo(fs);
                        }
                    }
                }
                else
                {
                    foreach (var entry in archive.Entries)
                    {
                        string target = SafeTarget(root, entry.Key, entry.IsDirectory);
                        if (target == null) continue;
                        using (var src = entry.OpenEntryStream())
                        using (var fs = File.Create(target)) src.CopyTo(fs);
                    }
                }
            }
        }

        // what the converter reads from a mod: natives/ (the game files), modinfo.ini and images (its picture); the rest
        // (texture sources .dds/.psd, readmes, videos, nested archives) is not extracted
        private static readonly Regex NeededImage = new Regex(@"\.(png|jpe?g|bmp|gif|webp)$", RegexOptions.IgnoreCase);
        private static bool Needed(string key)
        {
            string k = key.Replace('\\', '/');
            return k.StartsWith("natives/", StringComparison.OrdinalIgnoreCase) || k.IndexOf("/natives/", StringComparison.OrdinalIgnoreCase) >= 0
                || k.EndsWith("modinfo.ini", StringComparison.OrdinalIgnoreCase) || NeededImage.IsMatch(k);
        }

        // target of an archive entry, or null to skip (folder, empty name, not needed, or outside root = "zip slip")
        private static string SafeTarget(string root, string key, bool isDir)
        {
            if (isDir || string.IsNullOrEmpty(key) || !Needed(key)) return null;
            string target = Path.GetFullPath(Path.Combine(root, key.Replace('/', Path.DirectorySeparatorChar)));
            if (!target.StartsWith(root, StringComparison.OrdinalIgnoreCase)) return null;
            Directory.CreateDirectory(Path.GetDirectoryName(target));
            return target;
        }
    }
}
