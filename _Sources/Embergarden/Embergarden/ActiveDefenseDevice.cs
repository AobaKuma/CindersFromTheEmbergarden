using System.Collections.Generic;
using RimWorld;
using UnityEngine;
using Verse;

namespace Embergarden
{
    public class CompProperties_ActiveDefenseDevice : CompProperties
    {
        public float threshold = 25f;
        public float radius = 4f;
        public int durationTicks = 2500;
        public HediffDef auraHediff;
        public Color auraColor = new Color(1f, 0.82f, 0.28f, 0.45f);
        public int cooldownTicks = 20;

        public CompProperties_ActiveDefenseDevice()
        {
            compClass = typeof(CompActiveDefenseDevice);
        }
    }

    public class CompActiveDefenseDevice : ThingComp, IActiveDefenseAuraHost
    {
        public CompProperties_ActiveDefenseDevice Props =>
            (CompProperties_ActiveDefenseDevice)props;

        private int ticksRemaining;
        private int lastEffectTick = -99999;
        private MapComponent_ActiveDefenseAura registeredAura;
        private bool wasProjecting;
        private ActiveDefenseDeviceGizmo gizmo;

        public int TicksRemaining => ticksRemaining;
        public int TotalDurationTicks => Props.durationTicks;
        public float PercentFull => Props.durationTicks > 0
            ? Mathf.Clamp01((float)ticksRemaining / Props.durationTicks)
            : 0f;

        public bool CanProjectAura =>
            parent != null && parent.Spawned && !parent.Destroyed && parent.Map != null && parent.Faction != null;

        public float ActiveModeThreshold => Props.threshold;
        public float ActiveModeAuraRadius => Props.radius;
        public HediffDef ActiveModeAuraHediff => Props.auraHediff;
        public Color ActiveModeAuraColor => Props.auraColor;

        public override void PostPostMake()
        {
            base.PostPostMake();
            ticksRemaining = Props.durationTicks;
        }

        public override void PostExposeData()
        {
            base.PostExposeData();
            Scribe_Values.Look(ref ticksRemaining, "ticksRemaining", Props.durationTicks, false);
            Scribe_Values.Look(ref lastEffectTick, "lastEffectTick", -99999, false);
        }

        public override void PostSpawnSetup(bool respawningAfterLoad)
        {
            base.PostSpawnSetup(respawningAfterLoad);
            if (!respawningAfterLoad)
            {
                ticksRemaining = Props.durationTicks;
            }
            UpdateAuraRegistration(syncImmediately: true);
        }

        public override void CompTick()
        {
            base.CompTick();
            if (parent == null)
            {
                return;
            }

            if (!wasProjecting)
            {
                UpdateAuraRegistration(syncImmediately: true);
            }
            else if (Find.TickManager.TicksGame % MapComponent_ActiveDefenseAura.SyncIntervalTicks == 0)
            {
                UpdateAuraRegistration();
            }

            if (ticksRemaining > 0)
            {
                ticksRemaining--;
            }
            if (ticksRemaining <= 0)
            {
                UnregisterAura();
                parent.Destroy(DestroyMode.Vanish);
            }
        }

        public override IEnumerable<Gizmo> CompGetGizmosExtra()
        {
            if (parent != null && parent.Faction == Faction.OfPlayer &&
                Find.Selector.SingleSelectedThing == parent)
            {
                if (gizmo == null)
                {
                    gizmo = new ActiveDefenseDeviceGizmo(this) { Order = -100f };
                }
                yield return gizmo;
            }
        }

        public override void PostDeSpawn(Map map, DestroyMode mode = DestroyMode.Vanish)
        {
            UnregisterAura();
            base.PostDeSpawn(map, mode);
        }

        public override void PostDestroy(DestroyMode mode, Map previousMap)
        {
            UnregisterAura();
            base.PostDestroy(mode, previousMap);
        }

        internal void UpdateAuraRegistration(bool syncImmediately = false)
        {
            if (parent == null || !parent.Spawned || parent.Destroyed || parent.Map == null || parent.Faction == null)
            {
                UnregisterAura();
                return;
            }

            Map auraMap = parent.Map;
            if (registeredAura?.map != auraMap || registeredAura?.IsLive == false)
            {
                UnregisterAura();
                registeredAura = MapComponent_ActiveDefenseAura.GetFor(auraMap);
            }

            if (registeredAura == null)
            {
                return;
            }

            if (!wasProjecting)
            {
                wasProjecting = true;
                registeredAura.UpdateHostProjection(parent, this, true, syncImmediately);
            }
        }

