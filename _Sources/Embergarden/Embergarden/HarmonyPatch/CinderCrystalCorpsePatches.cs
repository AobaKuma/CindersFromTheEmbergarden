using System;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using HarmonyLib;
using RimWorld;
using Verse;
using Verse.AI;

namespace Embergarden
{
    [HarmonyPatch(typeof(Pawn), nameof(Pawn.Kill), new[] { typeof(DamageInfo?), typeof(Hediff) })]
    internal static class Patch_Pawn_Kill_CinderCrystalCorpse
    {
        private static void Postfix(Pawn __instance)
        {
            if (__instance == null || !__instance.Dead)
            {
                return;
            }

            if (!CinderCrystalCorpseUtility.HasExhaustedCinderResurrection(__instance))
            {
                return;
            }

            CinderCrystalCorpseUtility.BecomeCrystalCorpse(__instance);
        }
    }

    [HarmonyPatch(typeof(ResurrectionUtility), nameof(ResurrectionUtility.TryResurrect),
        new[] { typeof(Pawn), typeof(ResurrectionParams) })]
    internal static class Patch_ResurrectionUtility_TryResurrect_CinderCrystalCorpse
    {
        private static void Postfix(Pawn pawn, bool __result)
        {
            if (__result && CinderCrystalCorpseUtility.HasCrystalCorpse(pawn))
            {
                CinderCrystalCorpseUtility.RemoveMarker(pawn);
            }
        }
    }

    // JobDriver_Resurrect is shared by vanilla and modded resurrection items.
    // Allow the normal resurrection path, but reject items built for mutant
    // resurrection (for example, the ghoul resurrection serum).
    [HarmonyPatch(typeof(JobDriver_Resurrect), "Resurrect")]
    internal static class Patch_JobDriverResurrect_Resurrect_CinderCrystalCorpse
    {
        private static bool Prefix(JobDriver_Resurrect __instance)
        {
            Thing target = __instance?.job?.targetA.Thing;
            Thing item = __instance?.job?.targetB.Thing;
            if (!(target is Corpse corpse) ||
                !CinderCrystalCorpseUtility.IsCrystalCorpse(corpse) ||
                item == null)
            {
                return true;
            }

            if (IsMutantResurrectionItem(item))
            {
                return false;
            }

            return true;
        }

        private static bool IsMutantResurrectionItem(Thing item)
        {
            ThingWithComps thingWithComps = item as ThingWithComps;
            if (thingWithComps?.AllComps == null)
            {
                return false;
            }

            foreach (ThingComp comp in thingWithComps.AllComps)
            {
                if (comp is CompTargetable targetable &&
                    targetable.Props?.mutantFilter != null)
                {
                    return true;
                }

                if (comp is CompTargetEffect_Resurrect effect &&
                    effect.Props?.addsHediff != null &&
                    CrystallizationComaUtility.IsMutantHediffDef(effect.Props.addsHediff))
                {
                    return true;
                }
            }

            return false;
        }
    }

    [HarmonyPatch(typeof(Hediff_DeathRefusal), "Resurrect")]
    internal static class Patch_HediffDeathRefusal_Resurrect_CinderCrystalCorpse
    {
        private static void Prefix(out int __state)
        {
            CinderCrystalCorpseUtility.PushResurrectionAllowed();
            __state = 1;
        }

        private static void Finalizer(int __state)
        {
            if (__state == 1)
            {
                CinderCrystalCorpseUtility.PopResurrectionAllowed();
            }
        }
    }

    [HarmonyPatch(typeof(Corpse), nameof(Corpse.Destroy), new[] { typeof(DestroyMode) })]
    internal static class Patch_Corpse_Destroy_CinderCrystalCorpse
    {
        private static bool Prefix(Corpse __instance)
        {
            return !CinderCrystalCorpseUtility.IsCrystalCorpse(__instance) ||
                   CinderCrystalCorpseUtility.IsDestructionAllowed;
        }
    }

