using Verse;

namespace Embergarden
{
    public class HediffCompProperties_ComaRegenUnlock : HediffCompProperties
    {
        public HediffCompProperties_ComaRegenUnlock()
        {
            compClass = typeof(HediffComp_ComaRegenUnlock);
        }
    }

    public class HediffComp_ComaRegenUnlock : HediffComp
    {
        public override void CompPostPostAdd(DamageInfo? dinfo)
        {
            base.CompPostPostAdd(dinfo);
            Apply();
        }

        public override void CompPostPostRemoved()
        {
            base.CompPostPostRemoved();
            if (Pawn?.health?.hediffSet == null)
            {
                return;
            }

            if (!Pawn.health.hediffSet.HasHediff(Cider_DefOf.Cinder_ResurrectComa))
            {
                Release();
            }
        }

        public override void CompPostTick(ref float severityAdjustment)
        {
            base.CompPostTick(ref severityAdjustment);
            if (Pawn == null || !Pawn.IsHashIntervalTick(60))
            {
                return;
            }

            Apply();
        }

        private void Apply()
        {
            if (Pawn?.health?.hediffSet == null)
            {
                return;
            }

            foreach (HediffComp_Regen regen in Pawn.health.hediffSet.GetHediffComps<HediffComp_Regen>())
            {
                regen.ApplyComaUnlock();
            }
        }

        private void Release()
        {
            if (Pawn?.health?.hediffSet == null)
            {
                return;
            }

            foreach (HediffComp_Regen regen in Pawn.health.hediffSet.GetHediffComps<HediffComp_Regen>())
            {
                regen.ReleaseComaUnlock();
            }
        }
    }
}
