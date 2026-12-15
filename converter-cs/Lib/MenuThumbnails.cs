using System;
using System.Collections.Generic;
using System.IO;
using System.Text.RegularExpressions;

namespace CustomOutfits
{
    // The caller selects the costume's native picture and the platform formats supported by the game.
    internal sealed class MenuThumbnails
    {
        private readonly string outRoot;
        private readonly (string Natives, int Version)[] formats;
        private readonly ConvertOptions opts;
        private readonly ConvertReport report;

        internal MenuThumbnails(string outRoot, (string Natives, int Version)[] formats, ConvertOptions opts, ConvertReport report)
        {
            this.outRoot = outRoot;
            this.formats = formats;
            this.opts = opts;
            this.report = report;
        }

        private (int Width, int Height)? WriteImage(string path, string image, bool full)
        {
            int width = 0, height = 0;
            bool any = false;
            foreach (var (natives, version) in formats)
            {
                string file = ModFiles.OsPath(outRoot, natives, path + "." + version);
                if (Tex.WriteThumbnail(image, file, version, out width, out height, 1024, full)) any = true;
            }
            return any ? (width, height) : ((int, int)?)null;
        }

        private (int Width, int Height) CopyNative(string path, IEnumerable<(string Natives, string File)> sources)
        {
            int width = 0, height = 0;
            foreach (var (natives, file) in sources)
            {
                string version = Regex.Match(file, @"\.tex\.(\d+)$").Groups[1].Value;
                Tex.CopyThumbnail(file, ModFiles.OsPath(outRoot, natives, path + "." + version), out width, out height);
            }
            return (width, height);
        }

        internal void WriteVariant(string outfitPath, string choiceKey, Variant variant,
            Func<IEnumerable<(string Natives, string File)>> findNative, bool useDrawnVariants)
        {
            string safe = Regex.Replace(variant.Key ?? "v", "[^a-z0-9_]", "_", RegexOptions.IgnoreCase).ToLowerInvariant();
            string path = outfitPath + "/thumb_" + safe + ".tex";
            bool full = false;
            (int Width, int Height)? size = null;
            if (opts.VariantPictures.TryGetValue(choiceKey, out var image) && File.Exists(image))
            {
                full = useDrawnVariants && opts.VariantPicturesDrawn.Contains(choiceKey);
                size = WriteImage(path, image, full);
            }
            else
            {
                var sources = findNative();
                if (sources != null)
                {
                    size = CopyNative(path, sources);
                    full = true;
                }
                else if (useDrawnVariants && opts.VariantDrawn.TryGetValue(choiceKey, out var drawn) && File.Exists(drawn))
                {
                    size = WriteImage(path, drawn, full: true);
                    full = true;
                }
            }
            if (!size.HasValue) return;
            variant.Thumb = path;
            variant.ThumbW = size.Value.Width;
            variant.ThumbH = size.Value.Height;
            variant.ThumbFull = full;
        }

        internal void WriteBody(string outfitPath, string character, JObj entry, Func<IEnumerable<(string Natives, string File)>> findNative)
        {
            string path = outfitPath + "/thumbnail.tex";
            (int Width, int Height)? size = null;
            bool full = false;
            var sources = opts.ThumbnailForced ? null : findNative();
            if (sources != null)
            {
                size = CopyNative(path, sources);
                full = true;
            }
            else if (opts.Thumbnail != null)
            {
                size = WriteImage(path, opts.Thumbnail, full: false);
                if (!size.HasValue) report.Warnings.Add("the mod image could not be read: the game menu shows a placeholder");
            }
            else if (opts.Drawn != null && opts.Drawn.TryGetValue(character, out var drawn) && File.Exists(drawn))
            {
                size = WriteImage(path, drawn, full: true);
                full = true;
            }
            if (!size.HasValue) return;
            entry.Set("thumbnail", path).Set("thumbnail_size", new List<int> { size.Value.Width, size.Value.Height });
            if (full) entry.Set("thumbnail_full", true);
        }
    }
}
