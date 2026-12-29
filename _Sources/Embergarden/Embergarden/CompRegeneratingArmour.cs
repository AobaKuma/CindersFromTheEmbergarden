using RimWorld;
using UnityEngine;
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
            {
                var regenProps = PlateDef?.CompProps<HediffCompProperties_RegeneratingArmour>();
                if (regenProps != null)
                {
                    ticksToReset = regenProps.resetDelaySeconds > 0f
                        ? Mathf.Max(1, Mathf.RoundToInt(regenProps.resetDelaySeconds * GenTicks.TicksPerRealSecond))
                        : 0;
                }
                else
                {
                    ticksToReset = Shield.startingTicksToReset;
                }
            }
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

    public class Hediff_RegeneratingArmour : HediffWithComps
    {
        public override bool ShouldRemove
        {
            get
            {
                if (comps != null)
                {
                    for (int i = 0; i < comps.Count; i++)
                    {
                        if (comps[i].CompShouldRemove)
                            return true;
                    }
                }
                return false;
            }
        }
    }

    public class HediffCompProperties_RegeneratingArmour : HediffCompProperties_ProtectiveShield
    {
        public float resetDelaySeconds = 20f;
        public float rechargePerSecond = 5f;
        public int absorbPriority = 100;

        public HediffCompProperties_RegeneratingArmour()
        {
            compClass = typeof(HediffComp_RegeneratingArmour);
        }
    }

    public class HediffComp_RegeneratingArmour : HediffComp_ProtectiveShield
    {
        private const int RechargeStatCacheTicks = 60;
        public Apparel apparel;
        private int ticksUntilRecharge;
        private Apparel cachedStatApparel;
        private float cachedApparelRechargeRate;
        private int nextRechargeStatTick = -1;

        private HediffCompProperties_RegeneratingArmour RegenProps => props as HediffCompProperties_RegeneratingArmour;
        public float ResetDelaySeconds => RegenProps?.resetDelaySeconds ?? 20f;
        public float RechargePerSecond => RegenProps?.rechargePerSecond ?? 5f;
        public override int AbsorbPriority => RegenProps?.absorbPriority ?? 100;
        public override float MaxHitpoints => Props.hitpoints;

        public override void CompPostMake()
        {
            base.CompPostMake();
            Hitpoints = MaxHitpoints;
        }

        public override string BarLabel
        {
            get
            {
                if (ticksUntilRecharge <= 0)
                {
                    return base.BarLabel;
                }

                int seconds = Mathf.CeilToInt((float)ticksUntilRecharge / GenTicks.TicksPerRealSecond);
                return $"{Hitpoints:F1} / {MaxHitpoints} " + "Cinder_Regen_RechargeSeconds".Translate(seconds).ToString();
            }
        }

        protected override void OnDepleted()
        {
            if (apparel != null && !apparel.Destroyed && apparel.GetComp<CompRegeneratingArmour>() != null)
            {
                base.OnDepleted();
                return;
            }
            ticksUntilRecharge = Mathf.Max(0, Mathf.RoundToInt(ResetDelaySeconds * GenTicks.TicksPerRealSecond));
        }

        public override void CompPostTick(ref float severityAdjustment)
        {
            if (ticksUntilRecharge > 0)
            {
                ticksUntilRecharge--;
                return;
            }

            if (Hitpoints >= MaxHitpoints) return;

            // The armour plate item adds this hediff directly, without an apparel source.
            float apparelRechargeRate = GetApparelRechargeRate();
            float hpPerSecond = apparelRechargeRate > 0f
                ? apparelRechargeRate * MaxHitpoints
                : RechargePerSecond;
            if (hpPerSecond > 0f)
                Hitpoints += hpPerSecond / GenTicks.TicksPerRealSecond;
        }

        private float GetApparelRechargeRate()
        {
            if (apparel == null || apparel.Destroyed)
            {
                cachedStatApparel = null;
                cachedApparelRechargeRate = 0f;
                nextRechargeStatTick = -1;
                return 0f;
            }

            int now = Find.TickManager.TicksGame;
            if (!ReferenceEquals(cachedStatApparel, apparel) || nextRechargeStatTick < 0 || now >= nextRechargeStatTick)
            {
                cachedApparelRechargeRate = apparel.GetStatValue(StatDefOf.EnergyShieldRechargeRate);
                cachedStatApparel = apparel;
                nextRechargeStatTick = now + RechargeStatCacheTicks;
            }
            return cachedApparelRechargeRate;
        }

        public override void CompPostPostRemoved()
        {
            apparel?.GetComp<CompRegeneratingArmour>()?.PlateRemoved(DurablePercent);
        }

        public override void CompPostMerged(Hediff other)
        {
            base.CompPostMerged(other);
            if (Hitpoints > 0f)
                ticksUntilRecharge = 0;
        }

        public override void CompExposeData()
        {
            base.CompExposeData();
            Scribe_References.Look(ref apparel, "plateApparel");
            Scribe_Values.Look(ref ticksUntilRecharge, "ticksUntilRecharge", 0);
            if (Scribe.mode == LoadSaveMode.PostLoadInit)
            {
                cachedStatApparel = null;
                cachedApparelRechargeRate = 0f;
                nextRechargeStatTick = -1;
            }
        }
    }
}