    [HarmonyPatch(typeof(Thing), nameof(Thing.PreApplyDamage))]
    internal static class Patch_Thing_PreApplyDamage_CinderCrystalCorpse
    {
        private static void Postfix(Thing __instance, ref bool absorbed)
        {
            if (!absorbed && __instance is Corpse corpse &&
                CinderCrystalCorpseUtility.IsCrystalCorpse(corpse))
            {
                absorbed = true;
            }
        }
    }

    [HarmonyPatch(typeof(StatExtension), nameof(StatExtension.GetStatValue))]
    internal static class Patch_StatExtension_GetStatValue_CinderCrystalCorpse
    {
        private static bool Prefix(Thing thing, StatDef stat, ref float __result)
        {
            if (stat != StatDefOf.Flammability &&
                stat != StatDefOf.Nutrition &&
                stat != StatDefOf.Beauty &&
                stat != StatDefOf.BeautyOutdoors)
            {
                return true;
            }

            if (thing is Corpse corpse && CinderCrystalCorpseUtility.IsCrystalCorpse(corpse))
            {
                __result = 0f;
                return false;
            }

            return true;
        }
    }

    [HarmonyPatch(typeof(Corpse), nameof(Corpse.GiveObservedHistoryEvent))]
    internal static class Patch_Corpse_GiveObservedHistoryEvent_CinderCrystalCorpse
    {
        private static void Postfix(Corpse __instance, ref HistoryEventDef __result)
        {
            if (CinderCrystalCorpseUtility.IsCrystalCorpse(__instance))
            {
                __result = null;
            }
        }
    }

    [HarmonyPatch(typeof(Corpse), "get_IngestibleNow")]
    internal static class Patch_Corpse_IngestibleNow_CinderCrystalCorpse
    {
        private static bool Prefix(Corpse __instance, ref bool __result)
        {
            if (!CinderCrystalCorpseUtility.IsCrystalCorpse(__instance))
            {
                return true;
            }

            __result = false;
            return false;
        }
    }

    [HarmonyPatch(typeof(CompRottable), "TickInterval")]
    internal static class Patch_CompRottable_TickInterval_CinderCrystalCorpse
    {
        private static bool Prefix(CompRottable __instance)
        {
            return !CinderCrystalCorpseUtility.IsCrystalCorpse(__instance?.parent as Corpse);
        }
    }

    [HarmonyPatch(typeof(CompRottable), nameof(CompRottable.RotImmediately))]
    internal static class Patch_CompRottable_RotImmediately_CinderCrystalCorpse
    {
        private static bool Prefix(CompRottable __instance)
        {
            return !CinderCrystalCorpseUtility.IsCrystalCorpse(__instance?.parent as Corpse);
        }
    }

    [HarmonyPatch(typeof(CompHarbingerTreeConsumable), "get_CanBeConsumed")]
    internal static class Patch_CompHarbingerTreeConsumable_CanBeConsumed_CinderCrystalCorpse
    {
        private static bool Prefix(CompHarbingerTreeConsumable __instance, ref bool __result)
        {
            if (!CinderCrystalCorpseUtility.IsCrystalCorpse(__instance?.parent as Corpse))
            {
                return true;
            }

            __result = false;
            return false;
        }
    }

    [HarmonyPatch(typeof(Bill), nameof(Bill.IsFixedOrAllowedIngredient), new[] { typeof(Thing) })]
    internal static class Patch_Bill_IsFixedOrAllowedIngredient_CinderCrystalCorpse
    {
        private static bool Prefix(Bill __instance, Thing thing, ref bool __result)
        {
            if (thing is Corpse corpse &&
                CinderCrystalCorpseUtility.IsCrystalCorpse(corpse) &&
                CinderCrystalCorpseUtility.IsButcherRecipe(__instance?.recipe))
            {
                __result = false;
                return false;
            }

            return true;
        }
    }

    [HarmonyPatch(typeof(Corpse), nameof(Corpse.ButcherProducts))]
    internal static class Patch_Corpse_ButcherProducts_CinderCrystalCorpse
    {
        private static bool Prefix(Corpse __instance, ref IEnumerable<Thing> __result)
        {
            if (!CinderCrystalCorpseUtility.IsCrystalCorpse(__instance))
            {
                return true;
            }

            __result = Enumerable.Empty<Thing>();
            return false;
        }
    }

