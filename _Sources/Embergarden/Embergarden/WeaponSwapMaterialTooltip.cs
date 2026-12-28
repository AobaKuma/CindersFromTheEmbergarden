using System.Collections.Generic;
using HarmonyLib;
using RimWorld;
using UnityEngine;
using Verse;

namespace Embergarden
{
    internal static class WeaponSwapMaterialTooltip
    {
        private const float IconSize = 22f;
        private const float RowHeight = 24f;
        private const float Padding = 6f;
        private const float Gap = 4f;
        private const float HeaderHeight = 24f;

        private static List<ThingDefCountClass> costs;
        private static int lastHoverFrame = -1;

        public static void MarkHover(List<ThingDefCountClass> costList)
        {
            if (costList.NullOrEmpty())
            {
                Clear();
                return;
            }
            costs = costList;
            lastHoverFrame = Time.frameCount;
        }

        public static void Clear()
        {
            costs = null;
            lastHoverFrame = -1;
        }

        public static void Draw()
        {
            if (costs.NullOrEmpty() || lastHoverFrame != Time.frameCount) return;
            if (Event.current.type != EventType.Repaint) return;

            GameFont oldFont = Text.Font;
            TextAnchor oldAnchor = Text.Anchor;
            Color oldColor = GUI.color;
            Text.Font = GameFont.Small;
            Text.Anchor = TextAnchor.UpperLeft;
            GUI.color = Color.white;

            string header = "Cinder_WeaponSwapMaterials".Translate().Resolve();
            float nameWidth = 0f;
            float countWidth = 0f;
            foreach (ThingDefCountClass cost in costs)
            {
                if (cost?.thingDef == null) continue;
                nameWidth = Mathf.Max(nameWidth, Text.CalcSize(cost.thingDef.LabelCap.Resolve()).x);
                countWidth = Mathf.Max(countWidth, Text.CalcSize("x" + cost.count).x);
            }

            float rowWidth = IconSize + Gap + nameWidth + Gap + countWidth;
            float width = Mathf.Max(Text.CalcSize(header).x, rowWidth) + Padding * 2f;
            float height = Padding * 2f + HeaderHeight + costs.Count * RowHeight + 2f;
            Vector2 pos = GenUI.GetMouseAttachedWindowPos(width, height);
            Rect rect = new Rect(pos.x, pos.y, width, height);

            if (ActiveTip.TooltipBGAtlas != null)
                Widgets.DrawAtlas(rect, ActiveTip.TooltipBGAtlas);

            float x = rect.x + Padding;
            float y = rect.y + Padding;
            Widgets.Label(new Rect(x, y, rect.width - Padding * 2f, HeaderHeight), header);
            y += HeaderHeight;

            Map map = Find.CurrentMap;
            foreach (ThingDefCountClass cost in costs)
            {
                if (cost?.thingDef == null) continue;
                Widgets.ThingIcon(new Rect(x, y + 1f, IconSize, IconSize), cost.thingDef);
                Widgets.Label(new Rect(x + IconSize + Gap, y + 1f, nameWidth + 4f, RowHeight),
                    cost.thingDef.LabelCap);

                int available = map?.resourceCounter?.GetCount(cost.thingDef) ?? cost.count;
                GUI.color = available < cost.count ? Color.red : Color.white;
                Widgets.Label(new Rect(rect.xMax - Padding - countWidth - 2f, y + 1f, countWidth + 4f, RowHeight),
                    "x" + cost.count);
                GUI.color = Color.white;
                y += RowHeight;
            }

            Text.Font = oldFont;
            Text.Anchor = oldAnchor;
            GUI.color = oldColor;
        }
    }

    [HarmonyPatch(typeof(UIRoot_Play), nameof(UIRoot_Play.UIRootOnGUI))]
    internal static class Patch_UIRootPlay_WeaponSwapMaterialTooltip
    {
        private static void Postfix()
        {
            WeaponSwapMaterialTooltip.Draw();
        }
    }
}
