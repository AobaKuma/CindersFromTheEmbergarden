using System.Collections.Generic;
using HarmonyLib;
using RimWorld;
using Verse;

namespace Embergarden
{
    // Joy Deprivation: drug hediffs that decay over time last half as long.
    // Weary: the same finite drug hediffs last a quarter as long.
    [HarmonyPatch(typeof(HediffComp_SeverityPerDay), nameof(HediffComp_SeverityPerDay.SeverityChangePerDay))]
    internal static class Patch_HediffComp_SeverityPerDay_DrugDuration
    {
        private static void Postfix(HediffComp_SeverityPerDay __instance, ref float __result)
        {
            HediffWithComps parent = __instance?.parent;
            if (parent == null ||
                __result >= 0f ||
                parent.pawn == null ||
                !EquivalentDispersalTraitUtility.IsDrugHediff(parent.def) ||
                parent.GetComp<HediffComp_Disappears>() != null)
            {
                return;
            }

            int multiplier = EquivalentDispersalTraitUtility.GetDrugDurationMultiplier(parent.pawn);
            if (multiplier <= 1)
            {
                return;
            }

            __result *= multiplier;
        }
    }

    // Joy Deprivation / Weary: drug hediffs with an explicit disappearing
    // timer are shortened as well.
    [HarmonyPatch(typeof(HediffComp_Disappears), nameof(HediffComp_Disappears.TicksLostPerTick), MethodType.Getter)]
    internal static class Patch_HediffComp_Disappears_DrugDuration
    {
        private static void Postfix(HediffComp_Disappears __instance, ref int __result)
        {
            HediffWithComps parent = __instance?.parent;
            if (parent == null ||
                parent.pawn == null ||
                !EquivalentDispersalTraitUtility.IsDrugHediff(parent.def))
            {
                return;
            }

            int multiplier = EquivalentDispersalTraitUtility.GetDrugDurationMultiplier(parent.pawn);
            if (multiplier <= 1)
            {
                return;
            }

            __result *= multiplier;
        }
    }

    // Joy Deprivation / Weary: show the remaining lifetime of permanent drug
    // effects, since those hediffs have no built-in duration display.
    [HarmonyPatch(typeof(HediffWithComps), nameof(HediffWithComps.LabelInBrackets), MethodType.Getter)]
    internal static class Patch_HediffWithComps_LabelInBrackets_DrugDuration
    {
        private static void Postfix(HediffWithComps __instance, ref string __result)
        {
            if (__instance?.pawn == null ||
                !EquivalentDispersalTraitUtility.IsPermanentDrugHediff(__instance))
            {
                return;
            }

            int durationTicks = EquivalentDispersalTraitUtility.GetPermanentDrugDurationTicks(__instance.pawn);
            if (durationTicks <= 0)
            {
                return;
            }

            int remainingTicks = durationTicks - __instance.ageTicks;
            if (remainingTicks <= 0)
            {
                return;
            }

            string duration = remainingTicks.ToStringTicksToPeriod(
                allowSeconds: true,
                shortForm: true,
                canUseDecimals: true,
                allowYears: true);
            if (duration.NullOrEmpty())
            {
                return;
            }

            __result = __result.NullOrEmpty() ? duration : __result + ", " + duration;
        }
    }

    // Joy Deprivation: permanent drug effects are forced to expire after
    // two days from when the trait was gained. Weary: the limit is one day.
    [HarmonyPatch(typeof(Pawn_HealthTracker), nameof(Pawn_HealthTracker.HealthTickInterval))]
    internal static class Patch_PawnHealthTracker_HealthTickInterval_DrugDuration
    {
        private static void Postfix(Pawn ___pawn)
        {
            HediffSet hediffSet = ___pawn?.health?.hediffSet;
            if (hediffSet == null)
            {
                return;
            }

            int durationTicks = EquivalentDispersalTraitUtility.GetPermanentDrugDurationTicks(___pawn);
            bool weary = EquivalentDispersalTraitUtility.HasWeary(___pawn);
            if (durationTicks <= 0 && !weary)
            {
                return;
            }

            var toRemove = new List<Hediff>();
            for (int i = 0; i < hediffSet.hediffs.Count; i++)
            {
                Hediff hediff = hediffSet.hediffs[i];
                if (hediff == null)
                {
                    continue;
                }

                if (weary && EquivalentDispersalTraitUtility.IsAddictionDef(hediff.def))
                {
                    toRemove.Add(hediff);
                    continue;
                }

                if (durationTicks > 0 &&
                    hediff.ageTicks >= durationTicks &&
                    EquivalentDispersalTraitUtility.IsPermanentDrugHediff(hediff))
                {
                    toRemove.Add(hediff);
                }
            }

            for (int i = 0; i < toRemove.Count; i++)
            {
                Hediff hediff = toRemove[i];
                if (hediffSet.hediffs.Contains(hediff))
                {
                    ___pawn.health.RemoveHediff(hediff);
                }
            }
        }
    }
}
