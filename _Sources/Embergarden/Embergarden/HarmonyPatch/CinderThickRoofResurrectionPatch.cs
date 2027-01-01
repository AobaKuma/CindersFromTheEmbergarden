using System;
using System.Collections.Generic;
using HarmonyLib;
using RimWorld;
using Verse;

namespace Embergarden
{
    internal static class CinderThickRoofCollapseContext
    {
        internal static bool Active { get; private set; }
        internal static Map ActiveMap { get; private set; }
        internal static IntVec3 ActiveCell { get; private set; }

        internal static void Begin(Map map, IntVec3 cell)
        {
            Active = true;
            ActiveMap = map;
            ActiveCell = cell;
        }

        internal static void End()
        {
            Active = false;
            ActiveMap = null;
            ActiveCell = IntVec3.Invalid;
        }

        internal static bool ShouldProtect(Corpse corpse)
        {
            return Active && corpse != null && corpse.Map == ActiveMap &&
                   corpse.Position == ActiveCell &&
                   CinderThickRoofResurrectionUtility.IsEligibleCorpse(corpse);
        }
    }

    internal static class CinderThickRoofResurrectionUtility
    {
        internal const int MaxRelocationRadius = 10;

        internal static bool IsEligiblePawn(Pawn pawn)
        {
            HediffSet hediffSet = pawn?.health?.hediffSet;
            if (hediffSet == null)
            {
                return false;
            }

            if (Cider_DefOf.Cinder_Resurrect != null &&
                hediffSet.HasHediff(Cider_DefOf.Cinder_Resurrect))
            {
                return true;
            }

            if (Cider_DefOf.Cinder_ResurrectComa != null &&
                hediffSet.HasHediff(Cider_DefOf.Cinder_ResurrectComa))
            {
                return true;
            }

            if (Cider_DefOf.Cinder_CrystalCorpse != null &&
                hediffSet.HasHediff(Cider_DefOf.Cinder_CrystalCorpse))
            {
                return true;
            }

            foreach (HediffComp_LimitedResurrect _ in
                     hediffSet.GetHediffComps<HediffComp_LimitedResurrect>())
            {
                return true;
            }

            return false;
        }

        internal static bool IsEligibleCorpse(Corpse corpse)
        {
            return corpse != null && IsEligiblePawn(corpse.InnerPawn);
        }

        private static bool relocationInProgress;
        private const int RelocationErrorKey = 0x25011A;

        internal static void RelocateOrClearRocks(IntVec3 origin, Map map)
        {
            if (relocationInProgress)
            {
                return;
            }

            relocationInProgress = true;
            try
            {
                RelocateOrClearRocksCore(origin, map);
            }
            catch (Exception ex)
            {
                Log.ErrorOnce(
                    "[Embergarden] Thick roof resurrection relocation failed and was skipped: " +
                    ex, RelocationErrorKey);
            }
            finally
            {
                relocationInProgress = false;
            }
        }

        private static void RelocateOrClearRocksCore(IntVec3 origin, Map map)
        {
            if (map == null || !origin.IsValid || !origin.InBounds(map))
            {
                return;
            }

            List<Corpse> eligibleCorpses = new List<Corpse>();
            List<Thing> things = origin.GetThingList(map);
            for (int i = 0; i < things.Count; i++)
            {
                if (things[i] is Corpse corpse && IsEligibleCorpse(corpse))
                {
                    eligibleCorpses.Add(corpse);
                }
            }

            if (eligibleCorpses.Count == 0)
            {
                return;
            }

            bool allMoved = true;
            for (int i = 0; i < eligibleCorpses.Count; i++)
            {
                Corpse corpse = eligibleCorpses[i];
                if (corpse == null || corpse.Destroyed)
                {
                    continue;
                }

                if (TryFindRelocationCell(origin, map, out IntVec3 destination))
                {
                    Rot4 rotation = corpse.Rotation;
                    corpse.DeSpawn(DestroyMode.Vanish);
                    GenSpawn.Spawn(corpse, destination, map, rotation, WipeMode.Vanish);
                }
                else
                {
                    allMoved = false;
                }
            }

            if (!allMoved)
            {
                RemoveCollapsedRocks(origin, map);
            }
        }

        private static bool TryFindRelocationCell(IntVec3 origin, Map map, out IntVec3 result)
        {
            result = IntVec3.Invalid;
            foreach (IntVec3 cell in GenRadial.RadialCellsAround(origin, MaxRelocationRadius,
                         useCenter: false))
            {
                if (!cell.InBounds(map) || cell == origin || cell.Fogged(map) ||
                    !cell.Standable(map))
                {
                    continue;
                }

                RoofDef roof = cell.GetRoof(map);
                if (roof != null && roof.isThickRoof)
                {
                    continue;
                }

                if (map.roofCollapseBuffer != null &&
                    map.roofCollapseBuffer.IsMarkedToCollapse(cell))
                {
                    continue;
                }

                if (cell.GetThingList(map).Count > 0)
                {
                    continue;
                }

                result = cell;
                return true;
            }

            return false;
        }

        private static void RemoveCollapsedRocks(IntVec3 cell, Map map)
        {
            List<Thing> things = cell.GetThingList(map);
            for (int i = things.Count - 1; i >= 0; i--)
            {
                if (things[i].def == ThingDefOf.CollapsedRocks)
                {
                    things[i].Destroy(DestroyMode.WillReplace);
                }
            }
        }
    }

    [HarmonyPatch(typeof(RoofCollapserImmediate), "DropRoofInCellPhaseOne")]
    internal static class Patch_RoofCollapserImmediate_ThickRoofResurrection
    {
        private static void Prefix(IntVec3 c, Map map, out bool __state)
        {
            __state = false;
            if (map == null || !c.InBounds(map))
            {
                return;
            }

            RoofDef roof = map.roofGrid.RoofAt(c);
            if (roof == null || !roof.isThickRoof)
            {
                return;
            }

            __state = true;
            CinderThickRoofCollapseContext.Begin(map, c);
        }

        private static void Postfix(IntVec3 c, Map map, bool __state)
        {
            if (!__state)
            {
                return;
            }

            CinderThickRoofCollapseContext.End();
            CinderThickRoofResurrectionUtility.RelocateOrClearRocks(c, map);
        }

        private static void Finalizer(bool __state)
        {
            if (__state)
            {
                CinderThickRoofCollapseContext.End();
            }
        }
    }

    [HarmonyPatch(typeof(Corpse), nameof(Corpse.Destroy), new[] { typeof(DestroyMode) })]
    internal static class Patch_Corpse_Destroy_ThickRoofResurrection
    {
        private static bool Prefix(Corpse __instance)
        {
            return !CinderThickRoofCollapseContext.ShouldProtect(__instance);
        }
    }

    [HarmonyPatch(typeof(Thing), nameof(Thing.PreApplyDamage))]
    internal static class Patch_Thing_PreApplyDamage_ThickRoofResurrection
    {
        private static void Postfix(Thing __instance, ref bool absorbed)
        {
            if (!absorbed && __instance is Corpse corpse &&
                CinderThickRoofCollapseContext.ShouldProtect(corpse))
            {
                absorbed = true;
            }
        }
    }
}
