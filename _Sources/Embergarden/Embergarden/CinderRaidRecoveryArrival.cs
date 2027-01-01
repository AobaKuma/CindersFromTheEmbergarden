using System.Collections.Generic;
using HarmonyLib;
using RimWorld;
using Verse;

namespace Embergarden
{
    internal static class CinderRaidRecoveryArrivalUtility
    {
        private const string EdgeDropDefName = "EdgeDrop";
        private const string EdgeDropGroupsDefName = "EdgeDropGroups";
        private const string RandomDropDefName = "RandomDrop";

        internal static bool ShouldReplace(IncidentParms parms)
        {
            if (parms == null || parms.faction == null || !(parms.target is Map) ||
                !parms.faction.HostileTo(Faction.OfPlayer) ||
                !IsLanternOrCradleFaction(parms.faction))
            {
                return false;
            }

            string mode = parms.raidArrivalMode?.defName;
            return mode == EdgeDropDefName ||
                   mode == EdgeDropGroupsDefName ||
                   mode == RandomDropDefName;
        }

        private static bool IsLanternOrCradleFaction(Faction faction)
        {
            return faction?.def?.defName == CinderRecoveryUtility.LanternFactionDefName ||
                   faction?.def?.defName == CinderCradleFactionUtility.FactionDefName;
        }

        internal static void ArriveEdgeDrop(List<Pawn> pawns, IncidentParms parms)
        {
            Map map = parms.target as Map;
            if (map == null || pawns == null || pawns.Count == 0)
            {
                return;
            }

            IntVec3 center = parms.spawnCenter.IsValid
                ? parms.spawnCenter
                : DropCellFinder.FindRaidDropCenterDistant(map);
            parms.spawnCenter = center;

            for (int i = 0; i < pawns.Count; i++)
            {
                SpawnPod(new List<Pawn> { pawns[i] },
                    FindArrivalCell(center, map, parms), parms);
            }
        }

        internal static void ArriveEdgeDropGroups(List<Pawn> pawns, IncidentParms parms)
        {
            Map map = parms.target as Map;
            if (map == null || pawns == null || pawns.Count == 0)
            {
                return;
            }

            List<Pair<List<Pawn>, IntVec3>> groups =
                PawnsArrivalModeWorkerUtility.SplitIntoRandomGroupsNearMapEdge(
                    pawns, map, arriveInPods: true);
            PawnsArrivalModeWorkerUtility.SetPawnGroupsInfo(parms, groups);

            for (int i = 0; i < groups.Count; i++)
            {
                Pair<List<Pawn>, IntVec3> group = groups[i];
                SpawnPod(group.First, FindArrivalCell(group.Second, map, parms), parms);
            }
        }

        internal static void ArriveRandomDrop(List<Pawn> pawns, IncidentParms parms)
        {
            Map map = parms.target as Map;
            if (map == null || pawns == null || pawns.Count == 0)
            {
                return;
            }

            for (int i = 0; i < pawns.Count; i++)
            {
                IntVec3 center = DropCellFinder.RandomDropSpot(map);
                SpawnPod(new List<Pawn> { pawns[i] },
                    FindArrivalCell(center, map, parms), parms);
            }
        }

        internal static string GetArrivalLetterText(PawnsArrivalModeDef mode, Faction faction)
        {
            string key;
            switch (mode?.defName)
            {
                case EdgeDropDefName:
                    key = "Cinder_RaidRecovery_EdgeDrop";
                    break;
                case EdgeDropGroupsDefName:
                    key = "Cinder_RaidRecovery_EdgeDropGroups";
                    break;
                case RandomDropDefName:
                    key = "Cinder_RaidRecovery_RandomDrop";
                    break;
                default:
                    return null;
            }

            return key.Translate(faction.def.pawnsPlural,
                faction.Name.ApplyTag(faction)).ToString();
        }

