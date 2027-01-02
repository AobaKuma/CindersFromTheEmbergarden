using System;
using System.Reflection;
using HarmonyLib;
using RimWorld;
using Verse;

namespace Embergarden
{
    // Genetic Rim's roaming monstrosity incident assumes the eligible
    // AnimalGenetic pawn list is non-empty. If that list is empty on a save,
    // the incident throws while building its letter and WorldComponentTick
    // retries it every tick. Keep the failure from repeating indefinitely.
    [HarmonyPatch]
    internal static class Patch_GeneticRim_Monstrosities_Guard
    {
        private const int WarningKey = 0x260101;

        private static MethodBase TargetMethod()
        {
            Type type = AccessTools.TypeByName("GeneticRim.IncidentWorker_Monstrosities");
            return type == null
                ? null
                : AccessTools.Method(type, "TryExecuteWorker",
                    new[] { typeof(IncidentParms) });
        }

        private static bool Prepare()
        {
            return TargetMethod() != null;
        }

        private static Exception Finalizer(Exception __exception)
        {
            if (__exception is ArgumentOutOfRangeException)
            {
                Log.WarningOnce(
                    "[Embergarden] Suppressed a GeneticRim roaming monstrosities " +
                    "exception caused by an empty eligible animal list. The event " +
                    "was skipped for this cycle.", WarningKey);
                return null;
            }

            return __exception;
        }
    }
}
