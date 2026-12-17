using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;

namespace CustomOutfits
{
    // Resource paths, material rewrites and file copies for one converted mod option.
    internal sealed class Re4Resources
    {
        internal sealed class MaterialCopy
        {
            internal byte[] Source, Data;
        }

        private readonly string modRoot, outRoot, slug;
        private readonly ConvertOptions opts;
        private readonly ResourceCopies copies;
        private readonly Dictionary<string, List<NativeFile>> byVirt, baseVirt;
        private readonly Dictionary<string, string> otherVirt = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
        private readonly HashSet<string> usedTex = new HashSet<string>();
        private readonly HashSet<string> baseMaterials = new HashSet<string>();
        private readonly Dictionary<string, MaterialCopy> materialCopies = new Dictionary<string, MaterialCopy>();

        internal Re4Resources(string modRoot, string outRoot, string slug, ConvertOptions opts, ConvertReport report,
            Dictionary<string, List<NativeFile>> byVirt, Dictionary<string, List<NativeFile>> baseVirt)
        {
            this.modRoot = modRoot;
            this.outRoot = outRoot;
            this.slug = slug;
            this.opts = opts;
            this.byVirt = byVirt;
            this.baseVirt = baseVirt;
            copies = new ResourceCopies(outRoot, report, opts.DryRun);

            // Fluffy puts the options in one folder. A texture an add-on needs can come from another option.
            foreach (var root in opts.OtherRoots ?? new List<string>())
            {
                if (root == opts.BaseRoot || root == modRoot) continue;
                foreach (var kv in ModFiles.IndexNatives(root, "stm"))
                    if (kv.Key.EndsWith(".tex") && !otherVirt.ContainsKey(kv.Key)) otherVirt[kv.Key] = kv.Value[0].FullPath(root);
            }
        }

        // Use the game's spelling for character files and the mod's spelling elsewhere.
        private string Spell(string virt)
        {
            if (Re4.InChar(virt)) return Re4.GamePath(virt);
            var files = byVirt.TryGetValue(virt, out var own) ? own : baseVirt.TryGetValue(virt, out var inherited) ? inherited : null;
            return files != null ? ModFiles.StripVer(files[0].Rel) : virt;
        }

        internal string CustomPath(string inSlug, string virt) => "custom_outfits/" + inSlug + "/" + Spell(virt);

        internal string FileName(string virt)
        {
            var files = byVirt.TryGetValue(virt, out var own) ? own : baseVirt.TryGetValue(virt, out var inherited) ? inherited : null;
            return files != null ? Path.GetFileNameWithoutExtension(ModFiles.StripVer(Path.GetFileName(files[0].Rel))) : Path.GetFileNameWithoutExtension(virt);
        }

        private static string TextureKey(string path) => path.Replace('\\', '/').ToLowerInvariant();

        // Resolve a material's texture against this option, the base option, other options, then the game.
        private string MapTexture(string path)
        {
            string virt = TextureKey(path);
            if (byVirt.ContainsKey(virt)) return CustomPath(slug, virt);
            if (baseVirt.ContainsKey(virt)) return CustomPath(opts.BaseSlug, virt);
            if (otherVirt.TryGetValue(virt, out var source))
            {
                string pathOut = PrepareCopy(virt, source);
                if (pathOut != null) File.Copy(source, pathOut, true);
                return CustomPath(slug, virt);
            }
            return null;
        }

        private string PrepareCopy(string virt, string source)
        {
            string version = ModFiles.VersionSuffix(source);
            string dst = "natives/STM/" + CustomPath(slug, virt) + version;
            return copies.PrepareOnce(dst, dst);
        }

        internal void Copy(string virt, byte[] data = null)
        {
            bool mine = byVirt.TryGetValue(virt, out var files);
            foreach (var file in mine ? files : baseVirt[virt])
            {
                string path = PrepareCopy(virt, file.Rel);
                if (path == null) continue;
                if (data != null) File.WriteAllBytes(path, data);
                else File.Copy(file.FullPath(mine ? modRoot : opts.BaseRoot), path, true);
            }
        }

