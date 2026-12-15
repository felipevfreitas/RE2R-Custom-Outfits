using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;

namespace CustomOutfits
{
    // Add-ons stacked in the game (several add-ons of one mod at once, 2026-12-11): what an add-on really changes over the
    // option it is for. Written as "layer" in each add-on variant: the whole files it brings ("own": mdf, mesh, skin,
    // chain) and the textures it swaps ("tex": [material, slot, path]). The script puts the option's files on, then the
    // whole files of the ticked add-ons, then their textures with setMaterialTexture (last ticked wins). Scripts that
    // don't know "layer" keep wearing the add-on as a whole outfit (its own full mdf2 and files are still written).
    public static class Layers
    {
        public static bool SameFile(string a, string b)
        {
            if (a == null || b == null || !File.Exists(a) || !File.Exists(b)) return false;
            if (new FileInfo(a).Length != new FileInfo(b).Length) return false;
            return File.ReadAllBytes(a).SequenceEqual(File.ReadAllBytes(b));
        }

        // origMdf / newMdf: the add-on's material before and after the texture paths were rewritten (same layout, so the
        // materials and textures line up). A texture is the add-on's when its new path is in the add-on's own folder
        // (ownPrefix) and its file is not a copy of the option's (sameAsBase, by the original path).
        public static JObj Make(bool mdf, bool mesh, bool skin, bool chain, byte[] origMdf, byte[] newMdf, string ownPrefix,
            Func<string, bool> sameAsBase)
        {
            var own = new List<string>();
            if (mdf) own.Add("mdf");
            if (mesh) own.Add("mesh");
            if (skin) own.Add("skin");
            if (chain) own.Add("chain");
            return new JObj().Set("own", own).Set("tex", TextureOverrides(origMdf, newMdf, ownPrefix, sameAsBase));
        }

        internal static List<object> TextureOverrides(byte[] origMdf, byte[] newMdf, string ownPrefix, Func<string, bool> sameAsBase)
        {
            var tex = new List<object>();
            if (origMdf != null && newMdf != null)
            {
                var a = Mdf2.Parse(origMdf);
                var b = Mdf2.Parse(newMdf);
                string prefix = ownPrefix.TrimEnd('/').ToLowerInvariant() + "/";
                var seen = new HashSet<string>();
                for (int m = 0; m < Math.Min(a.Count, b.Count); m++)
                    for (int t = 0; t < Math.Min(a[m].Textures.Count, b[m].Textures.Count); t++)
                    {
                        string np = b[m].Textures[t].Path?.ToLowerInvariant();
                        string op = a[m].Textures[t].Path?.ToLowerInvariant();
                        if (np == null || !np.StartsWith(prefix) || op == null || sameAsBase(op)) continue;
                        if (!seen.Add(b[m].Name + "|" + b[m].Textures[t].Type)) continue;
                        tex.Add(new List<object> { b[m].Name, b[m].Textures[t].Type, np });
                    }
            }
            return tex;
        }
    }
}
