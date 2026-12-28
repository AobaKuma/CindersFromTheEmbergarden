using System.Collections.Generic;
using System.Runtime.CompilerServices;
using HarmonyLib;
using RimWorld;
using Verse;
using Verse.AI;

namespace Embergarden
{
    internal static class CinderMeleeFallbackUtility
    {
        internal sealed class MeleeCleanupState
        {
            public HashSet<Pawn> Targets = new HashSet<Pawn>();
            public IntVec3 SavedCenter;
            public float SavedRadius;
            public int CooldownUntilTick;
            public int NextReachabilityCheckTick;
        }

        private static readonly ConditionalWeakTable<Pawn, MeleeCleanupState> CleanupStates =
            new ConditionalWeakTable<Pawn, MeleeCleanupState>();

        internal static bool IsCinderLargeMechanoid(Pawn pawn)
        {
            return pawn?.RaceProps != null &&
                   pawn.RaceProps.IsMechanoid &&
                   pawn.RaceProps.mechWeightClass != null &&
                   pawn.def.defName.StartsWith("Cinder_Mech_");
        }

        internal static bool IsCombatExtendedActive()
        {
            return ModsConfig.IsActive("CETeam.CombatExtended");
        }

        internal static float GetPrimaryMinRange(Pawn pawn)
        {
            if (!IsCinderLargeMechanoid(pawn) || IsCombatExtendedActive())
            {
                return 0f;
            }

            Verb primaryVerb = pawn.equipment?.PrimaryEq?.PrimaryVerb;
            if (primaryVerb == null ||
                primaryVerb.verbProps.IsMeleeAttack ||
                primaryVerb.verbProps.minRange <= 0f)
            {
                return 0f;
            }

            return primaryVerb.verbProps.minRange;
        }

        internal static bool CanReachForMelee(Pawn pawn, Thing target)
        {
            return pawn?.Map != null &&
                   target != null &&
                   target.Spawned &&
                   target.Map == pawn.Map &&
                   pawn.CanReach(target, PathEndMode.Touch, Danger.Deadly);
        }

        internal static bool ShouldUseMeleeFallback(Pawn pawn, Thing target, Verb verb)
        {
            if (pawn == null ||
                target == null ||
                verb == null ||
                verb.verbProps.IsMeleeAttack ||
                verb.verbProps.minRange <= 0f ||
                !IsCinderLargeMechanoid(pawn) ||
                IsCombatExtendedActive() ||
                TryGetCleanupState(pawn, out _) ||
                !target.HostileTo(pawn) ||
                !CanReachForMelee(pawn, target))
            {
                return false;
            }

            float minRange = verb.verbProps.EffectiveMinRange(
                new LocalTargetInfo(target),
                pawn);
            return minRange > 0f &&
                   target.Position.DistanceTo(pawn.Position) < minRange;
        }

        internal static Verb GetMeleeVerb(Pawn pawn, Thing target)
        {
            return pawn?.meleeVerbs?.TryGetMeleeVerb(target);
        }

        internal static bool IsValidCloseTarget(Pawn pawn, Pawn candidate, float minRange)
        {
            if (candidate == null ||
                candidate == pawn ||
                candidate.Dead ||
                !candidate.HostileTo(pawn) ||
                candidate.Position.DistanceTo(pawn.Position) >= minRange)
            {
                return false;
            }

            return GenSight.LineOfSight(pawn.Position, candidate.Position, pawn.Map) &&
                   CanReachForMelee(pawn, candidate);
        }

        internal static List<Pawn> FindCloseEnemies(Pawn pawn, float minRange)
        {
            var result = new List<Pawn>();
            if (pawn?.Map == null || minRange <= 0f)
            {
                return result;
            }

            foreach (IntVec3 cell in GenRadial.RadialCellsAround(pawn.Position, minRange, true))
            {
                if (!cell.InBounds(pawn.Map))
                {
                    continue;
                }

                List<Thing> things = cell.GetThingList(pawn.Map);
                for (int i = 0; i < things.Count; i++)
                {
                    if (things[i] is Pawn candidate &&
                        IsValidCloseTarget(pawn, candidate, minRange))
                    {
                        result.Add(candidate);
                    }
                }
            }

            return result;
        }

