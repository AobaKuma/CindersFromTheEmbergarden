using RimWorld;
using RimWorld.Planet;
using Verse;

namespace Embergarden
{
    public class CompProperties_AbilityUseInterval : CompProperties_AbilityEffect
    {
        public int cooldownTicks = 300;

        public CompProperties_AbilityUseInterval()
        {
            compClass = typeof(CompAbilityEffect_AbilityUseInterval);
        }
    }

    public class CompAbilityEffect_AbilityUseInterval : CompAbilityEffect
    {
        private int nextUseTick;

        public CompProperties_AbilityUseInterval Props =>
            (CompProperties_AbilityUseInterval)props;

        public override bool CanCast => GenTicks.TicksGame >= nextUseTick;

        public override void Apply(LocalTargetInfo target, LocalTargetInfo dest)
        {
            nextUseTick = GenTicks.TicksGame + Props.cooldownTicks;
        }

        public override void Apply(GlobalTargetInfo target)
        {
            nextUseTick = GenTicks.TicksGame + Props.cooldownTicks;
        }

        public override bool GizmoDisabled(out string reason)
        {
            int remaining = nextUseTick - GenTicks.TicksGame;
            if (remaining > 0)
            {
                reason = "AbilityOnCooldown".Translate(remaining.ToStringTicksToPeriod()).Resolve();
                return true;
            }

            reason = null;
            return false;
        }

        public override string CompInspectStringExtra()
        {
            int remaining = nextUseTick - GenTicks.TicksGame;
            if (remaining > 0)
            {
                return "AbilityOnCooldown".Translate(remaining.ToStringTicksToPeriod()).Resolve();
            }

            return null;
        }

        public override void PostExposeData()
        {
            base.PostExposeData();
            Scribe_Values.Look(ref nextUseTick, "nextUseTick", 0);
        }
    }
}
