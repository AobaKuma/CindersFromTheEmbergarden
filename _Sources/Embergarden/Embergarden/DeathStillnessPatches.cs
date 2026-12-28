using HarmonyLib;
using RimWorld;
using Verse;
using Verse.AI;

namespace Embergarden
{
    internal static class GhoulCostTraitUtility
    {
        internal static bool HasDeathStillness(Pawn pawn)
        {
            return HasTrait(pawn, Cider_DefOf.Cinder_DeathStillness);
        }

        internal static bool HasRage(Pawn pawn)
        {
            return HasTrait(pawn, Cider_DefOf.Cinder_Rage);
        }

        internal static bool HasHollowShell(Pawn pawn)
        {
            return HasTrait(pawn, Cider_DefOf.Cinder_HollowShell);
        }

        internal static bool HasAny(Pawn pawn)
        {
            return HasDeathStillness(pawn) || HasRage(pawn) || HasHollowShell(pawn);
        }

        private static bool HasTrait(Pawn pawn, TraitDef trait)
        {
            return trait != null &&
                   pawn?.story?.traits != null &&
                   pawn.story.traits.HasTrait(trait);
        }
    }

    [HarmonyPatch(typeof(Recipe_GhoulInfusion), nameof(Recipe_GhoulInfusion.AvailableOnNow))]
    internal static class Patch_Recipe_GhoulInfusion_AvailableOnNow
    {
        private static bool Prefix(Thing thing, ref bool __result)
        {
            if (thing is Pawn pawn && GhoulCostTraitUtility.HasAny(pawn))
            {
                __result = false;
                return false;
            }

            return true;
        }
    }

    [HarmonyPatch(typeof(Recipe_GhoulInfusion), nameof(Recipe_GhoulInfusion.ApplyOnPawn))]
    internal static class Patch_Recipe_GhoulInfusion_ApplyOnPawn
    {
        private static bool Prefix(Pawn pawn)
        {
            return !GhoulCostTraitUtility.HasAny(pawn);
        }
    }

    [HarmonyPatch(typeof(MutantUtility), nameof(MutantUtility.SetPawnAsMutantInstantly))]
    internal static class Patch_MutantUtility_SetPawnAsMutantInstantly
    {
        private static bool Prefix(Pawn pawn)
        {
            return !GhoulCostTraitUtility.HasAny(pawn);
        }
    }

    [HarmonyPatch(typeof(Pawn_MutantTracker), nameof(Pawn_MutantTracker.Turn))]
    internal static class Patch_Pawn_MutantTracker_Turn
    {
        private static bool Prefix(Pawn_MutantTracker __instance)
        {
            Pawn pawn = Traverse.Create(__instance).Field("pawn").GetValue<Pawn>();
            return !GhoulCostTraitUtility.HasAny(pawn);
        }
    }

    [HarmonyPatch(typeof(PawnCapacityUtility), nameof(PawnCapacityUtility.CalculateCapacityLevel))]
    internal static class Patch_PawnCapacityUtility_CalculateCapacityLevel
    {
        private static void Postfix(
            HediffSet diffSet,
            PawnCapacityDef capacity,
            bool forTradePrice,
            ref float __result)
        {
            Pawn pawn = diffSet?.pawn;
            if (capacity == PawnCapacityDefOf.Talking &&
                GhoulCostTraitUtility.HasDeathStillness(pawn))
            {
                __result *= 0.5f;
            }

            if (capacity == PawnCapacityDefOf.Manipulation &&
                GhoulCostTraitUtility.HasRage(pawn))
            {
                __result *= 0.8f;
            }
        }
    }

    [HarmonyPatch(typeof(MentalBreakWorker), nameof(MentalBreakWorker.CommonalityFor))]
    internal static class Patch_MentalBreakWorker_CommonalityFor
    {
        private static void Postfix(MentalBreakWorker __instance, Pawn pawn, ref float __result)
        {
            if (__result > 0f &&
                __instance.def?.mentalState?.IsAggro == true &&
                GhoulCostTraitUtility.HasRage(pawn))
            {
                __result *= 2f;
            }
        }
    }

    [HarmonyPatch(typeof(Pawn_RelationsTracker), nameof(Pawn_RelationsTracker.OpinionOf))]
    internal static class Patch_Pawn_RelationsTracker_OpinionOf
    {
        private static void Postfix(Pawn_RelationsTracker __instance, ref int __result)
        {
            if (__result == 0)
            {
                return;
            }

            Pawn pawn = Traverse.Create(__instance).Field("pawn").GetValue<Pawn>();
            if (GhoulCostTraitUtility.HasHollowShell(pawn))
            {
                __result = 0;
            }
        }
    }

    [HarmonyPatch(typeof(Pawn_InteractionsTracker), nameof(Pawn_InteractionsTracker.SocialFightPossible))]
    internal static class Patch_Pawn_InteractionsTracker_SocialFightPossible
    {
        private static void Postfix(
            Pawn_InteractionsTracker __instance,
            Pawn otherPawn,
            ref bool __result)
        {
            if (!__result)
            {
                return;
            }

            Pawn pawn = Traverse.Create(__instance).Field("pawn").GetValue<Pawn>();
            if (GhoulCostTraitUtility.HasHollowShell(pawn) ||
                GhoulCostTraitUtility.HasHollowShell(otherPawn))
            {
                __result = false;
            }
        }
    }
}
