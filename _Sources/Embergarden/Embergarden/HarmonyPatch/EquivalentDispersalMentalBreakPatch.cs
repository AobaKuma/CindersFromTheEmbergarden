using HarmonyLib;
using RimWorld;
using Verse;
using Verse.AI;

namespace Embergarden
{
    [HarmonyPatch(typeof(MentalBreaker), nameof(MentalBreaker.TryDoMentalBreak))]
    internal static class Patch_MentalBreaker_TryDoMentalBreak_EquivalentDispersalGrief
    {
        private static void Prefix(Pawn ___pawn, ref MentalBreakDef breakDef)
        {
            if (___pawn == null || breakDef == null)
            {
                return;
            }

            string forcedBreakDefName = null;
            if (EquivalentDispersalUtility.HasGluttony(___pawn))
            {
                forcedBreakDefName = "Binging_Food";
            }
            else if (EquivalentDispersalUtility.HasGrief(___pawn))
            {
                forcedBreakDefName = "Wander_Sad";
            }

            if (forcedBreakDefName == null)
            {
                return;
            }

            MentalBreakDef forcedBreak = DefDatabase<MentalBreakDef>.GetNamedSilentFail(forcedBreakDefName);
            if (forcedBreak != null)
            {
                breakDef = forcedBreak;
            }
        }
    }
}
