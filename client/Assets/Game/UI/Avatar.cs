using System;
using Pantheon.Client.State;
using Pantheon.Sim.Data;
using UnityEngine;
using UnityEngine.UIElements;

namespace Pantheon.Client.UI
{
    /// <summary>A player's avatar: a unit's portrait on a coloured ground in a border (Resources/Frames, drawn by tools/frames/build_frames.py), from a <see cref="PlayerLook"/>.</summary>
    public static class Avatar
    {
        /// <summary>How much of the avatar's size its border takes up; the rest is for the ornaments, which reach a little past it.</summary>
        private const float Body = 0.9f;

        public static VisualElement Build(Ui ui, VisualElement parent, PlayerLook look, float size)
        {
            var c = ui.Data.Cosmetics;
            var e = new VisualElement { pickingMode = PickingMode.Ignore };
            e.style.width = e.style.height = size;
            e.style.flexShrink = 0;
            var ground = Find(c, "backdrop", look?.Backdrop);
            float body = Mathf.Round(size * Body), rim = (size - body) / 2, inset = rim + Mathf.Round(body * 0.055f);
            Fill(e, Skin.Ground(Parse(ground?.Value, new Color(0.3f, 0.27f, 0.23f)), size), rim + body * 0.03f);
            var icon = Find(c, "icon", look?.Icon);
            if (icon != null && icon.Id.StartsWith("gilded_", StringComparison.Ordinal)) // the campaign's Legend icons: on gold
            {
                e.RemoveAt(0);
                Fill(e, Skin.Ground(new Color(1f, 0.74f, 0.16f), size), rim + body * 0.03f);
            }
            if (icon != null) Ui.Picture(e, icon.Value, size - 2 * inset, icon.Name, inset);
            var frame = Find(c, "frame", look?.Frame);
            var border = frame == null ? null : Resources.Load<Texture2D>("Frames/" + frame.Id);
            if (border != null) Fill(e, border, rim - body / 6); // horns, flames and gems reach out a sixth on each side
            parent?.Add(e);
            return e;
        }

        private static void Fill(VisualElement parent, Texture2D tex, float inset)
        {
            var e = new VisualElement { pickingMode = PickingMode.Ignore };
            Skin.Abs(e, top: inset, left: inset, right: inset, bottom: inset);
            e.style.backgroundImage = tex;
            parent.Add(e);
        }

        public static string Title(Ui ui, PlayerLook look) => Find(ui.Data.Cosmetics, "title", look?.Title)?.Name ?? "";

        private static CosmeticDef Find(CosmeticsConfig c, string slot, string id)
        {
            var list = c.Slot(slot);
            return list.Find(x => x.Id == id) ?? (list.Count > 0 ? list[0] : null);
        }

        private static Color Parse(string hex, Color fallback) => ColorUtility.TryParseHtmlString(hex ?? "", out var c) ? c : fallback;
    }
}
