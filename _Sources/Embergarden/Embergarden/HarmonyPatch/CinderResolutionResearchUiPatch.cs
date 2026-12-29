using HarmonyLib;
using RimWorld;
using UnityEngine;
using Verse;

namespace Embergarden
{
    [StaticConstructorOnStartup]
    [HarmonyPatch(typeof(Window), "ExtraOnGUI")]
    public static class CinderResolutionResearchUiPatch
    {
        private static Texture2D goldFillTexture;

        private static Texture2D GoldFillTexture
        {
            get
            {
                if (goldFillTexture == null)
                {
                    goldFillTexture = SolidColorMaterials.NewSolidColorTexture(
                        new Color(0.90f, 0.76f, 0.42f, 1f));
                }

                return goldFillTexture;
            }
        }

        private static void Postfix(Window __instance)
        {
            if (!(__instance is MainTabWindow_Research researchWindow))
            {
                return;
            }

            CompCinderResolution comp = FindActiveResolution();
            if (comp == null || comp.CurrentProject == null)
            {
                return;
            }

            Rect barRect = new Rect(
                researchWindow.windowRect.xMax - 550f,
                researchWindow.windowRect.y - 28f,
                330f,
                24f);
            if (barRect.x < 280f || barRect.y < 0f)
            {
                return;
            }

            Widgets.DrawMenuSection(barRect);
            Rect fillRect = barRect.ContractedBy(3f);
            Widgets.FillableBar(fillRect, comp.CurrentProject.ProgressPercent, GoldFillTexture);
            TextAnchor anchor = Text.Anchor;
            Text.Anchor = TextAnchor.MiddleCenter;
            Widgets.Label(fillRect,
                "Cinder_Resolution_ResearchBar".Translate(
                    comp.CurrentProject.LabelCap,
                    comp.CurrentProject.ProgressPercent.ToString("P1")).ToString());
            Text.Anchor = anchor;
        }

        private static CompCinderResolution FindActiveResolution()
        {
            foreach (Map map in Find.Maps)
            {
                foreach (Thing thing in map.listerThings.ThingsOfDef(Cider_DefOf.Cinder_Resolution))
                {
                    CompCinderResolution comp = thing.TryGetComp<CompCinderResolution>();
                    if (comp != null && comp.AutoInvestigation)
                    {
                        return comp;
                    }
                }
            }

            return null;
        }
    }
}