    [HarmonyPatch(typeof(Pawn), nameof(Pawn.ButcherProducts))]
    internal static class Patch_Pawn_ButcherProducts_CinderCrystalCorpse
    {
        private static bool Prefix(Pawn __instance, ref IEnumerable<Thing> __result)
        {
            if (__instance == null ||
                (!CrystallizationComaUtility.HasComa(__instance) &&
                 !CinderCrystalCorpseUtility.IsCrystalCorpsePawn(__instance)))
            {
                return true;
            }

            __result = Enumerable.Empty<Thing>();
            return false;
        }
    }

    // Ingredient consumption is where the vanilla corpse-destroying recipes
    // (the crematorium, bioferrite extraction, etc.) actually call Destroy().
    // Butchery is deliberately excluded here so its bill filter remains the
    // only guard for butchering.
    [HarmonyPatch]
    internal static class Patch_ToilsRecipe_ConsumeIngredients_CinderCrystalCorpse
    {
        private static MethodBase TargetMethod()
        {
            return AccessTools.Method(typeof(Toils_Recipe), "ConsumeIngredients");
        }

        private static void Prefix(List<Thing> ingredients, RecipeDef recipe, ref int __state)
        {
            __state = 0;
            if (recipe == null || ingredients == null ||
                CinderCrystalCorpseUtility.IsButcherRecipe(recipe))
            {
                return;
            }

            bool hasCrystalCorpse = false;
            for (int i = 0; i < ingredients.Count; i++)
            {
                if (ingredients[i] is Corpse corpse &&
                    CinderCrystalCorpseUtility.IsCrystalCorpse(corpse))
                {
                    hasCrystalCorpse = true;
                    break;
                }
            }

            if (!hasCrystalCorpse)
            {
                return;
            }

            CinderCrystalCorpseUtility.PushDestructionAllowed();
            __state = 1;
        }

        private static void Finalizer(int __state)
        {
            if (__state == 1)
            {
                CinderCrystalCorpseUtility.PopDestructionAllowed();
            }
        }
    }

    // The vanilla colonist bar adds the inner pawns of fresh corpses on player
    // maps. A crystal corpse must not appear there as a portrait. This utility
    // is only called by ColonistBar for map/caravan display lists.
    [HarmonyPatch(typeof(PlayerPawnsDisplayOrderUtility), nameof(PlayerPawnsDisplayOrderUtility.Sort))]
    internal static class Patch_PlayerPawnsDisplayOrderUtility_Sort_CinderCrystalCorpse
    {
        private static void Prefix(List<Pawn> pawns)
        {
            if (pawns == null)
            {
                return;
            }

            for (int i = pawns.Count - 1; i >= 0; i--)
            {
                if (CinderCrystalCorpseUtility.IsCrystalCorpsePawn(pawns[i]))
                {
                    pawns.RemoveAt(i);
                }
            }
        }
    }

    [HarmonyPatch(typeof(RecipeWorker), nameof(RecipeWorker.ConsumeIngredient))]
    internal static class Patch_RecipeWorker_ConsumeIngredient_CinderCrystalCorpse
    {
        private static void Prefix(Thing ingredient, RecipeDef recipe, ref int __state)
        {
            __state = 0;
            if (recipe == null || CinderCrystalCorpseUtility.IsButcherRecipe(recipe) ||
                !(ingredient is Corpse corpse) ||
                !CinderCrystalCorpseUtility.IsCrystalCorpse(corpse))
            {
                return;
            }

            CinderCrystalCorpseUtility.PushDestructionAllowed();
            __state = 1;
        }

        private static void Finalizer(int __state)
        {
            if (__state == 1)
            {
                CinderCrystalCorpseUtility.PopDestructionAllowed();
            }
        }
    }

    [HarmonyPatch(typeof(Hediff_Shambler), nameof(Hediff_Shambler.StartRising))]
    internal static class Patch_HediffShambler_StartRising_CinderCrystalCorpse
    {
        private static bool Prefix(Pawn ___pawn)
        {
            return !CinderCrystalCorpseUtility.IsCrystalCorpsePawn(___pawn);
        }
    }

