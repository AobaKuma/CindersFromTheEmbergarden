using RimWorld;
using System.Diagnostics;
using UnityEngine;
using Verse;
using Verse.AI;
using static RimWorld.Sketch;

namespace Embergarden
{
    public class Setting : ModSettings
    {
        public bool CommaEyes = false, Nerf = false, RealityStabilizer = false;
        public float DamageScalePercent = 80f;

        public override void ExposeData()
        {
            Scribe_Values.Look(ref CommaEyes, "CommaEyes");
            Scribe_Values.Look(ref Nerf, "Nerf");
            Scribe_Values.Look(ref RealityStabilizer, "RealityStabilizer");
            Scribe_Values.Look(ref DamageScalePercent, "DamageScalePercent", 80f);
            DamageScalePercent = Mathf.Clamp(Mathf.Round(DamageScalePercent), 50f, 100f);
        }
    }

    public class CinderMod : Mod
    {
        public static Setting settings;
        public static ModContentPack ContentPack { get; private set; }
        public static bool CommaEyes => settings.CommaEyes;
        public static bool Nerf => settings.Nerf;
        public static bool RealityStabilizer => settings != null && settings.RealityStabilizer;

        private static bool? combatExtendedActive;

        public static bool CombatExtendedActive
        {
            get
            {
                if (!combatExtendedActive.HasValue)
                {
                    combatExtendedActive = ModLister.GetActiveModWithIdentifier("CETeam.CombatExtended", true) != null
                        || ModLister.GetActiveModWithIdentifier("CETeam.CombatExtended_steam", true) != null;
                }

                return combatExtendedActive.Value;
            }
        }

        public CinderMod(ModContentPack content) : base(content)
        {
            ContentPack = content;
            settings = GetSettings<Setting>();
        }

        public override void DoSettingsWindowContents(Rect inRect)
        {
            base.DoSettingsWindowContents(inRect);
            Listing_Standard listing_Standard = new Listing_Standard();
            listing_Standard.ColumnWidth = (inRect.width - 17f) / 2f;
            listing_Standard.Begin(inRect);
            Text.Font = GameFont.Small;
            listing_Standard.GapLine();
            listing_Standard.CheckboxLabeled("Cinder_CommaEyesLabel".Translate(), ref settings.CommaEyes, "Cinder_CommaEyesDesc".Translate());
            listing_Standard.CheckboxLabeled("Cinder_NerfLabel".Translate(), ref settings.Nerf, "Cinder_NerfDesc".Translate());
            listing_Standard.CheckboxLabeled("Cinder_RealityStabilizerLabel".Translate(), ref settings.RealityStabilizer, "Cinder_RealityStabilizerDesc".Translate());
            if (settings.Nerf)
            {
                listing_Standard.Gap(4f);
                Rect row = listing_Standard.GetRect(30f);
                string label = "Cinder_DamageScaleLabel".Translate();
                label += ": " + Mathf.RoundToInt(settings.DamageScalePercent) + "%";
                Text.Anchor = TextAnchor.MiddleLeft;
                Widgets.Label(row.LeftPart(0.6f), label);
                Text.Anchor = TextAnchor.UpperLeft;
                settings.DamageScalePercent = Mathf.Round(Widgets.HorizontalSlider(row.RightPart(0.4f), settings.DamageScalePercent, 50f, 100f, middleAlignment: true));
                TooltipHandler.TipRegion(row, "Cinder_DamageScaleDesc".Translate());
            }
            if (Prefs.DevMode)
            {
                listing_Standard.GapLine();
                if (listing_Standard.ButtonTextLabeled("Cinder_DevTestLabel".Translate(), "Cinder_DevTestButton".Translate()))
                {
                    CinderDeclarationTestUtility.PrepareAndOpenNaming();
                }
            }
            listing_Standard.End();
        }
        public override string SettingsCategory()
        {
            return "Cinder_Setting".Translate();
        }
    }
}
