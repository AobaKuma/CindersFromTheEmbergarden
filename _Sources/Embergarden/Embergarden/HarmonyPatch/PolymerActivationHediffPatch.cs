using HarmonyLib;
using RimWorld;
using Verse;

namespace Embergarden
{
    /// <summary>
    /// While polymer activation is active, reject standard gameplay additions of
    /// non-injury bad hediffs, plus Golden Cube hediffs regardless of whether
    /// they are marked bad. The check is done at the common AddHediff entry
    /// point, so no scanning or cleanup is needed.
    /// </summary>
    [HarmonyPatch(typeof(Pawn_HealthTracker), nameof(Pawn_HealthTracker.AddHediff),
        new[] { typeof(Hediff), typeof(BodyPartRecord), typeof(DamageInfo?), typeof(DamageWorker.DamageResult) })]
    internal static class Patch_PawnHealthTracker_AddHediff_PolymerActivation
    {
        [HarmonyPriority(Priority.First)]
        private static bool Prefix(Pawn ___pawn, Hediff hediff)
        {
            if (___pawn == null || hediff?.def == null)
            {
                return true;
            }

            bool crystalCorpse = CinderCrystalCorpseUtility.IsCrystalCorpsePawn(___pawn);
            bool coma = CrystallizationComaUtility.HasComa(___pawn);
            if ((crystalCorpse || coma) &&
                (EquivalentDispersalUtility.IsCleansable(hediff) ||
                 CrystallizationComaUtility.IsPregnancyHediff(hediff.def) ||
                 CrystallizationComaUtility.IsMutantHediff(hediff)))
            {
                // Gene extraction on a crystallization-coma pawn needs its
                // regrowing/loss-shock hediffs to function. They are marked
                // isBad by vanilla, but are part of the extraction process
                // rather than hostile status effects.
                if (!(coma && !crystalCorpse &&
                      CrystallizationComaUtility.IsGeneExtractionHediff(hediff.def)))
                {
                    return false;
                }
            }

            if (___pawn.Dead)
            {
                return true;
            }

            // Cube Eradication makes the pawn permanently unable to receive any
            // Golden Cube hediff, good or bad.
            if (EquivalentDispersalUtility.IsGoldenCubeHediff(hediff.def) &&
                EquivalentDispersalTraitUtility.HasCubeEradication(___pawn))
            {
                return false;
            }

            // Neurotransmitter Replacement makes the pawn permanently unable
            // to receive any hediff brought by a drug.
            if (EquivalentDispersalTraitUtility.HasNeurotransmitterReplacement(___pawn) &&
                EquivalentDispersalTraitUtility.IsDrugHediff(hediff.def))
            {
                return false;
            }

            // Weary makes the pawn permanently unable to become addicted to
            // anything.
            if (EquivalentDispersalTraitUtility.HasWeary(___pawn) &&
                EquivalentDispersalTraitUtility.IsAddictionDef(hediff.def))
            {
                return false;
            }

            // While any Equivalent Dispersal cost hediff is active, drug
            // hediffs are rejected completely, including beneficial highs.
            if (EquivalentDispersalUtility.HasCost(___pawn) &&
                EquivalentDispersalTraitUtility.IsDrugHediff(hediff.def))
            {
                return false;
            }

            // Damage, missing parts, installed implants, cost hediffs, and good
            // non-cube hediffs remain outside both rejection scopes.
            if (!EquivalentDispersalUtility.IsCleansable(hediff))
            {
                return true;
            }

            // The Equivalent Dispersal cost effect always rejects bad statuses
            // while it is active, independently of the polymer options.
            if (EquivalentDispersalUtility.HasCost(___pawn))
            {
                return false;
            }

            // The polymer rejection is disabled under the Vanilla Style Rebalance
            // setting, or when the Reality Stabilizer mod option is enabled.
            if (CinderMod.settings != null && (CinderMod.Nerf || CinderMod.RealityStabilizer))
            {
                return true;
            }

            HediffSet hediffSet = ___pawn.health?.hediffSet;
            if (hediffSet == null || !hediffSet.HasHediff(Cider_DefOf.Cinder_PolymerActivation))
            {
                return true;
            }

            return false;
        }
    }
}
