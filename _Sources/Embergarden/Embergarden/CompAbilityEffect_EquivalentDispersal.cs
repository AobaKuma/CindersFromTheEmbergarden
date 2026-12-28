using RimWorld;
using Verse;
using Verse.AI;

namespace Embergarden
{
    public class CompProperties_AbilityEquivalentDispersal : CompProperties_AbilityEffect
    {
        public float radius = 6f;

        public CompProperties_AbilityEquivalentDispersal()
        {
            compClass = typeof(CompAbilityEffect_EquivalentDispersal);
        }
    }

    public class CompAbilityEffect_EquivalentDispersal : CompAbilityEffect
    {
        private CompProperties_AbilityEquivalentDispersal Props =>
            (CompProperties_AbilityEquivalentDispersal)props;

        public override void Apply(LocalTargetInfo target, LocalTargetInfo dest)
        {
            base.Apply(target, dest);
            Pawn caster = parent.pawn;
            if (caster == null || caster.Dead || caster.Map == null)
            {
                return;
            }

            Map map = caster.Map;
            IntVec3 center = target.IsValid ? target.Cell : caster.Position;
            foreach (Thing thing in GenRadial.RadialDistinctThingsAround(
                         center, map, Props.radius, true))
            {
                if (!(thing is Pawn pawn) || pawn.Dead || pawn.Faction != caster.Faction)
                {
                    continue;
                }

                EquivalentDispersalClearResult cleared = EquivalentDispersalUtility.ClearNegativeHediffs(pawn);
                EquivalentDispersalUtility.ApplyCost(pawn, cleared.TotalSeverity);
                EquivalentDispersalTraitUtility.ApplyPermanentTraits(
                    pawn,
                    cleared.ClearedBrainCondition,
                    cleared.ClearedAddictionCount,
                    cleared.ClearedGoldenCubeHediff,
                    cleared.ClearedGhoul,
                    TraitGainSource.EquivalentDispersal);
            }
        }
    }
}
