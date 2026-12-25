using HarmonyLib;
using RimWorld;
using Verse;

namespace Embergarden
{
    // While an Equivalent Dispersal cost hediff is active, taking a drug
    // produces no ingestion outcomes at all (highs, needs, and similar).
    [HarmonyPatch(typeof(IngestionOutcomeDoer), nameof(IngestionOutcomeDoer.DoIngestionOutcome))]
    internal static class Patch_IngestionOutcomeDoer_CostDrugBlock
    {
        private static bool Prefix(Pawn pawn, Thing ingested)
        {
            return !(ingested?.def?.IsDrug == true &&
                     EquivalentDispersalUtility.HasCost(pawn));
        }
    }

    // CompDrug handles addiction, chemical need, overdose, and drug-use
    // history. Skip those too while a cost hediff is active.
    [HarmonyPatch(typeof(CompDrug), nameof(CompDrug.PrePostIngested))]
    internal static class Patch_CompDrug_PrePostIngested_CostDrugBlock
    {
        private static bool Prefix(CompDrug __instance, Pawn ingester)
        {
            return !(__instance?.parent?.def?.IsDrug == true &&
                     EquivalentDispersalUtility.HasCost(ingester));
        }
    }

    [HarmonyPatch(typeof(CompDrug), nameof(CompDrug.PostIngested))]
    internal static class Patch_CompDrug_PostIngested_CostDrugBlock
    {
        private static bool Prefix(CompDrug __instance, Pawn ingester)
        {
            return !(__instance?.parent?.def?.IsDrug == true &&
                     EquivalentDispersalUtility.HasCost(ingester));
        }
    }
}
