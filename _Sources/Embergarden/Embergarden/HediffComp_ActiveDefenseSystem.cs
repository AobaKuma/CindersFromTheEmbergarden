using RimWorld;
using UnityEngine;
using Verse;

namespace Embergarden
{
    /// <summary>
    /// The primary damage event is absorbed before the normal damage worker runs.
    /// Only the visual blast is rate-limited; the damage immunity itself stays active.
    /// </summary>
    public class HediffComp_ActiveDefenseSystem : HediffComp_PreApplyDamage
    {
        // The requested blast diameter is 1 cell, so the explosion radius is 0.5 cells.
        private const float ExplosionVisualRadius = 0.5f;
        private const float ExplosionOffsetDistance = 4f;

        private int lastEffectTick = -99999;

        private HediffCompProperties_ActiveDefenseSystem Props => (HediffCompProperties_ActiveDefenseSystem)props;

        private float EffectiveThreshold
        {
            get
            {
                HediffDef activeMode = Props.activeModeHediff;
                Pawn pawn = parent.pawn;
                if (activeMode != null && pawn?.health?.hediffSet != null &&
                    pawn.health.hediffSet.HasHediff(activeMode))
                {
                    return Props.activeModeThreshold;
                }
                return Props.threshold;
            }
        }

        public override int AbsorbPriority => 1000;

        public override string CompTipStringExtra =>
            "Cinder_ActiveDefenseSystem_ThresholdInfo".Translate(EffectiveThreshold.ToString("0.##"));

        public override void CompExposeData()
        {
            base.CompExposeData();
            Scribe_Values.Look(ref lastEffectTick, "lastEffectTick", -99999);
        }

        public override void PreApplyDamage(ref DamageInfo dinfo, out bool absorbed)
        {
            base.PreApplyDamage(ref dinfo, out absorbed);

            if (dinfo.Amount < EffectiveThreshold || dinfo.Def == null || !dinfo.Def.harmsHealth)
            {
                return;
            }

            bool areaDamage = ActiveDefenseExplosionContext.IsActive || dinfo.Def.isExplosive;
            bool directRangedDamage = !areaDamage && dinfo.Def.isRanged;
            if (!areaDamage && !directRangedDamage)
            {
                return;
            }

            Thing instigator = dinfo.Instigator;

            // A projectile normally has no faction of its own, and the secondary
            // explosion of a projectile is attributed to that projectile instead of
            // its launcher. Resolve the launcher when possible.
            if (instigator is Projectile projectile && projectile.Launcher != null)
            {
                instigator = projectile.Launcher;
            }

            if (areaDamage)
            {
                // Source-less area damage (for example, an explosion whose source is
                // missing or factionless) is still in the active defense system's
                // interception scope. Only reject area damage with a known,
                // non-hostile source.
                if (instigator != null && instigator.Faction != null &&
                    !instigator.HostileTo(parent.pawn))
                {
                    return;
                }
            }
            else if (instigator == null || !instigator.HostileTo(parent.pawn))
            {
                return;
            }

            absorbed = true;

            Pawn pawn = parent.pawn;
            if (!pawn.Spawned)
            {
                return;
            }

            int tick = Find.TickManager.TicksGame;
            if (tick - lastEffectTick < Props.cooldownTicks)
            {
                return;
            }
            lastEffectTick = tick;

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

            SpawnVisualBlast(pawn.Map, pawn.Position, angle);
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
        public float threshold = 801f;

        // Only throttles the visual blast. Damage absorption is not gated by this value.
        public int cooldownTicks = 60;

        // While this hediff is present, the active-defense threshold is temporarily
        // replaced by activeModeThreshold.
        public HediffDef activeModeHediff;
        public float activeModeThreshold = 25f;

        public HediffCompProperties_ActiveDefenseSystem()
        {
            compClass = typeof(HediffComp_ActiveDefenseSystem);
        }
    }
}
