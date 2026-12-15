using System.Collections.Generic;

namespace CustomOutfits
{
    internal static class Re2PictureRenderer
    {
        private static readonly PictureResources Resources = new PictureResources("x64",
            new Dictionary<string, string> { ["mesh"] = "1808312334", ["mdf2"] = "10", ["tex"] = "10" },
            Converter.Platforms, rejectRtMaterial: true);

        /// <summary>RE2: one body variant in a pose, with the face and hair it is worn with in game (the same mod's, same option
        /// first, else the game's for that costume). RGBA 1024², or null if it can't be drawn.</summary>
        internal static byte[] RenderBody(Plan plan, GamePaks paks, List<KeyValuePair<PlanOption, ConvertReport>> reports,
            KeyValuePair<PlanOption, ConvertReport> kv, OutfitInfo body, Variant bv, int poseIndex)
        {
            string poseKey = OutfitRender.PoseKey(body.Character, poseIndex) ?? body.Character;
            var pose = OutfitRender.Pose(poseKey);
            if (pose == null) return null;
            int costume = bv.Costumes.Count > 0 ? bv.Costumes[0] : 0;
            var first = Resources.DrawVariant(kv.Key, plan.GameDir, paks, bv);
            if (first == null) return null;
            var parts = new List<RenderPart> { first };
            var table = Costumes.Table(paks, plan.GameDir, body.Group);
            var modTable = Costumes.ModTable(kv.Key.Root, body.Group); // the face/hair the mod's own prefabs give each costume
            foreach (var p in new[] { "face", "hair" })
            {
                var (option, variant) = PictureResources.FindModPart(reports, kv.Key, body.Character, p, costume);
                RenderPart rp = null;
                if (variant != null)
                    rp = Resources.DrawVariant(option, plan.GameDir, paks, variant);
                else if (modTable.TryGetValue(costume, out var mps) && mps.TryGetValue(p, out var mp))
                    rp = Resources.DrawPart(kv.Key.Root, plan.GameDir, paks, mp.Mdf, mp.Mesh, kv.Key.BaseRoot); // (its files: the mod's, else the game's)
                if (rp == null && variant == null && table.TryGetValue(costume, out var cps) && cps.TryGetValue(p, out var cp))
                    rp = Resources.DrawPart(null, plan.GameDir, paks, cp.Mdf, cp.Mesh);
                if (rp != null) parts.Add(rp);
            }
            // Hq on the graphics card (CPU if there is none), strong shadows with the key light from the right,
            // the character's camera from Blender; a figure it cuts off (other proportions) gets automatic framing
            var opt = new RenderOptions { Hq = true, Gpu = true, Dark = true };
            return OutfitPictures.RenderFramed(parts, pose, poseKey, opt);
        }
    }
}
