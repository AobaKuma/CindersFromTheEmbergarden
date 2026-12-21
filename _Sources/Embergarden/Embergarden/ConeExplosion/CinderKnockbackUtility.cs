using System.Collections.Generic;
using RimWorld;
using UnityEngine;
using Verse;

namespace Embergarden
{
    public static class CinderKnockbackUtility
    {
        public static void ApplyKnockbackAndStun(Pawn victim, IntVec3 origin, Thing instigator,
            int stunTicks, int knockbackDistance, float maxBodySize = 0f)
        {
            if (victim == null || victim.Dead || !victim.Spawned || victim.Map == null) return;

            if (stunTicks > 0)
                victim.stances?.stunner?.StunFor(stunTicks, instigator);

            bool canKnockBack = knockbackDistance > 0 && (maxBodySize <= 0f || victim.BodySize <= maxBodySize);
            if (!canKnockBack) return;

            Map map = victim.Map;
            IntVec3 destination = FindDestination(victim.Position, origin, map, knockbackDistance);
            if (destination == victim.Position) return;

            Vector3 visualStart = victim.DrawPos;
            victim.Position = destination;
            victim.Notify_Teleported();
            map.GetComponent<MapComponent_CinderKnockback>()?.Start(victim, visualStart);
        }

        internal static List<Pawn> CollectPawns(Map map, IEnumerable<IntVec3> cells, Pawn excluded,
            bool hostileOnly = false)
        {
            var pawns = new List<Pawn>();
            var seen = new HashSet<Pawn>();
            foreach (IntVec3 cell in cells)
            {
                if (!cell.InBounds(map)) continue;
                foreach (Thing thing in cell.GetThingList(map))
                {
                    if (thing is Pawn pawn && pawn != excluded && !pawn.Dead
                        && (!hostileOnly || pawn.HostileTo(excluded)) && seen.Add(pawn))
                        pawns.Add(pawn);
                }
            }
            return pawns;
        }

        private static IntVec3 FindDestination(IntVec3 start, IntVec3 origin, Map map, int maxDistance)
        {
            IntVec3 offset = start == origin ? GenAdj.AdjacentCells[Rand.Range(0, GenAdj.AdjacentCells.Length)]
                : start - origin;
            Vector3 direction = offset.ToVector3().normalized;
            Vector3 center = start.ToVector3Shifted();
            IntVec3 destination = start;
            for (int distance = 1; distance <= maxDistance; distance++)
            {
                IntVec3 cell = (center + direction * distance).ToIntVec3();
                if (cell == destination) continue;
                if (!cell.InBounds(map) || !cell.Walkable(map) || cell.GetFirstPawn(map) != null
                    || !GenSight.LineOfSight(destination, cell, map, skipFirstCell: true)) break;
                destination = cell;
            }
            return destination;
        }
    }
}