        // Write shared base files once under BaseSlug when sibling options share an unemitted base folder.
        internal void CopyBase(string virt, byte[] data = null)
        {
            if (!baseVirt.TryGetValue(virt, out var files)) return;
            foreach (var file in files)
            {
                string dst = "natives/STM/" + CustomPath(opts.BaseSlug, virt) + ModFiles.VersionSuffix(file.Rel);
                string path = copies.PrepareOnce(dst, dst);
                if (path == null || File.Exists(path)) continue;
                if (data != null) File.WriteAllBytes(path, data);
                else File.Copy(file.FullPath(opts.BaseRoot), path, true);
            }
        }

        internal void WriteBaseMdf(string virt)
        {
            if (!baseVirt.ContainsKey(virt) || !baseMaterials.Add(virt)) return;
            try
            {
                byte[] source = File.ReadAllBytes(baseVirt[virt][0].FullPath(opts.BaseRoot));
                var textures = Mdf2.TexturePaths(source).Select(TextureKey).ToList();
                byte[] data = Mdf2.RewriteTexturePaths(source, path =>
                {
                    string key = TextureKey(path);
                    if (baseVirt.ContainsKey(key)) return CustomPath(opts.BaseSlug, key);
                    if (otherVirt.TryGetValue(key, out var src))
                    {
                        string dst = "natives/STM/" + CustomPath(opts.BaseSlug, key) + ModFiles.VersionSuffix(src);
                        string pathOut = copies.PrepareOnce(dst, dst);
                        if (pathOut != null && !File.Exists(pathOut)) File.Copy(src, pathOut, true);
                        return CustomPath(opts.BaseSlug, key);
                    }
                    return null;
                }, out _);
                CopyBase(virt, data);
                foreach (var texture in textures.Where(baseVirt.ContainsKey)) CopyBase(texture);
            }
            catch (Exception ex) { throw new IOException(virt + ": " + ex.Message, ex); }
        }

        internal byte[] ReadMdf(string virt) => byVirt.TryGetValue(virt, out var files)
            ? File.ReadAllBytes(files[0].FullPath(modRoot))
            : File.ReadAllBytes(baseVirt[virt][0].FullPath(opts.BaseRoot));

        internal MaterialCopy WriteMdf(string virt, byte[] source, bool own)
        {
            if (materialCopies.TryGetValue(virt, out var existing)) return existing;
            try
            {
                var textures = Mdf2.TexturePaths(source).Select(TextureKey).ToList();
                if (!own && !textures.Any(byVirt.ContainsKey)) return null;
                var material = new MaterialCopy { Source = source, Data = Mdf2.RewriteTexturePaths(source, MapTexture, out _) };
                Copy(virt, material.Data);
                foreach (var texture in textures.Where(byVirt.ContainsKey))
                {
                    Copy(texture);
                    usedTex.Add(texture);
                }
                materialCopies.Add(virt, material);
                return material;
            }
            catch (Exception ex) { throw new IOException(virt + ": " + ex.Message, ex); }
        }

        internal List<object> TextureLayer(IEnumerable<MaterialCopy> materials)
        {
            var tex = new List<object>();
            foreach (var material in materials)
                tex.AddRange(Layers.TextureOverrides(material.Source, material.Data, "custom_outfits/" + slug, _ => false));
            return tex;
        }

        internal string RedirectResource(string virt, bool copyBase = false)
        {
            if (byVirt.ContainsKey(virt) || (copyBase && baseVirt.ContainsKey(virt)))
            {
                Copy(virt);
                return CustomPath(slug, virt);
            }
            return baseVirt.ContainsKey(virt) ? CustomPath(opts.BaseSlug, virt) : Re4.GamePath(virt);
        }

        // The game still uses its own materials for these textures, so Wardrobe replaces them by path at runtime.
        internal JObj WriteRetex(string character)
        {
            var retex = new JObj();
            foreach (var virt in byVirt.Keys.Where(k => Re4.InChar(k) && k.EndsWith(".tex") && !usedTex.Contains(k)
                && (Re4.Dirs.TryGetValue(k.Substring(Re4.RootOf(k).Length).Split('/')[0], out var ch) ? ch : null) == character)
                .OrderBy(k => k, StringComparer.Ordinal))
            {
                Copy(virt);
                usedTex.Add(virt);
                retex.Set(Re4.GamePath(virt), CustomPath(slug, virt));
            }
            return retex;
        }
    }
}