        internal static Pawn FindCloseEnemy(Pawn pawn, float minRange)
        {
            if (pawn?.Map == null || minRange <= 0f)
            {
                return null;
            }

            Pawn best = null;
            float bestDistance = float.MaxValue;
            foreach (IntVec3 cell in GenRadial.RadialCellsAround(pawn.Position, minRange, true))
            {
                if (!cell.InBounds(pawn.Map))
                {
                    continue;
                }

                List<Thing> things = cell.GetThingList(pawn.Map);
                for (int i = 0; i < things.Count; i++)
                {
                    if (!(things[i] is Pawn candidate) ||
                        !IsValidCloseTarget(pawn, candidate, minRange))
                    {
                        continue;
                    }

                    float distance = candidate.Position.DistanceTo(pawn.Position);
                    if (distance < bestDistance)
                    {
                        best = candidate;
                        bestDistance = distance;
                    }
                }
            }

            return best;
        }

        internal static bool TryGetCleanupState(Pawn pawn, out MeleeCleanupState state)
        {
            return CleanupStates.TryGetValue(pawn, out state);
        }

        internal static void SetCleanupState(Pawn pawn, MeleeCleanupState state)
        {
            CleanupStates.Remove(pawn);
            CleanupStates.Add(pawn, state);
        }

        internal static void RemoveCleanupState(Pawn pawn)
        {
            CleanupStates.Remove(pawn);
        }

        internal static void BeginMeleeCleanup(Pawn pawn, float minRange)
        {
            if (pawn == null || TryGetCleanupState(pawn, out _))
            {
                return;
            }

            List<Pawn> closeEnemies = FindCloseEnemies(pawn, minRange);
            if (closeEnemies.Count == 0)
            {
                return;
            }

            var state = new MeleeCleanupState
            {
                SavedCenter = pawn.Position,
                SavedRadius = minRange,
                NextReachabilityCheckTick = 0
            };
            for (int i = 0; i < closeEnemies.Count; i++)
            {
                state.Targets.Add(closeEnemies[i]);
            }

            SetCleanupState(pawn, state);
        }

        internal static bool IsInsideSavedArea(MeleeCleanupState state, IntVec3 cell)
        {
            return state != null &&
                   cell.DistanceTo(state.SavedCenter) < state.SavedRadius;
        }

        internal static void PruneCleanupTargets(Pawn pawn, MeleeCleanupState state)
        {
            // Cheap checks every tick: leaving the saved area or dying drops the target immediately.
            state.Targets.RemoveWhere(target =>
                target == null ||
                target.Dead ||
                !target.Spawned ||
                target.Map != pawn.Map ||
                !target.HostileTo(pawn) ||
                target.Position.DistanceTo(state.SavedCenter) >= state.SavedRadius);

            // Pathfinding and line-of-sight are expensive; validate them periodically.
            if (GenTicks.TicksGame < state.NextReachabilityCheckTick)
            {
                return;
            }

            state.Targets.RemoveWhere(target =>
                !CanReachForMelee(pawn, target) ||
                !GenSight.LineOfSight(pawn.Position, target.Position, pawn.Map));
            state.NextReachabilityCheckTick = GenTicks.TicksGame + 30;
        }

        internal static void BeginCooldown(MeleeCleanupState state)
        {
            state.Targets.Clear();
            state.CooldownUntilTick = GenTicks.TicksGame + 600;
        }

