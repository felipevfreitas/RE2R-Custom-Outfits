using System.Collections.Generic;
using System.Linq;

namespace CustomOutfits
{
    internal static class Re3PictureRenderer
    {
        private static readonly PictureResources Resources = new PictureResources("stm",
            new Dictionary<string, string> { ["mesh"] = "1902042334", ["mdf2"] = "13", ["tex"] = "190820018" },
            new[] { "stm" }, rejectRtMaterial: false);

        /// <summary>RE3: one body variant (Jill's pose) with the face and hair it is worn with; RGBA 1024², or null.</summary>
        internal static byte[] RenderBody(Plan plan, GamePaks paks, List<KeyValuePair<PlanOption, ConvertReport>> reports,
            KeyValuePair<PlanOption, ConvertReport> kv, OutfitInfo body, Variant bv, int poseIndex)
        {
            string poseKey = OutfitRender.PoseKey(body.Character, poseIndex) ?? body.Character;
            var pose = OutfitRender.Pose(poseKey);
            var model = Re3.Models.FirstOrDefault(m => m.Id == body.Character);
            if (pose == null || model == null) return null;
            int costume = bv.Costumes.Count > 0 ? bv.Costumes[0] : 0;
            var first = Resources.DrawVariant(kv.Key, plan.GameDir, paks, bv);
            if (first == null) return null;
            var parts = new List<RenderPart> { first };
            foreach (var p in new[] { "face", "hair" })
            {
                // RE3: one face per model, the same with every costume (in game, the faces a pack's prefabs give S.T.A.R.S. / Classic
                // don't show: JILL ALL STARS wears its default face in all three, and those other faces have their material
                // names swapped, drawn with the hair texture); the hair does change with the costume (the S.T.A.R.S. beret)
                int pc = p == "face" ? 0 : costume;
                var (option, variant) = PictureResources.FindModPart(reports, kv.Key, body.Character, p, pc);
                RenderPart rp = null;
                if (variant != null)
                    rp = Resources.DrawVariant(option, plan.GameDir, paks, variant);
                else if (model.Table.TryGetValue(pc, out var pcs) && pcs.TryGetValue(p, out var cp))
                    rp = Resources.DrawPart(null, plan.GameDir, paks, cp.Mdf, cp.Mesh);
                if (rp != null) parts.Add(rp);
            }
            // the same render as RE2 (graphics card, shadows, key light from the right, the pose's camera from Blender), with
            // RE3's files and its picture style (opaque figure with a faint glow: the RE3 menu ignores transparency)
            var opt = new RenderOptions { Re3 = true, Hq = true, Gpu = true, Dark = true, Frame = 0.62, Fill = 0.86 };
            return OutfitPictures.RenderFramed(parts, pose, poseKey, opt);
        }
    }
}
