using System.Collections.Generic;
using RimWorld;
using UnityEngine;
using Verse;

namespace Embergarden
{
    public class ConeScatterExtension : DefModExtension
    {
        public SimpleCurve stunTicksByRadius;
        public float bodySizeLimit;
        public int knockbackDistance;
    }

    public class DamageWorker_ConeScatter : DamageWorker_AddInjury
    {
        protected override void ExplosionDamageThing(Explosion explosion, Thing victim,
            List<Thing> damagedThings, List<Thing> ignoredThings, IntVec3 hitCell)
        {
            // Both cone callers provide their ignored caster; keep native per-explosion deduplication.
            bool alreadyAffected = damagedThings.Contains(victim) || ignoredThings.Contains(victim);
            base.ExplosionDamageThing(explosion, victim, damagedThings, ignoredThings, hitCell);
            if (!alreadyAffected && victim is Pawn pawn && !pawn.Dead && pawn.Spawned)
            {
                ConeScatterExtension ext = def.GetModExtension<ConeScatterExtension>();
                int stunTicks = Mathf.RoundToInt(ext.stunTicksByRadius.Evaluate(explosion.radius));
                if (stunTicks == 0) return;
                pawn.stances.stunner.StunFor(stunTicks, explosion.instigator);
                if (pawn.BodySize <= ext.bodySizeLimit)
                {
                    IntVec3 start = pawn.Position;
                    IntVec3 destination = start;
                    Vector3 direction = (pawn.Position - explosion.Position).ToVector3().normalized;
                    for (int distance = 1; distance <= ext.knockbackDistance; distance++)
                    {
                        IntVec3 cell = (start.ToVector3Shifted() + direction * distance).ToIntVec3();
                        if (!cell.InBounds(pawn.Map) || !cell.Walkable(pawn.Map)
                            || cell.GetFirstPawn(pawn.Map) != null
                            || !GenSight.LineOfSight(destination, cell, pawn.Map, skipFirstCell: true)) break;
                        destination = cell;
                    }
                    if (destination != start)
                    {
                        // Resolve normal damage above, and retain a spawned/map-targetable pawn.
                        // The real position changes once; only its displayed position slides.
                        Map map = pawn.Map;
                        Vector3 visualStart = pawn.DrawPos;
                        pawn.Position = destination;
                        pawn.Notify_Teleported();
                        map.GetComponent<MapComponent_CinderKnockback>().Start(pawn, visualStart);
                    }
                }
            }
        }
    }
}