        internal static Pawn GetClosestCleanupTarget(Pawn pawn, MeleeCleanupState state)
        {
            Pawn best = null;
            float bestDistance = float.MaxValue;
            foreach (Pawn target in state.Targets)
            {
                float distance = target.Position.DistanceTo(pawn.Position);
                if (distance < bestDistance)
                {
                    best = target;
                    bestDistance = distance;
                }
            }

            return best;
        }
    }

    [HarmonyPatch(typeof(Pawn), nameof(Pawn.TryGetAttackVerb))]
    internal static class Patch_Pawn_TryGetAttackVerb_MinRangeMeleeFallback
    {
        private static void Postfix(Pawn __instance, Thing target, ref Verb __result)
        {
            if (CinderMeleeFallbackUtility.TryGetCleanupState(__instance, out var state) &&
                target is Pawn snapshotTarget &&
                state.Targets.Contains(snapshotTarget) &&
                CinderMeleeFallbackUtility.IsInsideSavedArea(state, snapshotTarget.Position))
            {
                Verb snapshotMelee = CinderMeleeFallbackUtility.GetMeleeVerb(__instance, target);
                if (snapshotMelee != null)
                {
                    __result = snapshotMelee;
                    return;
                }
            }

            if (!CinderMeleeFallbackUtility.ShouldUseMeleeFallback(__instance, target, __result))
            {
                return;
            }

            Verb meleeVerb = CinderMeleeFallbackUtility.GetMeleeVerb(__instance, target);
            if (meleeVerb != null)
            {
                __result = meleeVerb;
            }
        }
    }

    [HarmonyPatch(typeof(JobGiver_AIFightEnemy), "UpdateEnemyTarget")]
    internal static class Patch_JobGiver_AIFightEnemy_UpdateEnemyTarget_MinRange
    {
        private static void Postfix(Pawn pawn)
        {
            float minRange = CinderMeleeFallbackUtility.GetPrimaryMinRange(pawn);
            if (minRange <= 0f || pawn?.mindState == null)
            {
                CinderMeleeFallbackUtility.RemoveCleanupState(pawn);
                return;
            }

            if (CinderMeleeFallbackUtility.TryGetCleanupState(pawn, out var state))
            {
                if (state.CooldownUntilTick > GenTicks.TicksGame)
                {
                    // The melee round is over. Resume normal combat regardless of the cooldown.
                    return;
                }

                if (state.Targets.Count == 0)
                {
                    if (state.CooldownUntilTick > 0)
                    {
                        CinderMeleeFallbackUtility.RemoveCleanupState(pawn);
                    }
                    else
                    {
                        CinderMeleeFallbackUtility.BeginCooldown(state);
                        pawn.mindState.enemyTarget = null;
                        return;
                    }
                }
                else
                {
                    CinderMeleeFallbackUtility.PruneCleanupTargets(pawn, state);
                    if (state.Targets.Count == 0)
                    {
                        CinderMeleeFallbackUtility.BeginCooldown(state);
                        pawn.mindState.enemyTarget = null;
                        return;
                    }

                    Pawn currentTarget = pawn.mindState.enemyTarget as Pawn;
                    if (currentTarget != null && state.Targets.Contains(currentTarget))
                    {
                        return;
                    }

                    Pawn target = CinderMeleeFallbackUtility.GetClosestCleanupTarget(pawn, state);
                    if (target != null)
                    {
                        pawn.mindState.enemyTarget = target;
                    }

                    return;
                }
            }

            Pawn existingTarget = pawn.mindState.enemyTarget as Pawn;
            bool existingInRange = existingTarget != null &&
                                   !existingTarget.Dead &&
                                   existingTarget.HostileTo(pawn) &&
                                   existingTarget.Position.DistanceTo(pawn.Position) < minRange;
            if (existingInRange &&
                GenSight.LineOfSight(pawn.Position, existingTarget.Position, pawn.Map) &&
                CinderMeleeFallbackUtility.CanReachForMelee(pawn, existingTarget))
            {
                return;
            }

            Pawn closeEnemy = CinderMeleeFallbackUtility.FindCloseEnemy(pawn, minRange);
            if (closeEnemy != null)
            {
                pawn.mindState.enemyTarget = closeEnemy;
            }
            else if (existingInRange)
            {
                // Do not keep an unreachable target inside the minimum range.
                pawn.mindState.enemyTarget = null;
            }
        }
    }

