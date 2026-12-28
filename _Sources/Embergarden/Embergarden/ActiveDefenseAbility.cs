using RimWorld;
using Verse;

namespace Embergarden
{
    public class CompProperties_AbilityActiveDefenseMode : CompProperties_AbilityEffect
    {
        public HediffDef hediffDef;
        public bool replaceExisting = true;

        public CompProperties_AbilityActiveDefenseMode()
        {
            compClass = typeof(CompAbilityEffect_ActiveDefenseMode);
        }
    }

    public class CompAbilityEffect_ActiveDefenseMode : CompAbilityEffect
    {
        private CompProperties_AbilityActiveDefenseMode ModeProps =>
            (CompProperties_AbilityActiveDefenseMode)props;

        public override void Apply(LocalTargetInfo target, LocalTargetInfo dest)
        {
            base.Apply(target, dest);

            Pawn pawn = parent.pawn;
            if (pawn == null || pawn.Dead || pawn.health == null || ModeProps.hediffDef == null)
            {
                return;
            }

            Hediff existing = pawn.health.hediffSet.GetFirstHediffOfDef(ModeProps.hediffDef);
            if (existing != null)
            {
                if (!ModeProps.replaceExisting)
                {
                    return;
                }
                ActiveDefenseHediffRemovalContext.Enter();
                try
                {
                    pawn.health.RemoveHediff(existing);
                }
                finally
                {
                    ActiveDefenseHediffRemovalContext.Exit();
                }
            }

            pawn.health.AddHediff(HediffMaker.MakeHediff(ModeProps.hediffDef, pawn));
            ActiveDefenseAuraUtility.NotifyHostActivated(pawn);
        }

        // The effect is always applied to the caster. The target exists only so the
        // ability can be selected by the combat AI as an offensive, ranged ability.
        public override bool CanApplyOn(LocalTargetInfo target, LocalTargetInfo dest)
        {
            return true;
        }

        public override bool Valid(LocalTargetInfo target, bool throwMessages = false)
        {
            return true;
        }
    }
}
