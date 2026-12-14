using RimWorld;
using Verse;

namespace Embergarden
{
    public class CompProperties_RegeneratingArmour : CompProperties
    {
        public HediffDef hediff;

        public CompProperties_RegeneratingArmour()
        {
            compClass = typeof(CompRegeneratingArmour);
        }
    }

    public class CompRegeneratingArmour : ThingComp
    {
        private float storedCharge = 1f;
        private int ticksToReset;

        private HediffDef PlateDef => ((CompProperties_RegeneratingArmour)props).hediff;
        private static CompProperties_Shield Shield => ThingDefOf.Apparel_ShieldBelt.GetCompProperties<CompProperties_Shield>();

        public override void Notify_Equipped(Pawn pawn)
        {
            if (ticksToReset == 0)
                AttachPlate(pawn);
        }

        private void AttachPlate(Pawn pawn)
        {
            var plate = pawn.health.AddHediff(PlateDef).TryGetComp<HediffComp_RegeneratingArmour>();
            plate.apparel = (Apparel)parent;
            plate.Hitpoints = storedCharge * plate.MaxHitpoints;
        }

        public override void Notify_Unequipped(Pawn pawn)
        {
            var hediff = pawn.health.hediffSet.GetFirstHediffOfDef(PlateDef);
            if (hediff != null)
                pawn.health.RemoveHediff(hediff);
        }

        public void PlateRemoved(float charge)
        {
            storedCharge = charge;
            if (charge == 0f)
                ticksToReset = Shield.startingTicksToReset;
        }

        public override void CompTick()
        {
            if (ticksToReset == 0 || ((Apparel)parent).Wearer is not Pawn wearer)
                return;

            if (--ticksToReset == 0)
            {
                storedCharge = Shield.energyOnReset;
                AttachPlate(wearer);
            }
        }

        public override void PostExposeData()
        {
            Scribe_Values.Look(ref storedCharge, "plateCharge", 1f);
            Scribe_Values.Look(ref ticksToReset, "plateTicksToReset");
        }
    }

    public class HediffComp_RegeneratingArmour : HediffComp_ProtectiveShield
    {
        public Apparel apparel;
        public override float MaxHitpoints => Props.hitpoints;

        public override void CompPostTick(ref float severityAdjustment)
        {
            if (Hitpoints < MaxHitpoints)
                Hitpoints += apparel.GetStatValue(StatDefOf.EnergyShieldRechargeRate) * MaxHitpoints / GenTicks.TicksPerRealSecond;
        }

        public override void CompPostPostRemoved()
        {
            apparel.GetComp<CompRegeneratingArmour>().PlateRemoved(DurablePercent);
        }

        public override void CompExposeData()
        {
            base.CompExposeData();
            Scribe_References.Look(ref apparel, "plateApparel");
        }
    }
}