    [HarmonyPatch(typeof(JobDriver_AttackMelee), "MakeNewToils")]
    internal static class Patch_JobDriver_AttackMelee_MinRangeCancel
    {
        private static IEnumerable<Toil> Postfix(
            IEnumerable<Toil> __result,
            JobDriver_AttackMelee __instance)
        {
            Pawn pawn = __instance?.pawn;
            if (pawn == null ||
                !CinderMeleeFallbackUtility.IsCinderLargeMechanoid(pawn) ||
                CinderMeleeFallbackUtility.GetPrimaryMinRange(pawn) <= 0f)
            {
                return __result;
            }

            return AddCancellationToils(__result, __instance);
        }

        private static IEnumerable<Toil> AddCancellationToils(
            IEnumerable<Toil> toils,
            JobDriver_AttackMelee driver)
        {
            foreach (Toil toil in toils)
            {
                toil.AddPreTickAction(delegate
                {
                    CancelOutsideSavedArea(driver);
                });
                yield return toil;
            }
        }

        private static void CancelOutsideSavedArea(JobDriver_AttackMelee driver)
        {
            Pawn pawn = driver?.pawn;
            if (pawn == null ||
                !CinderMeleeFallbackUtility.TryGetCleanupState(pawn, out var state) ||
                state.CooldownUntilTick > GenTicks.TicksGame)
            {
                return;
            }

            if (!(driver.job.GetTarget(TargetIndex.A).Thing is Pawn target) ||
                !state.Targets.Contains(target))
            {
                return;
            }

            bool pawnLeavingArea = !CinderMeleeFallbackUtility.IsInsideSavedArea(state, pawn.Position) ||
                                   (pawn.pather != null &&
                                    pawn.pather.Moving &&
                                    !CinderMeleeFallbackUtility.IsInsideSavedArea(state, pawn.pather.nextCell));
            if (pawnLeavingArea)
            {
                CinderMeleeFallbackUtility.BeginCooldown(state);
                driver.EndJobWith(JobCondition.InterruptForced);
                return;
            }

            if (!CinderMeleeFallbackUtility.IsInsideSavedArea(state, target.Position))
            {
                state.Targets.Remove(target);
                if (state.Targets.Count == 0)
                {
                    CinderMeleeFallbackUtility.BeginCooldown(state);
                }
                driver.EndJobWith(JobCondition.InterruptForced);
            }
        }
    }

    [HarmonyPatch(typeof(JobGiver_AIFightEnemy), "TryGiveJob")]
    internal static class Patch_JobGiver_AIFightEnemy_TryGiveJob_MinRangeCleanup
    {
        private static void Postfix(Pawn pawn, ref Job __result)
        {
            if (pawn?.mindState == null)
            {
                return;
            }

            float minRange = CinderMeleeFallbackUtility.GetPrimaryMinRange(pawn);
            if (minRange <= 0f)
            {
                CinderMeleeFallbackUtility.RemoveCleanupState(pawn);
                return;
            }

            if (CinderMeleeFallbackUtility.TryGetCleanupState(pawn, out var state))
            {
                if (state.CooldownUntilTick > GenTicks.TicksGame)
                {
                    // Only the close-range melee cleanup is on cooldown; let vanilla combat continue.
                    return;
                }

                if (state.Targets.Count == 0)
                {
                    CinderMeleeFallbackUtility.RemoveCleanupState(pawn);
                }

                return;
            }

            if (__result?.def == JobDefOf.AttackMelee)
            {
                CinderMeleeFallbackUtility.BeginMeleeCleanup(pawn, minRange);
            }
        }
    }
}
