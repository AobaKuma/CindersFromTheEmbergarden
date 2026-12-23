using System;
using System.Collections.Generic;
using HarmonyLib;
using Verse;

namespace Embergarden
{
    /// <summary>
    /// Tracks the synchronous application of a Thing/Pawn TakeDamage event.
    /// Injuries added during that event already had the coma logarithm applied to
    /// the DamageInfo, so they must not be reduced a second time at AddHediff.
    /// </summary>
    internal static class CrystallizationComaDamageContext
    {
        private static readonly HashSet<int> activeTokens = new HashSet<int>();
        private static readonly Dictionary<Pawn, int> activePawns = new Dictionary<Pawn, int>();
        private static int nextToken;

        public static bool IsActive(Pawn pawn)
        {
            return pawn != null && activePawns.TryGetValue(pawn, out int depth) && depth > 0;
        }

        public static int Enter(Pawn pawn)
        {
            if (pawn == null)
            {
                return 0;
            }

            int token = ++nextToken;
            activeTokens.Add(token);
            activePawns.TryGetValue(pawn, out int depth);
            activePawns[pawn] = depth + 1;
            return token;
        }

        public static void Exit(Pawn pawn, int token)
        {
            if (token == 0 || !activeTokens.Remove(token))
            {
                return;
            }

            if (pawn == null || !activePawns.TryGetValue(pawn, out int depth))
            {
                return;
            }

            if (depth <= 1)
            {
                activePawns.Remove(pawn);
            }
            else
            {
                activePawns[pawn] = depth - 1;
            }
        }
    }

    internal static class CrystallizationComaUtility
    {
        internal static HediffComp_LogarithmicArmor GetArmor(Pawn pawn)
        {
            if (pawn?.health?.hediffSet == null)
            {
                return null;
            }

            Hediff coma = pawn.health.hediffSet.GetFirstHediffOfDef(Cider_DefOf.Cinder_ResurrectComa);
            return coma?.TryGetComp<HediffComp_LogarithmicArmor>();
        }
    }

    [HarmonyPatch(typeof(Thing), "TakeDamage")]
    internal static class Patch_Thing_TakeDamage_CrystallizationComa
    {
        [HarmonyPriority(Priority.First)]
        private static void Prefix(Thing __instance, ref DamageInfo dinfo, out int __state)
        {
            __state = 0;
            if (!(__instance is Pawn pawn))
            {
                return;
            }

            HediffComp_LogarithmicArmor armor = CrystallizationComaUtility.GetArmor(pawn);
            if (armor == null)
            {
                return;
            }

            armor.TryReduce(ref dinfo);
            __state = CrystallizationComaDamageContext.Enter(pawn);
        }

        private static void Postfix(Thing __instance, int __state)
        {
            if (__instance is Pawn pawn)
            {
                CrystallizationComaDamageContext.Exit(pawn, __state);
            }
        }

        private static void Finalizer(Thing __instance, Exception __exception, int __state)
        {
            if (__instance is Pawn pawn)
            {
                CrystallizationComaDamageContext.Exit(pawn, __state);
            }
        }
    }

    [HarmonyPatch(typeof(Pawn_HealthTracker), nameof(Pawn_HealthTracker.AddHediff),
        new[] { typeof(Hediff), typeof(BodyPartRecord), typeof(DamageInfo?), typeof(DamageWorker.DamageResult) })]
    internal static class Patch_PawnHealthTracker_AddHediff_CrystallizationComa
    {
        [HarmonyPriority(Priority.First)]
        private static bool Prefix(Pawn ___pawn, Hediff hediff)
        {
            if (___pawn == null || !(hediff is Hediff_Injury injury))
            {
                return true;
            }
            if (CrystallizationComaDamageContext.IsActive(___pawn))
            {
                return true;
            }

            CrystallizationComaUtility.GetArmor(___pawn)?.TryReduceInjury(injury);
            return true;
        }
    }
}