        private void UnregisterAura()
        {
            var previous = registeredAura;
            bool wasActive = wasProjecting;
            registeredAura = null;
            wasProjecting = false;
            if (previous != null && wasActive)
            {
                previous.UpdateHostProjection(parent, this, false, true);
            }
        }

        public bool CanInterceptFor(Pawn target, in DamageInfo dinfo, float threshold, out bool areaDamage,
            float? amountOverride = null)
        {
            bool projectileContext = ActiveDefenseProjectileContext.TryGetTotalDamage(
                target, out float projectileTotal);
            float amount = amountOverride ?? (projectileContext ? projectileTotal : dinfo.Amount);
            return HediffComp_ActiveDefenseSystem.CanInterceptDamage(in dinfo, threshold, out areaDamage,
                amount, projectileContext);
        }

        public bool ExecuteIntercept(Pawn target, in DamageInfo dinfo, bool areaDamage)
        {
            HediffComp_ActiveDefenseSystem.TrySpawnVisualBlast(target, in dinfo, areaDamage,
                ref lastEffectTick, Props.cooldownTicks);
            return true;
        }

        public void OnPrunedFromAura(Map map)
        {
            wasProjecting = false;
        }

        public void OnAuraMapReleased(MapComponent_ActiveDefenseAura auraMap)
        {
            if (ReferenceEquals(registeredAura, auraMap))
            {
                registeredAura = null;
                wasProjecting = false;
            }
        }
    }

    [StaticConstructorOnStartup]
    internal sealed class ActiveDefenseDeviceGizmo : Gizmo
    {
        private const float Width = 160f;
        private const int BarThresholdTickInterval = 2500;

        private static readonly Texture2D BarTex =
            SolidColorMaterials.NewSolidColorTexture(new Color32(254, 216, 130, byte.MaxValue));
        private static readonly Texture2D EmptyBarTex =
            SolidColorMaterials.NewSolidColorTexture(GenUI.FillableBar_Empty);

        private readonly CompActiveDefenseDevice device;

        public ActiveDefenseDeviceGizmo(CompActiveDefenseDevice device)
        {
            this.device = device;
        }

        public override float GetWidth(float maxWidth) => Width;

        public override GizmoResult GizmoOnGUI(Vector2 topLeft, float maxWidth, GizmoRenderParms parms)
        {
            Rect rect = new Rect(topLeft.x, topLeft.y, GetWidth(maxWidth), 75f);
            Rect rect2 = rect.ContractedBy(10f);
            Widgets.DrawWindowBackground(rect);

            string label = "Cinder_ScorchedVeilRemainingTime".Translate();
            Rect labelRect = new Rect(rect2.x, rect2.y, rect2.width, Text.CalcHeight(label, rect2.width) + 8f);
            Text.Font = GameFont.Small;
            Widgets.Label(labelRect, label);

            Rect barRect = new Rect(rect2.x, labelRect.yMax, rect2.width, rect2.height - labelRect.height);
            Widgets.FillableBar(barRect, device.PercentFull, BarTex, EmptyBarTex, doBorder: true);

            int duration = device.TotalDurationTicks;
            for (int threshold = BarThresholdTickInterval; threshold < duration; threshold += BarThresholdTickInterval)
            {
                DrawBarThreshold(barRect, (float)threshold / duration);
            }

            Text.Anchor = TextAnchor.MiddleCenter;
            Widgets.Label(barRect, Mathf.CeilToInt((float)device.TicksRemaining / BarThresholdTickInterval)
                .ToString() + "LetterHour".Translate());
            Text.Anchor = TextAnchor.UpperLeft;

            string tooltip = "Cinder_ScorchedVeilRemainingTimeTip".Translate();
            TooltipHandler.TipRegion(rect2, () => tooltip,
                Gen.HashCombineInt(device.GetHashCode(), 34242369));
            return new GizmoResult(GizmoState.Clear);
        }

        private static void DrawBarThreshold(Rect barRect, float percent)
        {
            GUI.DrawTexture(new Rect
            {
                x = barRect.x + 3f + (barRect.width - 8f) * percent,
                y = barRect.y + barRect.height - 9f,
                width = 2f,
                height = 6f
            }, BaseContent.BlackTex);
        }
    }
}
