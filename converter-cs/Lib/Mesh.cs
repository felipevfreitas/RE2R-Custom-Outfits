using System;
using System.IO;

namespace CustomOutfits
{
    // Non-RT meshes (RE2 .mesh.1808312334, RE3 .mesh.1902042334: same header layout): fixes of the mod's own mesh files
    // while copying them.
    public static class Mesh
    {
        // Some meshes (CR-AW Nekomusume, ported from RE3: body 135/136, hair 26/27; RE3 "Jill The Girl in Red": body pl2900 and
        // pl2800 135/136, likely where the Nekomusume body came from) have fewer per-bone bounding
        // boxes than bones in the skin map. The game reads garbage as the box of the missing bone and culls the mesh: the
        // body vanishes at some camera angles (2026-12-11, fix confirmed in game).
        // Layout: header @0x30 -> bones section (u32 count, u32 mapCount, ...); header @0x48 -> boxes section
        // (u32 count, pad, u64 offset) -> count boxes of 32 bytes (min xyzw, max xyzw); file size @0x08.
        // Fix: copy the boxes to the end of the file (16-aligned), add a loose box (+-1.5 m, in bone space) for each missing
        // bone, point the section at the new array. Returns the fixed file, or null when nothing needs fixing.
        public static byte[] FixBoneBoxes(byte[] b, out int added)
        {
            added = 0;
            if (b == null || b.Length < 0x60) return null;
            if (BitConverter.ToUInt32(b, 0) != 0x4853454D) return null; // "MESH"
            long bones = BitConverter.ToInt64(b, 0x30), boxes = BitConverter.ToInt64(b, 0x48);
            if (bones <= 0 || boxes <= 0 || bones + 8 > b.Length || boxes + 16 > b.Length) return null;
            int count = BitConverter.ToInt32(b, (int)boxes);
            int map = BitConverter.ToInt32(b, (int)bones + 4);
            long off = BitConverter.ToInt64(b, (int)boxes + 8);
            if (count < 0 || map <= count || map > 1024 || off <= 0 || off + (long)count * 32 > b.Length) return null;
            if (BitConverter.ToUInt32(b, 8) != (uint)b.Length) return null; // unknown layout: leave it alone

            int start = (b.Length + 15) / 16 * 16;
            var o = new byte[start + map * 32];
            Buffer.BlockCopy(b, 0, o, 0, b.Length);
            Buffer.BlockCopy(b, (int)off, o, start, count * 32);
            float[] loose = { -1.5f, -1.5f, -1.5f, 1f, 1.5f, 1.5f, 1.5f, 1f };
            for (int i = count; i < map; i++)
                for (int k = 0; k < 8; k++)
                    Buffer.BlockCopy(BitConverter.GetBytes(loose[k]), 0, o, start + i * 32 + k * 4, 4);
            Buffer.BlockCopy(BitConverter.GetBytes(map), 0, o, (int)boxes, 4);
            Buffer.BlockCopy(BitConverter.GetBytes((long)start), 0, o, (int)boxes + 8, 8);
            Buffer.BlockCopy(BitConverter.GetBytes((uint)o.Length), 0, o, 8, 4);
            added = map - count;
            return o;
        }

        // copies a mesh file, fixing it on the way; returns how many boxes were added (0 = plain copy)
        public static int CopyFixed(string src, string dst)
        {
            byte[] b = File.ReadAllBytes(src);
            byte[] f = FixBoneBoxes(b, out int added);
            File.WriteAllBytes(dst, f ?? b);
            return added;
        }
    }
}
