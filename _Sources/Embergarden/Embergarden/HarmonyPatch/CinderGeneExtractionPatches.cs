using System.Linq;
using System.Reflection;
using HarmonyLib;
using RimWorld;
using Verse;
using Verse.AI;

namespace Embergarden
{
    internal static class CinderGeneExtractionUtility
    {
        private static readonly MethodInfo CancelMethod =
            AccessTools.Method(typeof(Building_GeneExtractor), "Cancel");

        internal static HediffComp_GeneExtractionCount GetCountComp(Pawn pawn, bool addIfMissing)
        {
            Hediff coma = pawn?.health?.hediffSet?.GetFirstHediffOfDef(
                Cider_DefOf.Cinder_ResurrectComa);
            if (coma == null)
            {
                return null;
            }

            HediffComp_GeneExtractionCount comp =
                coma.TryGetComp<HediffComp_GeneExtractionCount>();
            if (comp != null || !addIfMissing || !(coma is HediffWithComps hediffWithComps) ||
                hediffWithComps.comps == null)
            {
                return comp;
            }

            comp = new HediffComp_GeneExtractionCount
            {
                parent = hediffWithComps,
                props = new HediffCompProperties_GeneExtractionCount()
            };
            hediffWithComps.comps.Add(comp);
            comp.CompPostMake();
            return comp;
        }

        internal static int GetGeneExtractions(Pawn pawn)
        {
            return GetCountComp(pawn, false)?.GeneExtractions ?? 0;
        }

        internal static void IncrementGeneExtractions(Pawn pawn)
        {
            HediffComp_GeneExtractionCount comp = GetCountComp(pawn, true);
            if (comp != null)
            {
                comp.GeneExtractions++;
            }
        }

        internal static void CancelExtraction(Building_GeneExtractor extractor)
        {
            CancelMethod?.Invoke(extractor, null);
        }
    }

    // Gene extraction normally completes two cycles and then kills the pawn
    // because it is still regrowing genes. Crystallization coma pawns are
    // allowed to complete two normal extractions, without the lethal second
    // cycle, and subsequent extraction attempts are cancelled with no output.
    [HarmonyPatch(typeof(Building_GeneExtractor), "Finish")]
    internal static class Patch_BuildingGeneExtractor_Finish_CinderGeneExtraction
    {
        private static bool Prefix(Building_GeneExtractor __instance)
        {
            if (__instance == null)
            {
                return true;
            }

            Pawn pawn = __instance.GetDirectlyHeldThings()?.FirstOrDefault() as Pawn;
            if (pawn == null || !CrystallizationComaUtility.HasComa(pawn) ||
                CinderCrystalCorpseUtility.IsCrystalCorpsePawn(pawn))
            {
                return true;
            }

            if (CinderGeneExtractionUtility.GetGeneExtractions(pawn) >= 2)
            {
                CinderGeneExtractionUtility.CancelExtraction(__instance);
                return false;
            }

            CinderGeneExtractionUtility.IncrementGeneExtractions(pawn);
            return true;
        }
    }

    // Avoid the misleading "extracting will kill" confirmation for a
    // crystallization coma; the gene extractor path above handles it safely.
    [HarmonyPatch(typeof(Building_GeneExtractor), "SelectPawn")]
    internal static class Patch_BuildingGeneExtractor_SelectPawn_CinderGeneExtraction
    {
        private static bool Prefix(Building_GeneExtractor __instance, Pawn pawn)
        {
            if (__instance == null || pawn == null ||
                !CrystallizationComaUtility.HasComa(pawn))
            {
                return true;
            }

            __instance.SelectedPawn = pawn;
            if (!pawn.IsPrisonerOfColony && !pawn.Downed)
            {
                pawn.jobs.TryTakeOrderedJob(
                    JobMaker.MakeJob(JobDefOf.EnterBuilding, __instance),
                    JobTag.Misc);
            }

            return false;
        }
    }

    // The second vanilla extraction would add another regrowing hediff
    // (merging to the lethal stage) and clear xenogenes. Remove the existing
    // regrowing hediff first so the second extraction remains safe and does
    // not remove the pawn's genes.
    [HarmonyPatch(typeof(GeneUtility), nameof(GeneUtility.ExtractXenogerm),
        new[] { typeof(Pawn), typeof(int) })]
    internal static class Patch_GeneUtility_ExtractXenogerm_CinderGeneExtraction
    {
        private static void Prefix(Pawn pawn)
        {
            if (pawn == null || !CrystallizationComaUtility.HasComa(pawn) ||
                CinderCrystalCorpseUtility.IsCrystalCorpsePawn(pawn) ||
                pawn.health?.hediffSet == null)
            {
                return;
            }

            Hediff replicating = pawn.health.hediffSet.GetFirstHediffOfDef(
                HediffDefOf.XenogermReplicating);
            while (replicating != null)
            {
                pawn.health.RemoveHediff(replicating);
                replicating = pawn.health.hediffSet.GetFirstHediffOfDef(
                    HediffDefOf.XenogermReplicating);
            }
        }
    }
}