        private static IntVec3 FindArrivalCell(IntVec3 center, Map map, IncidentParms parms)
        {
            bool canRoofPunch = parms.faction.HostileTo(Faction.OfPlayer) ||
                                parms.raidArrivalModeForQuickMilitaryAid;
            if (DropCellFinder.TryFindDropSpotNear(center, map, out IntVec3 cell,
                    allowFogged: true, canRoofPunch: canRoofPunch))
            {
                return cell;
            }

            return center.IsValid ? center : DropCellFinder.RandomDropSpot(map);
        }

        private static void SpawnPod(List<Pawn> pawns, IntVec3 cell, IncidentParms parms)
        {
            Map map = parms.target as Map;
            if (map == null || cell == IntVec3.Invalid || pawns == null || pawns.Count == 0)
            {
                return;
            }

            ThingDef spawnerDef =
                DefDatabase<ThingDef>.GetNamedSilentFail("Cinder_OneTimePodSpawner");
            CinderOneTimePodSpawner spawner = spawnerDef == null
                ? null
                : ThingMaker.MakeThing(spawnerDef) as CinderOneTimePodSpawner;
            if (spawner == null)
            {
                return;
            }

            spawner.podFaction = parms.faction;
            spawner.dropDelay = 0;
            spawner.arrivalDelayTicks = Rand.RangeInclusive(120, 300);
            spawner.retractDelay = Rand.RangeInclusive(0, 120);
            for (int i = 0; i < pawns.Count; i++)
            {
                if (pawns[i] != null)
                {
                    spawner.AddContent(pawns[i]);
                }
            }

            GenSpawn.Spawn(spawner, cell, map);
        }
    }

    [HarmonyPatch(typeof(PawnsArrivalModeWorker_EdgeDrop),
        nameof(PawnsArrivalModeWorker_EdgeDrop.Arrive))]
    internal static class CinderRaidRecoveryEdgeDropPatch
    {
        private static bool Prefix(List<Pawn> pawns, IncidentParms parms)
        {
            if (!CinderRaidRecoveryArrivalUtility.ShouldReplace(parms))
            {
                return true;
            }

            CinderRaidRecoveryArrivalUtility.ArriveEdgeDrop(pawns, parms);
            return false;
        }
    }

    [HarmonyPatch(typeof(PawnsArrivalModeWorker_EdgeDropGroups),
        nameof(PawnsArrivalModeWorker_EdgeDropGroups.Arrive))]
    internal static class CinderRaidRecoveryEdgeDropGroupsPatch
    {
        private static bool Prefix(List<Pawn> pawns, IncidentParms parms)
        {
            if (!CinderRaidRecoveryArrivalUtility.ShouldReplace(parms))
            {
                return true;
            }

            CinderRaidRecoveryArrivalUtility.ArriveEdgeDropGroups(pawns, parms);
            return false;
        }
    }

    [HarmonyPatch(typeof(PawnsArrivalModeWorker_RandomDrop),
        nameof(PawnsArrivalModeWorker_RandomDrop.Arrive))]
    internal static class CinderRaidRecoveryRandomDropPatch
    {
        private static bool Prefix(List<Pawn> pawns, IncidentParms parms)
        {
            if (!CinderRaidRecoveryArrivalUtility.ShouldReplace(parms))
            {
                return true;
            }

            CinderRaidRecoveryArrivalUtility.ArriveRandomDrop(pawns, parms);
            return false;
        }
    }

    [HarmonyPatch(typeof(IncidentWorker_RaidEnemy), "GetLetterText")]
    internal static class CinderRaidRecoveryLetterTextPatch
    {
        private static void Postfix(IncidentParms parms, ref string __result)
        {
            if (!CinderRaidRecoveryArrivalUtility.ShouldReplace(parms))
            {
                return;
            }

            string replacement = CinderRaidRecoveryArrivalUtility.GetArrivalLetterText(
                parms.raidArrivalMode, parms.faction);
            if (replacement.NullOrEmpty())
            {
                return;
            }

            string original = string.Format(parms.raidArrivalMode.textEnemy,
                parms.faction.def.pawnsPlural,
                parms.faction.Name.ApplyTag(parms.faction)).CapitalizeFirst();
            if (!__result.StartsWith(original))
            {
                return;
            }

            __result = replacement.CapitalizeFirst() + __result.Substring(original.Length);
        }
    }
}