    [HarmonyPatch(typeof(MutantUtility), nameof(MutantUtility.CanResurrectAsShambler))]
    internal static class Patch_MutantUtility_CanResurrectAsShambler_CinderCrystalCorpse
    {
        private static void Postfix(Corpse corpse, ref bool __result)
        {
            if (__result &&
                (CinderCrystalCorpseUtility.IsCrystalCorpse(corpse) ||
                 CrystallizationComaUtility.HasComa(corpse?.InnerPawn)))
            {
                __result = false;
            }
        }
    }

    [HarmonyPatch(typeof(MutantUtility), nameof(MutantUtility.ResurrectAsShambler))]
    internal static class Patch_MutantUtility_ResurrectAsShambler_CinderCrystalCorpse
    {
        private static bool Prefix(Pawn pawn)
        {
            return !CinderCrystalCorpseUtility.HasCrystalCorpse(pawn) &&
                   !CrystallizationComaUtility.HasComa(pawn);
        }
    }

    [HarmonyPatch(typeof(MutantUtility), nameof(MutantUtility.SetFreshPawnAsMutant))]
    internal static class Patch_MutantUtility_SetFreshPawnAsMutant_CinderCrystalCorpse
    {
        private static bool Prefix(Pawn pawn)
        {
            return !CinderCrystalCorpseUtility.HasCrystalCorpse(pawn) &&
                   !CrystallizationComaUtility.HasComa(pawn);
        }
    }

    [HarmonyPatch(typeof(MutantUtility), nameof(MutantUtility.SetPawnAsMutantInstantly))]
    internal static class Patch_MutantUtility_SetPawnAsMutantInstantly_CinderCrystalCorpse
    {
        private static bool Prefix(Pawn pawn)
        {
            return !CinderCrystalCorpseUtility.HasCrystalCorpse(pawn) &&
                   !CrystallizationComaUtility.HasComa(pawn);
        }
    }

    [HarmonyPatch(typeof(Recipe_Surgery), nameof(Recipe_Surgery.AvailableOnNow))]
    internal static class Patch_RecipeSurgery_AvailableOnNow_CinderCrystalCorpse
    {
        private static bool Prefix(Thing thing, ref bool __result)
        {
            Pawn pawn = thing as Pawn;
            if (pawn == null && thing is Corpse corpse)
            {
                pawn = corpse.InnerPawn;
            }

            if (!CinderCrystalCorpseUtility.IsCrystalCorpsePawn(pawn))
            {
                return true;
            }

            __result = false;
            return false;
        }
    }

    [HarmonyPatch(typeof(Recipe_RemoveBodyPart), nameof(Recipe_RemoveBodyPart.GetPartsToApplyOn))]
    internal static class Patch_RecipeRemoveBodyPart_GetPartsToApplyOn_CinderCrystalCorpse
    {
        private static bool Prefix(Pawn pawn, ref IEnumerable<BodyPartRecord> __result)
        {
            if (!CinderCrystalCorpseUtility.IsCrystalCorpsePawn(pawn))
            {
                return true;
            }

            __result = Enumerable.Empty<BodyPartRecord>();
            return false;
        }
    }

    [HarmonyPatch]
    internal static class Patch_BillMedical_CompletableEver_CinderCrystalCorpse
    {
        private static MethodBase TargetMethod()
        {
            return AccessTools.PropertyGetter(typeof(Bill_Medical), nameof(Bill_Medical.CompletableEver));
        }

        private static bool Prefix(Bill_Medical __instance, ref bool __result)
        {
            Thing billGiver = __instance?.billStack?.billGiver as Thing;
            Pawn pawn = billGiver as Pawn;
            if (pawn == null && billGiver is Corpse corpse)
            {
                pawn = corpse.InnerPawn;
            }

            if (!CinderCrystalCorpseUtility.IsCrystalCorpsePawn(pawn))
            {
                return true;
            }

            __result = false;
            return false;
        }
    }
}
