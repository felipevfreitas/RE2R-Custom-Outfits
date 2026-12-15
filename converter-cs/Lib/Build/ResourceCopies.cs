using System;
using System.Collections.Generic;
using System.IO;

namespace CustomOutfits
{
    internal sealed class ResourceCopies
    {
        private readonly string outRoot;
        private readonly ConvertReport report;
        private readonly bool dry;
        private HashSet<string> copied;

        internal ResourceCopies(string outRoot, ConvertReport report, bool dry)
        {
            this.outRoot = outRoot;
            this.report = report;
            this.dry = dry;
        }

        // Count copies during analysis as well as during a real build.
        internal string Prepare(params string[] relativePath)
        {
            report.Copied++;
            if (dry) return null;
            string path = ModFiles.OsPath(outRoot, relativePath);
            Directory.CreateDirectory(Path.GetDirectoryName(path));
            return path;
        }

        // A game supplies the same key it uses to identify a repeated destination.
        internal string PrepareOnce(string key, params string[] relativePath)
        {
            if (copied == null) copied = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            return copied.Add(key) ? Prepare(relativePath) : null;
        }
    }
}
