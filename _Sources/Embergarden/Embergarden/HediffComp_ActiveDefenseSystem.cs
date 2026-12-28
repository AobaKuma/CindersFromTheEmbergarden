using RimWorld;
using UnityEngine;
using Verse;

namespace Embergarden
{
    /// <summary>
    /// The primary damage event is absorbed before the normal damage worker runs.
    /// Only the visual blast is rate-limited; the damage immunity itself stays active.
    /// </summary>
    public class HediffComp_ActiveDefenseSystem : HediffComp_PreApplyDamage, IActiveDefenseAuraHost
    {
        // The requested blast diameter is 1 cell, so the explosion radius is 0.5 cells.
        private const float ExplosionVisualRadius = 0.5f;
        private const float ExplosionOffsetDistance = 4f;

        private int lastEffectTick = -99999;
        private bool wasProjectingAura;
        private bool lastActiveModeOn;
        private MapComponent_ActiveDefenseAura registeredAura;
        private bool lastSpawned;
        private bool lastDowned;
        private Faction lastFaction;
        private int nextAuraCheckTick;
        private float cachedTipThreshold;
        private LoadedLanguage cachedTipLanguage;
        private string cachedTipText;

        private HediffCompProperties_ActiveDefenseSystem Props => (HediffCompProperties_ActiveDefenseSystem)props;

        internal bool IsActiveModeOn =>
            Props.activeModeHediff != null &&
            parent.pawn?.health?.hediffSet?.HasHediff(Props.activeModeHediff) == true;

        internal bool CanProjectAura => HasProjectionState(parent.pawn) && IsActiveModeOn;

        private bool HasProjectionState(Pawn host) =>
            ActiveModeAuraRadius > 0f && host != null && host.Spawned && !host.Destroyed &&
            !host.Dead && !host.Downed && host.Map != null && host.Faction != null;

        internal float ActiveModeThreshold => Props.activeModeThreshold;
        internal float ActiveModeAuraRadius => Props.activeModeAuraRadius;
        internal HediffDef ActiveModeAuraHediff => Props.activeModeAuraHediff;
        internal Color ActiveModeAuraColor => Props.activeModeAuraColor;

        internal bool UsesActiveModeHediff(HediffDef def) => Props.activeModeHediff == def;

        internal float EffectiveThreshold => IsActiveModeOn ? ActiveModeThreshold : Props.threshold;

        public override int AbsorbPriority => 1000;

        public override string CompTipStringExtra =>
            ActiveDefenseAuraUtility.GetThresholdTip(EffectiveThreshold, ref cachedTipThreshold,
                ref cachedTipLanguage, ref cachedTipText);

        public override void CompExposeData()
        {
            base.CompExposeData();
            Scribe_Values.Look(ref lastEffectTick, "lastEffectTick", -99999);
        }

        public override void CompPostTick(ref float severityAdjustment)
        {
            base.CompPostTick(ref severityAdjustment);
            Pawn host = parent.pawn;
            int tick = Find.TickManager.TicksGame;
            if (host.Spawned != lastSpawned || host.Downed != lastDowned || host.Map != registeredAura?.map ||
                host.Faction != lastFaction || tick >= nextAuraCheckTick)
            {
                nextAuraCheckTick = tick + MapComponent_ActiveDefenseAura.SyncIntervalTicks;
                UpdateAuraRegistration();
            }
        }

        public override void CompPostMake()
        {
            base.CompPostMake();
            if (parent.pawn?.health?.hediffSet?.hediffs.Contains(parent) == true)
            {
                UpdateAuraRegistration(syncImmediately: true);
            }
        }

        public override void CompPostPostAdd(DamageInfo? dinfo)
        {
            base.CompPostPostAdd(dinfo);
            UpdateAuraRegistration(syncImmediately: true);
        }

        public override void CompPostPostRemoved()
        {
            base.CompPostPostRemoved();
            UnregisterAura();
        }

        public override void Notify_PawnDied(DamageInfo? dinfo, Hediff culprit = null)
        {
            base.Notify_PawnDied(dinfo, culprit);
            UnregisterAura();
        }

