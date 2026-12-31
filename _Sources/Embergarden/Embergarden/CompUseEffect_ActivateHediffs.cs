using System;
using RimWorld;
using Verse;

namespace Embergarden
{
    public class CompUseEffect_ActivateHediffs : CompUseEffect
    {
        public override AcceptanceReport CanBeUsedBy(Pawn p)
        {
            HediffComp_LimitedResurrect resurrect = p.health.hediffSet
                .GetHediffComps<HediffComp_LimitedResurrect>()
                .FirstOrFallback(null);
            HediffComp_Regen regen = p.health.hediffSet
                .GetHediffComps<HediffComp_Regen>()
                .FirstOrFallback(null);
            return resurrect != null || regen != null
                ? true
                : "Cinder_NeedResurrectOrRegen".Translate();
        }

        public override void DoEffect(Pawn usedBy)
        {
            HediffComp_Regen regen = usedBy.health.hediffSet
                .GetHediffComps<HediffComp_Regen>()
                .FirstOrFallback(null);
            HediffComp_LimitedResurrect resurrect = usedBy.health.hediffSet
                .GetHediffComps<HediffComp_LimitedResurrect>()
                .FirstOrFallback(null);

            if (regen == null && resurrect == null)
            {
                return;
            }

            int uses = Math.Max(regen?.SerumUses ?? 0, resurrect?.SerumUses ?? 0) + 1;

            if (regen != null)
            {
                regen.SerumUses = uses;
                regen.Unlocked = true;
            }

            if (resurrect != null)
            {
                resurrect.SerumUses = uses;
                if (uses == 1)
                {
                    resurrect.ResurrectCharges = Math.Max(resurrect.ResurrectCharges, 1);
                }

                if (uses > 1 &&
                    (uses - 1) % CinderSerumUtility.UsesPerExtraResurrection == 0)
                {
                    resurrect.ResurrectCharges++;
                }
            }
        }
    }
}
