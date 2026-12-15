using System;
using System.IO;

namespace CustomOutfits
{
    internal static class TempFolders
    {
        private static string TempRoot => Path.Combine(Path.GetTempPath(), "CustomOutfitsConverter");

        internal static string Create(string prefix)
        {
            string d = Path.Combine(TempRoot, prefix + "_" + DateTime.Now.Ticks);
            Directory.CreateDirectory(d);
            return d;
        }

        /// <summary>Deletes temporary folders left by earlier runs (closed by force, crashed, files in use).
        /// Extracted mods can take gigabytes. Only folders older than a few hours, so another open window is safe.</summary>
        internal static void SweepOld()
        {
            try
            {
                if (!Directory.Exists(TempRoot)) return;
                foreach (var d in Directory.GetDirectories(TempRoot))
                    if (DateTime.Now - Directory.GetCreationTime(d) > TimeSpan.FromHours(6)) TryDelete(d);
            }
            catch { /* best effort */ }
        }

        internal static void TryDelete(string dir)
        {
            if (dir == null) return;
            try { if (Directory.Exists(dir)) Directory.Delete(dir, true); } catch { /* file in use: stays in the temp folder */ }
        }
    }
}