        internal void UpdateAuraRegistration(bool syncImmediately = false)
        {
            Pawn host = parent.pawn;
            lastSpawned = host.Spawned;
            lastDowned = host.Downed;
            bool factionChanged = lastFaction != host.Faction;
            lastFaction = host.Faction;
            Map auraMap = lastSpawned && !host.Dead && !host.Destroyed ? host.Map : null;
            if (registeredAura?.map != auraMap || registeredAura?.IsLive == false)
            {
                UnregisterAura();
                registeredAura = MapComponent_ActiveDefenseAura.GetFor(auraMap);
                registeredAura?.RegisterAps(host, this);
            }

            if (registeredAura == null)
            {
                return;
            }

            bool activeModeOn = IsActiveModeOn;
            bool projecting = activeModeOn && HasProjectionState(host);
            if (wasProjectingAura != projecting || lastActiveModeOn != activeModeOn || (projecting && factionChanged))
            {
                wasProjectingAura = projecting;
                lastActiveModeOn = activeModeOn;
                registeredAura.UpdateHostProjection(host, this, projecting, syncImmediately || !projecting || factionChanged);
            }
        }

        private void UnregisterAura()
        {
            var previous = registeredAura;
            registeredAura = null;
            wasProjectingAura = false;
            lastActiveModeOn = false;
            previous?.UnregisterAps(parent.pawn, this);
        }

        internal void OnPrunedFromAura(Map map)
        {
            if (registeredAura?.map == map)
            {
                wasProjectingAura = false;
                lastActiveModeOn = false;
            }
        }

        internal void OnAuraMapReleased(MapComponent_ActiveDefenseAura auraMap)
        {
            if (registeredAura == auraMap)
            {
                registeredAura = null;
                wasProjectingAura = false;
                lastActiveModeOn = false;
            }
        }

        public override void PreApplyDamage(ref DamageInfo dinfo, out bool absorbed)
        {
            absorbed = TryInterceptFor(parent.pawn, in dinfo, EffectiveThreshold);
        }

        internal bool CanInterceptFor(Pawn target, in DamageInfo dinfo, float threshold, out bool areaDamage,
            float? amountOverride = null)
        {
            areaDamage = false;
            // Vanilla style rebalance: APS does not intercept at all while outside
            // active mode. Only the active-mode threshold is allowed to intercept.
            if (CinderMod.settings != null && (CinderMod.Nerf || CinderMod.RealityStabilizer) && !IsActiveModeOn)
            {
                return false;
            }

            bool projectileContext = ActiveDefenseProjectileContext.TryGetTotalDamage(
                target, out float projectileTotal);
            float amount = amountOverride ?? (projectileContext ? projectileTotal : dinfo.Amount);
            return CanInterceptDamage(in dinfo, threshold, out areaDamage,
                amount, projectileContext);
        }

        internal static bool CanInterceptDamage(in DamageInfo dinfo, float threshold, out bool areaDamage)
        {
            return CanInterceptDamage(in dinfo, threshold, out areaDamage, dinfo.Amount, false);
        }

        internal static bool CanInterceptDamage(in DamageInfo dinfo, float threshold, out bool areaDamage,
            float thresholdAmount, bool ignoreHealthCheck)
        {
            areaDamage = false;
            if (thresholdAmount < threshold || dinfo.Def == null ||
                (!ignoreHealthCheck && !dinfo.Def.harmsHealth))
            {
                return false;
            }

            // Damage clearly applied by a melee attack is deliberately outside
            // APS's interception scope; polymer activation handles that pathway.
            if (PolymerActivationMeleeContext.IsActive || dinfo.Tool != null)
            {
                return false;
            }

            areaDamage = ActiveDefenseExplosionContext.IsActive || dinfo.Def.isExplosive;

            // APS is the catch-all layer for non-melee damage: it does not filter
            // by source or damage type. Friendly-faction, source-less, and direct
            // damage all pass the same threshold check.
            return true;
        }

        internal bool TryInterceptFor(Pawn target, in DamageInfo dinfo, float threshold,
            float? amountOverride = null)
        {
            if (!CanInterceptFor(target, in dinfo, threshold, out bool areaDamage, amountOverride))
            {
                return false;
            }

            return ExecuteIntercept(target, in dinfo, areaDamage);
        }

        internal bool ExecuteIntercept(Pawn target, in DamageInfo dinfo, bool areaDamage)
        {
            TrySpawnVisualBlast(target, in dinfo, areaDamage, ref lastEffectTick, Props.cooldownTicks);
            return true;
        }

