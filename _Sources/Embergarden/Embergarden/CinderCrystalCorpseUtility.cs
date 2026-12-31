using System.Collections.Generic;
using RimWorld;
using Verse;

namespace Embergarden
{
    internal static class CinderCrystalCorpseUtility
    {
        internal static bool IsButcherRecipe(RecipeDef recipe)
        {
            if (recipe == null)
            {
                return false;
            }

            if (recipe.defName == "ButcherCorpseFlesh" ||
                recipe.defName == "ButcherCorpseMechanoid")
            {
                return true;
            }

            if (recipe.specialProducts != null)
            {
                for (int i = 0; i < recipe.specialProducts.Count; i++)
                {
                    if (recipe.specialProducts[i] == SpecialProductType.Butchery)
                    {
                        return true;
                    }
                }
            }

            return false;
        }

        private const int MaxHediffRemovalAttempts = 64;
        private static int resurrectionAllowedDepth;
        private static int destructionAllowedDepth;

        internal static bool IsResurrectionAllowed =>
            resurrectionAllowedDepth > 0;

        internal static bool IsDestructionAllowed =>
            destructionAllowedDepth > 0;

        internal static void ResetTransientState()
        {
            resurrectionAllowedDepth = 0;
            destructionAllowedDepth = 0;
        }

        internal static bool HasCrystalCorpse(Pawn pawn)
        {
            HediffDef marker = Cider_DefOf.Cinder_CrystalCorpse;
            return marker != null && pawn?.health?.hediffSet?.HasHediff(marker) == true;
        }

        internal static bool IsCrystalCorpse(Corpse corpse)
        {
            return corpse != null && HasCrystalCorpse(corpse.InnerPawn);
        }

        internal static bool IsCrystalCorpsePawn(Pawn pawn)
        {
            return pawn != null && pawn.Dead && HasCrystalCorpse(pawn);
        }

        internal static bool HasExhaustedCinderResurrection(Pawn pawn)
        {
            HediffSet hediffSet = pawn?.health?.hediffSet;
            if (hediffSet == null)
            {
                return false;
            }

            bool hasResurrection = false;
            foreach (HediffComp_LimitedResurrect resurrect in
                     hediffSet.GetHediffComps<HediffComp_LimitedResurrect>())
            {
                hasResurrection = true;
                if (resurrect != null && resurrect.ResurrectCharges > 0)
                {
                    return false;
                }
            }

            return hasResurrection;
        }

        internal static void PushResurrectionAllowed()
        {
            resurrectionAllowedDepth++;
        }

        internal static void PopResurrectionAllowed()
        {
            if (resurrectionAllowedDepth > 0)
            {
                resurrectionAllowedDepth--;
            }
        }

        internal static void PushDestructionAllowed()
        {
            destructionAllowedDepth++;
        }

        internal static void PopDestructionAllowed()
        {
            if (destructionAllowedDepth > 0)
            {
                destructionAllowedDepth--;
            }
        }

        internal static void AddMarker(Pawn pawn)
        {
            HediffDef marker = Cider_DefOf.Cinder_CrystalCorpse;
            if (pawn?.health?.hediffSet == null || marker == null ||
                pawn.health.hediffSet.HasHediff(marker))
            {
                return;
            }

            pawn.health.AddHediff(HediffMaker.MakeHediff(marker, pawn));
        }

        internal static void RemoveMarker(Pawn pawn)
        {
            HediffDef marker = Cider_DefOf.Cinder_CrystalCorpse;
            HediffSet hediffSet = pawn?.health?.hediffSet;
            if (marker == null || hediffSet == null)
            {
                return;
            }

            Hediff hediff = hediffSet.GetFirstHediffOfDef(marker);
            int attempts = 0;
            while (hediff != null && attempts++ < MaxHediffRemovalAttempts)
            {
                pawn.health.RemoveHediff(hediff);
                hediff = hediffSet.GetFirstHediffOfDef(marker);
            }

            if (hediff != null)
            {
                Log.Warning("[Embergarden] Failed to remove Cinder_CrystalCorpse from " +
                            $"{pawn} after {MaxHediffRemovalAttempts} attempts. " +
                            "Another mod may be preventing hediff removal.");
            }
        }

