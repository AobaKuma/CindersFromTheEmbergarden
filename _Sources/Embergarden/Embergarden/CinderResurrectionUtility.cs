using Verse;

namespace Embergarden
{
    internal static class CinderResurrectionUtility
    {
        internal static void Purge(Pawn pawn)
        {
            if (pawn?.health?.hediffSet == null)
            {
                return;
            }

            bool clearedGhoul = EquivalentDispersalTraitUtility.ClearGhoul(pawn);
            int clearedAddictionCount = 0;
            bool clearedBrainCondition = false;
            for (int i = pawn.health.hediffSet.hediffs.Count; i > 0; i--)
            {
                Hediff hediff = pawn.health.hediffSet.hediffs[i - 1];
                if (!hediff.def.isBad)
                {
                    continue;
                }

                if (EquivalentDispersalTraitUtility.IsAddiction(hediff))
                {
                    clearedAddictionCount++;
                }

                if (EquivalentDispersalUtility.IsCleansable(hediff) &&
                    EquivalentDispersalTraitUtility.IsBrainCondition(hediff))
                {
                    clearedBrainCondition = true;
                }

                pawn.health.RemoveHediff(hediff);
            }

            if (clearedGhoul)
            {
                EquivalentDispersalTraitUtility.ApplyGhoulCostTrait(
                    pawn,
                    TraitGainSource.CrystallizationComa);
                return;
            }

            if (clearedAddictionCount > 0)
            {
                EquivalentDispersalTraitUtility.ApplyDependencyCostTraits(
                    pawn,
                    clearedAddictionCount,
                    TraitGainSource.CrystallizationComa);
            }

            if (clearedBrainCondition &&
                CinderMod.settings != null &&
                CinderMod.Nerf)
            {
                EquivalentDispersalTraitUtility.ApplyBrainConditionCostTrait(
                    pawn,
                    TraitGainSource.CrystallizationComa);
            }
        }
    }
}
