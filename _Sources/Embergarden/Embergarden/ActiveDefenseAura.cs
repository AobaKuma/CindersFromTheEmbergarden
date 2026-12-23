using System.Collections.Generic;
using RimWorld;
using RimWorld.Planet;
using UnityEngine;
using Verse;

namespace Embergarden
{
    public class MapComponent_ActiveDefenseAura : MapComponent
    {
        private readonly Dictionary<Pawn, HediffComp_ActiveDefenseSystem> activeHosts =
            new Dictionary<Pawn, HediffComp_ActiveDefenseSystem>();
        private readonly HashSet<Pawn> trackedBuffedPawns = new HashSet<Pawn>();
        private readonly HashSet<Pawn> coveredNow = new HashSet<Pawn>();
        private readonly List<Pawn> pendingRemoval = new List<Pawn>();

        public MapComponent_ActiveDefenseAura(Map map) : base(map)
        {
        }

        internal bool HasActiveHosts => activeHosts.Count > 0;

        public override void FinalizeInit()
        {
            base.FinalizeInit();
            foreach (Pawn pawn in map.mapPawns.AllPawnsSpawned)
            {
                ActiveDefenseAuraUtility.GetSelfActiveDefenseMode(pawn)?.UpdateAuraRegistration();
                if (ActiveDefenseAuraUtility.HasAuraBuff(pawn))
                {
                    trackedBuffedPawns.Add(pawn);
                }
            }
            SyncAllyBuffs();
        }

        internal void RegisterActiveHost(Pawn host, HediffComp_ActiveDefenseSystem comp, bool syncImmediately = false)
        {
            activeHosts[host] = comp;
            if (syncImmediately)
            {
                SyncAllyBuffs();
            }
        }

        internal void NotifyHostDeactivated(Pawn host)
        {
            if (activeHosts.Remove(host))
            {
                SyncAllyBuffs();
            }
        }

        public override void MapComponentTick()
        {
            if (activeHosts.Count == 0 && trackedBuffedPawns.Count == 0)
            {
                return;
            }

            PruneInactiveHosts();
            SyncAllyBuffs();
        }

        private void PruneInactiveHosts()
        {
            pendingRemoval.Clear();
            foreach (var entry in activeHosts)
            {
                if (!IsActiveOnMap(entry.Key, entry.Value))
                {
                    pendingRemoval.Add(entry.Key);
                }
            }

            foreach (Pawn host in pendingRemoval)
            {
                activeHosts.Remove(host);
            }
            pendingRemoval.Clear();
        }

        private void SyncAllyBuffs()
        {
            coveredNow.Clear();
            foreach (var entry in activeHosts)
            {
                if (IsActiveOnMap(entry.Key, entry.Value) && entry.Value.ActiveModeAuraHediff != null)
                {
                    ApplyAllyBuffs(entry.Key, entry.Value);
                }
            }
            RemoveUncoveredBuffs();
        }

        private void ApplyAllyBuffs(Pawn host, HediffComp_ActiveDefenseSystem comp)
        {
            HediffDef buffDef = comp.ActiveModeAuraHediff;
            foreach (Pawn ally in map.mapPawns.SpawnedPawnsInFaction(host.Faction))
            {
                HediffSet hediffSet = ally.health?.hediffSet;
                if (ally == host || !ally.Spawned || ally.Dead || hediffSet == null ||
                    !ally.Position.InHorDistOf(host.Position, comp.ActiveModeAuraRadius) ||
                    ActiveDefenseAuraUtility.HasSelfActiveDefenseMode(ally))
                {
                    continue;
                }

                if (!hediffSet.HasHediff(buffDef))
                {
                    ally.health.AddHediff(buffDef);
                }
                coveredNow.Add(ally);
                trackedBuffedPawns.Add(ally);
            }
        }

        private void RemoveUncoveredBuffs()
        {
            pendingRemoval.Clear();
            foreach (Pawn pawn in trackedBuffedPawns)
            {
                if (!coveredNow.Contains(pawn))
                {
                    pendingRemoval.Add(pawn);
                }
            }

            foreach (Pawn pawn in pendingRemoval)
            {
                trackedBuffedPawns.Remove(pawn);
                ActiveDefenseAuraUtility.RemoveAuraBuffs(pawn);
            }
            pendingRemoval.Clear();
        }

        public override void MapComponentUpdate()
        {
            if (activeHosts.Count == 0 || !WorldRendererUtility.DrawingMap || Find.CurrentMap != map)
            {
                return;
            }

            foreach (var entry in activeHosts)
            {
                if (IsActiveOnMap(entry.Key, entry.Value) && !entry.Key.Position.Fogged(map))
                {
                    DrawAura(entry.Key, entry.Value);
                }
            }
        }

        private void DrawAura(Pawn host, HediffComp_ActiveDefenseSystem comp)
        {
            Color color = comp.ActiveModeAuraColor;
            if (color.a <= 0f)
            {
                return;
            }

            GenDraw.DrawRadiusRing(host.Position, comp.ActiveModeAuraRadius, color);
        }

