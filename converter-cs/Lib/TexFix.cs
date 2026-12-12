using System;
using System.IO;
using System.Text.RegularExpressions;

namespace CustomOutfits
{
    // Fixes of the mod's own non-RT textures while copying them (RE2 .tex.10, RE3 .tex.190820018: same 0x20-byte header,
    // mip count @0x0E, image count @0x0F, then one entry per mip: offset u64, pitch u32, size u32).
    // Seen in "Jill The Girl in Red" (RE3, 2021, 2026-12-11, confirmed in game): textures saved with the RE2 version (10) in
    // the header under the RE3 extension, and textures whose header counts one mip more than the file has (an empty entry,
    // or one pointing past the end). The game crashed creating them ("createTexture2D failed" on DX11,
    // "CreateCommittedResource failed" on DX12).
    // Fix: the version of the extension in the header; the mip count cut to the mips that are really in the file.
    public static class TexFix
    {
        private static readonly int[] NonRt = { 10, 190820018 };

        // Returns the fixed file, or null when nothing needs fixing (or the layout is not one of the above).
        public static byte[] Fix(byte[] b, int extVersion, out string what)
        {
            what = null;
            if (b == null || b.Length < 0x30 || Array.IndexOf(NonRt, extVersion) < 0) return null;
            if (BitConverter.ToUInt32(b, 0) != 0x00584554) return null; // "TEX\0"
            int ver = BitConverter.ToInt32(b, 4);
            if (Array.IndexOf(NonRt, ver) < 0) return null;
            int mips = b[0x0E], images = b[0x0F];
            if (images != 1 || mips < 1 || 0x20 + mips * 16 > b.Length) return null; // (cubemaps, arrays: left alone)
            int good = mips;
            while (good > 1)
            {
                int o = 0x20 + (good - 1) * 16;
                long off = BitConverter.ToInt64(b, o);
                uint size = BitConverter.ToUInt32(b, o + 12);
                if (size == 0 || off < 0 || off + size > b.Length) good--; else break;
            }
            if (good == mips && ver == extVersion) return null;
            var o2 = (byte[])b.Clone();
            if (ver != extVersion) { Buffer.BlockCopy(BitConverter.GetBytes(extVersion), 0, o2, 4, 4); what = "header version " + ver; }
            if (good != mips) { o2[0x0E] = (byte)good; what = (what == null ? "" : what + ", ") + $"{mips - good} broken mip(s)"; }
            return o2;
        }

        // copies a texture, fixing it on the way; returns what was fixed (null = plain copy)
        public static string CopyFixed(string src, string dst)
        {
            var m = Regex.Match(dst, @"\.tex\.(\d+)$", RegexOptions.IgnoreCase);
            if (!m.Success || !int.TryParse(m.Groups[1].Value, out int ver)) { File.Copy(src, dst, true); return null; }
            byte[] b = File.ReadAllBytes(src);
            byte[] f = Fix(b, ver, out string what);
            File.WriteAllBytes(dst, f ?? b);
            return f == null ? null : what;
        }
    }
}