        internal static void RemoveComaAndReleaseUnlock(Pawn pawn)
        {
            HediffSet hediffSet = pawn?.health?.hediffSet;
            if (hediffSet == null)
            {
                return;
            }

            HediffDef coma = Cider_DefOf.Cinder_ResurrectComa;
            if (coma != null)
            {
                Hediff hediff = hediffSet.GetFirstHediffOfDef(coma);
                int attempts = 0;
                while (hediff != null && attempts++ < MaxHediffRemovalAttempts)
                {
                    pawn.health.RemoveHediff(hediff);
                    hediff = hediffSet.GetFirstHediffOfDef(coma);
                }

                if (hediff != null)
                {
                    Log.Warning("[Embergarden] Failed to remove Cinder_ResurrectComa from " +
                                $"{pawn} after {MaxHediffRemovalAttempts} attempts. " +
                                "Another mod may be preventing hediff removal.");
                }
            }

            foreach (HediffComp_Regen regen in hediffSet.GetHediffComps<HediffComp_Regen>())
            {
                regen?.ReleaseComaUnlock();
            }
        }

        internal static void BecomeCrystalCorpse(Pawn pawn)
        {
            if (pawn?.health?.hediffSet == null || HasCrystalCorpse(pawn) ||
                !HasExhaustedCinderResurrection(pawn))
            {
                return;
            }

            AddMarker(pawn);
            RemoveComaAndReleaseUnlock(pawn);
            CinderResurrectionUtility.Purge(pawn);
            PrepareCorpse(pawn.Corpse);
        }

        private static void PrepareCorpse(Corpse corpse)
        {
            if (corpse == null)
            {
                return;
            }

            CompRottable rottable = corpse.GetComp<CompRottable>();
            if (rottable != null)
            {
                rottable.disabled = true;
                if (rottable.RotProgress > 0f)
                {
                    rottable.RotProgress = 0f;
                }
            }

            Thing fire = corpse.GetAttachment(ThingDefOf.Fire);
            if (fire != null)
            {
                fire.Destroy();
            }
        }

        internal static void AddCrystallizationComa(Pawn pawn)
        {
            HediffDef comaDef = Cider_DefOf.Cinder_ResurrectComa;
            if (pawn == null || comaDef == null ||
                pawn.health?.hediffSet == null ||
                pawn.health.hediffSet.HasHediff(comaDef))
            {
                return;
            }

            Hediff coma = HediffMaker.MakeHediff(comaDef, pawn);
            if (coma.TryGetComp<HediffComp_Disappears>() is HediffComp_Disappears disappears)
            {
                disappears.disappearsAfterTicks = 120000;
                disappears.ticksToDisappear = 120000;
            }

            pawn.health.forceDowned = true;
            pawn.health.AddHediff(coma);
            pawn.health.forceDowned = false;
        }

        internal static bool TryReviveCrystalCorpse(Corpse corpse, out Pawn revivedPawn)
        {
            revivedPawn = null;
            if (!IsCrystalCorpse(corpse) || corpse.Destroyed)
            {
                return false;
            }

            Pawn pawn = corpse.InnerPawn;
            if (pawn == null || !pawn.Dead)
            {
                return false;
            }

            PushResurrectionAllowed();
            bool revived;
            try
            {
                revived = ResurrectionUtility.TryResurrect(pawn, null);
            }
            finally
            {
                PopResurrectionAllowed();
            }

            if (!revived)
            {
                return false;
            }

            RemoveMarker(pawn);
            revivedPawn = pawn;
            return true;
        }

        internal static bool UseRegenerationSerumOnCrystalCorpse(
            Pawn user,
            Corpse corpse,
            Thing item)
        {
            if (!TryReviveCrystalCorpse(corpse, out Pawn revived))
            {
                return false;
            }

            AddCrystallizationComa(revived);
            ConsumeSerum(item, user);
            return true;
        }

        private static void ConsumeSerum(Thing item, Pawn user)
        {
            if (item == null || item.Destroyed)
            {
                return;
            }

            if (item is ThingWithComps thingWithComps)
            {
                foreach (CompUseEffect comp in thingWithComps.GetComps<CompUseEffect>())
                {
                    if (comp is CompUseEffect_ActivateHediffs ||
                        comp is CompUseEffect_DestroySelf)
                    {
                        continue;
                    }

                    comp.DoEffect(user);
                }
            }

            if (!item.Destroyed)
            {
                item.SplitOff(1).Destroy();
            }
        }
    }
}