        internal bool TryAbsorbForAlly(Pawn victim, in DamageInfo dinfo)
        {
            HediffComp_ActiveDefenseSystem bestComp = null;
            float bestThreshold = float.PositiveInfinity;
            int bestDistanceSquared = int.MaxValue;
            foreach (var entry in activeHosts)
            {
                var comp = entry.Value;
                float threshold = comp.ActiveModeThreshold;
                if (!CoversAlly(entry.Key, comp, victim, out int distanceSquared) ||
                    (bestComp != null && (threshold > bestThreshold ||
                        (threshold == bestThreshold && distanceSquared >= bestDistanceSquared))) ||
                    !comp.CanInterceptFor(victim, in dinfo, threshold, out _))
                {
                    continue;
                }

                bestComp = comp;
                bestThreshold = threshold;
                bestDistanceSquared = distanceSquared;
            }

            return bestComp != null && bestComp.TryInterceptFor(victim, in dinfo, bestThreshold);
        }

        internal bool TryGetCoveringActiveThreshold(Pawn victim, out float bestThreshold)
        {
            bool covered = false;
            bestThreshold = float.PositiveInfinity;
            foreach (var entry in activeHosts)
            {
                if (CoversAlly(entry.Key, entry.Value, victim, out _))
                {
                    bestThreshold = covered
                        ? Mathf.Min(bestThreshold, entry.Value.ActiveModeThreshold)
                        : entry.Value.ActiveModeThreshold;
                    covered = true;
                }
            }
            return covered;
        }

        private bool CoversAlly(Pawn host, HediffComp_ActiveDefenseSystem comp, Pawn victim, out int distanceSquared)
        {
            distanceSquared = 0;
            if (host == victim || victim.Map != map || host.Faction != victim.Faction || !IsActiveOnMap(host, comp))
            {
                return false;
            }

            distanceSquared = (victim.Position - host.Position).LengthHorizontalSquared;
            float radius = comp.ActiveModeAuraRadius;
            return distanceSquared <= radius * radius;
        }

        private bool IsActiveOnMap(Pawn host, HediffComp_ActiveDefenseSystem comp)
        {
            return comp.CanProjectAura && host.Map == map;
        }
    }

    public class HediffCompProperties_ActiveDefenseAuraBuff : HediffCompProperties
    {
        public HediffCompProperties_ActiveDefenseAuraBuff()
        {
            compClass = typeof(HediffComp_ActiveDefenseAuraBuff);
        }
    }

    public class HediffComp_ActiveDefenseAuraBuff : HediffComp
    {
        public override bool CompShouldRemove => !TryGetActiveThreshold(out _);

        public override string CompTipStringExtra => TryGetActiveThreshold(out float threshold)
            ? "Cinder_ActiveDefenseSystem_ThresholdInfo".Translate(threshold.ToString("0.##")).ToString()
            : null;

        private bool TryGetActiveThreshold(out float threshold)
        {
            threshold = default;
            Pawn pawn = Pawn;
            if (pawn == null || !pawn.Spawned || pawn.Dead || pawn.Map == null || pawn.Faction == null ||
                ActiveDefenseAuraUtility.HasSelfActiveDefenseMode(pawn))
            {
                return false;
            }

            var auraMap = pawn.Map.GetComponent<MapComponent_ActiveDefenseAura>();
            return auraMap != null && auraMap.TryGetCoveringActiveThreshold(pawn, out threshold);
        }
    }

    internal static class ActiveDefenseAuraUtility
    {
        internal static void NotifyHostActivated(Pawn host)
        {
            GetSelfActiveDefenseMode(host)?.UpdateAuraRegistration(syncImmediately: true);
        }

        internal static bool HasSelfActiveDefenseMode(Pawn pawn) => GetSelfActiveDefenseMode(pawn) != null;

        internal static HediffComp_ActiveDefenseSystem GetSelfActiveDefenseMode(Pawn pawn)
        {
            var hediffs = pawn?.health?.hediffSet?.hediffs;
            if (hediffs == null)
            {
                return null;
            }

            foreach (Hediff hediff in hediffs)
            {
                var comp = hediff.TryGetComp<HediffComp_ActiveDefenseSystem>();
                if (comp?.IsActiveModeOn == true)
                {
                    return comp;
                }
            }
            return null;
        }

        internal static bool HasAuraBuff(Pawn pawn)
        {
            var hediffs = pawn?.health?.hediffSet?.hediffs;
            if (hediffs == null)
            {
                return false;
            }

            foreach (Hediff hediff in hediffs)
            {
                if (hediff.TryGetComp<HediffComp_ActiveDefenseAuraBuff>() != null)
                {
                    return true;
                }
            }
            return false;
        }

        internal static void RemoveAuraBuffs(Pawn pawn)
        {
            var hediffs = pawn?.health?.hediffSet?.hediffs;
            if (hediffs == null)
            {
                return;
            }

            for (int i = hediffs.Count - 1; i >= 0; i--)
            {
                Hediff hediff = hediffs[i];
                if (hediff.TryGetComp<HediffComp_ActiveDefenseAuraBuff>() != null)
                {
                    pawn.health.RemoveHediff(hediff);
                }
            }
        }
    }
}