        internal static void TrySpawnVisualBlast(Pawn target, in DamageInfo dinfo, bool areaDamage,
            ref int lastEffectTick, int cooldownTicks)
        {
            if (!target.Spawned || target.Map == null)
            {
                return;
            }

            int tick = Find.TickManager.TicksGame;
            if (tick - lastEffectTick < cooldownTicks)
            {
                return;
            }
            lastEffectTick = tick;

            SpawnVisualBlast(target.Map, target.Position, VisualBlastAngle(in dinfo, areaDamage));
        }

        bool IActiveDefenseAuraHost.CanProjectAura => CanProjectAura;
        float IActiveDefenseAuraHost.ActiveModeThreshold => ActiveModeThreshold;
        float IActiveDefenseAuraHost.ActiveModeAuraRadius => ActiveModeAuraRadius;
        HediffDef IActiveDefenseAuraHost.ActiveModeAuraHediff => ActiveModeAuraHediff;
        Color IActiveDefenseAuraHost.ActiveModeAuraColor => ActiveModeAuraColor;

        bool IActiveDefenseAuraHost.CanInterceptFor(Pawn target, in DamageInfo dinfo, float threshold,
            out bool areaDamage, float? amountOverride) =>
            CanInterceptFor(target, in dinfo, threshold, out areaDamage, amountOverride);

        bool IActiveDefenseAuraHost.ExecuteIntercept(Pawn target, in DamageInfo dinfo, bool areaDamage) =>
            ExecuteIntercept(target, in dinfo, areaDamage);

        void IActiveDefenseAuraHost.OnPrunedFromAura(Map map) => OnPrunedFromAura(map);

        void IActiveDefenseAuraHost.OnAuraMapReleased(MapComponent_ActiveDefenseAura auraMap) =>
            OnAuraMapReleased(auraMap);

        private static float VisualBlastAngle(in DamageInfo dinfo, bool areaDamage)
        {
            // DamageInfo.Angle for a direct projectile points along its travel
            // direction (from the attacker toward the Stilt). The blast belongs on
            // the attacker-facing side, so reverse that direct angle. Area damage
            // uses a random direction, as does direct damage without an angle.
            float angle = areaDamage ? Rand.Range(0f, 360f) : dinfo.Angle;
            if (angle < 0f)
            {
                angle = Rand.Range(0f, 360f);
            }
            else if (!areaDamage)
            {
                angle += 180f;
                if (angle >= 360f)
                {
                    angle -= 360f;
                }
            }

            return angle;
        }

        private static void SpawnVisualBlast(Map map, IntVec3 source, float angle)
        {
            Vector3 direction = Quaternion.Euler(0f, angle, 0f) * Vector3.forward;
            IntVec3 center = (source + (direction * ExplosionOffsetDistance).ToIntVec3()).ClampInsideMap(map);

            FleckMaker.Static(center, map, FleckDefOf.ExplosionFlash, ExplosionVisualRadius * 6f);

            Vector3 centerVector = center.ToVector3Shifted();
            for (int i = 0; i < 4; i++)
            {
                FleckMaker.ThrowSmoke(
                    centerVector + Gen.RandomHorizontalVector(ExplosionVisualRadius * 0.7f),
                    map,
                    ExplosionVisualRadius * 0.6f);
            }

            FleckDef explosionFleck = DamageDefOf.Bomb.explosionCellFleck;
            if (explosionFleck != null)
            {
                FleckMaker.ThrowExplosionCell(center, map, explosionFleck, DamageDefOf.Bomb.explosionColorCenter);
            }
        }
    }

    public class HediffCompProperties_ActiveDefenseSystem : HediffCompProperties
    {
        public static readonly Color DefaultAuraColor = new Color(1.00f, 0.82f, 0.28f, 0.45f);

        public float threshold = 801f;

        // Only throttles the visual blast. Damage absorption is not gated by this value.
        public int cooldownTicks = 60;

        // While this hediff is present, the active-defense threshold is temporarily
        // replaced by activeModeThreshold.
        public HediffDef activeModeHediff;
        public float activeModeThreshold = 25f;
        public float activeModeAuraRadius = 10f;
        public HediffDef activeModeAuraHediff;
        public Color activeModeAuraColor = DefaultAuraColor;

        public HediffCompProperties_ActiveDefenseSystem()
        {
            compClass = typeof(HediffComp_ActiveDefenseSystem);
        }
    }
}
