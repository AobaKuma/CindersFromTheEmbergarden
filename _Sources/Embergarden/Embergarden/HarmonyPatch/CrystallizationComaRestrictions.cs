using System;
using System.Reflection;
using HarmonyLib;
using RimWorld;
using Verse;

namespace Embergarden
{
    // While a pawn is in crystallization coma, the subcore scanners cannot accept
    // them. This covers both the softscanner and the ripscanner.
    [HarmonyPatch(typeof(Building_SubcoreScanner), nameof(Building_SubcoreScanner.CanAcceptPawn))]
    internal static class Patch_BuildingSubcoreScanner_CanAcceptPawn_CrystallizationComa
    {
        private static bool Prefix(Pawn selPawn, ref AcceptanceReport __result)
        {
            if (!ModsConfig.BiotechActive || !CrystallizationComaUtility.IsComaOrCrystalCorpse(selPawn))
            {
                return true;
            }

            __result = "Cinder_CrystalComa_BlockedScan".Translate();
            return false;
        }
    }

    // If a coma pawn is already inside a scanner, hold the final scan tick so
    // the scanner cannot finish and produce a subcore while the coma is active.
    [HarmonyPatch(typeof(Building_SubcoreScanner), "Tick")]
    internal static class Patch_BuildingSubcoreScanner_Tick_CrystallizationComa
    {
        private static readonly FieldInfo FabricationTicksField =
            AccessTools.Field(typeof(Building_SubcoreScanner), "fabricationTicksLeft");

        private static void Prefix(Building_SubcoreScanner __instance)
        {
            if (!ModsConfig.BiotechActive || __instance == null ||
                FabricationTicksField == null ||
                __instance.State != SubcoreScannerState.Occupied ||
                !CrystallizationComaUtility.IsComaOrCrystalCorpse(__instance.Occupant))
            {
                return;
            }

            int remaining = (int)FabricationTicksField.GetValue(__instance);
            if (remaining < 2)
            {
                FabricationTicksField.SetValue(__instance, 2);
            }
        }
    }

    // ExtractHemogenPack is a surgery. A coma pawn cannot donate blood.
    [HarmonyPatch(typeof(Recipe_ExtractHemogen), nameof(Recipe_ExtractHemogen.AvailableOnNow))]
    internal static class Patch_RecipeExtractHemogen_AvailableOnNow_CrystallizationComa
    {
        private static void Postfix(Thing thing, ref bool __result)
        {
            if (__result && thing is Pawn pawn && CrystallizationComaUtility.IsComaOrCrystalCorpse(pawn))
            {
                __result = false;
            }
        }
    }

    [HarmonyPatch(typeof(Recipe_ExtractHemogen), nameof(Recipe_ExtractHemogen.AvailableReport))]
    internal static class Patch_RecipeExtractHemogen_AvailableReport_CrystallizationComa
    {
        private static void Postfix(Thing thing, ref AcceptanceReport __result)
        {
            if (thing is Pawn pawn && CrystallizationComaUtility.IsComaOrCrystalCorpse(pawn) && __result.Accepted)
            {
                __result = "Cinder_CrystalComa_BlockedSurgery".Translate();
            }
        }
    }

    [HarmonyPatch(typeof(Recipe_ExtractHemogen), nameof(Recipe_ExtractHemogen.ApplyOnPawn))]
    internal static class Patch_RecipeExtractHemogen_ApplyOnPawn_CrystallizationComa
    {
        private static bool Prefix(Pawn pawn)
        {
            return !CrystallizationComaUtility.IsComaOrCrystalCorpse(pawn);
        }
    }

    // ExtractOvum is implemented through Recipe_AddHediff.ApplyOnPawn.
    [HarmonyPatch(typeof(Recipe_AddHediff), nameof(Recipe_AddHediff.IsValidNow))]
    internal static class Patch_RecipeAddHediff_IsValidNow_CrystallizationComa
    {
        private static void Postfix(Recipe_AddHediff __instance, Thing thing, ref bool __result)
        {
            if (__result && __instance is Recipe_ExtractOvum &&
                thing is Pawn pawn && CrystallizationComaUtility.IsComaOrCrystalCorpse(pawn))
            {
                __result = false;
            }
        }
    }

    [HarmonyPatch(typeof(Recipe_ExtractOvum), nameof(Recipe_ExtractOvum.AvailableReport))]
    internal static class Patch_RecipeExtractOvum_AvailableReport_CrystallizationComa
    {
        private static void Postfix(Thing thing, ref AcceptanceReport __result)
        {
            if (thing is Pawn pawn && CrystallizationComaUtility.IsComaOrCrystalCorpse(pawn) && __result.Accepted)
            {
                __result = "Cinder_CrystalComa_BlockedSurgery".Translate();
            }
        }
    }

    [HarmonyPatch(typeof(Recipe_AddHediff), nameof(Recipe_AddHediff.ApplyOnPawn))]
    internal static class Patch_RecipeAddHediff_ApplyOnPawn_CrystallizationComa
    {
        private static bool Prefix(Recipe_AddHediff __instance, Pawn pawn)
        {
            return !(__instance is Recipe_ExtractOvum && CrystallizationComaUtility.IsComaOrCrystalCorpse(pawn));
        }
    }

    // Implanting an embryo would establish a pregnancy. The AddHediff guard also
    // rejects the resulting Hediff_Pregnant, but skip the surgery before it can
    // consume or lose the embryo.
    [HarmonyPatch(typeof(Recipe_ImplantEmbryo), nameof(Recipe_ImplantEmbryo.ApplyOnPawn))]
    internal static class Patch_RecipeImplantEmbryo_ApplyOnPawn_CrystallizationComa
    {
        private static bool Prefix(Pawn pawn)
        {
            return !CrystallizationComaUtility.IsComaOrCrystalCorpse(pawn);
        }
    }

    // All normal organ-removal/replacement surgeries eventually call these
    // helpers to drop the removed organ and its implant items. For an inner
    // organ of a coma pawn, replace that output with a single polymer aggregate.
    [HarmonyPatch(typeof(MedicalRecipesUtility), nameof(MedicalRecipesUtility.SpawnNaturalPartIfClean))]
    internal static class Patch_MedicalRecipesUtility_SpawnNaturalPartIfClean_CrystallizationComa
    {
        private static bool Prefix(Pawn pawn, BodyPartRecord part, IntVec3 pos, Map map)
        {
            if (!CrystallizationComaUtility.IsComaOrCrystalCorpse(pawn) || part == null ||
                part.depth != BodyPartDepth.Inside)
            {
                return true;
            }

            ThingDef aggregateDef = Cider_DefOf.Cinder_PolymerAggregate;
            if (aggregateDef != null)
            {
                Thing aggregate = ThingMaker.MakeThing(aggregateDef);
                if (!GenPlace.TryPlaceThing(aggregate, pos, map, ThingPlaceMode.Near))
                {
                    Log.Warning($"[Embergarden] 晶化昏迷器官移除时无法放置聚合物组织团 {pawn}");
                }
            }

            return false;
        }
    }

    [HarmonyPatch(typeof(MedicalRecipesUtility), nameof(MedicalRecipesUtility.SpawnThingsFromHediffs))]
    internal static class Patch_MedicalRecipesUtility_SpawnThingsFromHediffs_CrystallizationComa
    {
        private static bool Prefix(Pawn pawn, BodyPartRecord part)
        {
            return !(CrystallizationComaUtility.IsComaOrCrystalCorpse(pawn) && part != null &&
                     part.depth == BodyPartDepth.Inside);
        }
    }
}
