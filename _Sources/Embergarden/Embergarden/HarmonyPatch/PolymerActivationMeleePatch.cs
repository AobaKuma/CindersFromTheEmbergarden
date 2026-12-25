using System;
using System.Collections.Generic;
using System.Reflection;
using HarmonyLib;
using RimWorld;
using Verse;

namespace Embergarden
{
    /// <summary>
    /// Marks the synchronous damage application of a melee attack, including
    /// extra/surprise melee damages that have no usable source information.
    /// Uses unique tokens so postfix and finalizer cleanup are both safe.
    /// </summary>
    internal static class PolymerActivationMeleeContext
    {
        private static readonly List<int> activeTokens = new List<int>();
        private static int nextToken;

        public static bool IsActive => activeTokens.Count > 0;

        public static int Enter()
        {
            int token = ++nextToken;
            activeTokens.Add(token);
            return token;
        }

        public static void Exit(int token)
        {
            activeTokens.Remove(token);
        }
    }

    [HarmonyPatch(typeof(Verb_MeleeAttackDamage), "ApplyMeleeDamageToTarget")]
    internal static class Patch_VerbMeleeAttackDamage_PolymerActivation
    {
        private static void Prefix(out int __state)
        {
            __state = PolymerActivationMeleeContext.Enter();
        }

        // Clear the context before other postfixes run, so area effects spawned
        // by a melee postfix are not treated as melee damage.
        [HarmonyPriority(Priority.First)]
        private static void Postfix(int __state)
        {
            PolymerActivationMeleeContext.Exit(__state);
        }

        private static void Finalizer(Exception __exception, int __state)
        {
            PolymerActivationMeleeContext.Exit(__state);
        }
    }

    // Runs before Pawn.PreApplyDamage multiplies in gene and hediff damage
    // factors, so the reduction happens before normal damage mitigation.
    [HarmonyPatch(typeof(Pawn), "PreApplyDamage")]
    internal static class Patch_Pawn_PreApplyDamage_PolymerActivation
    {
        private static void Prefix(Pawn __instance, ref DamageInfo dinfo)
        {
            if (!PolymerActivationMeleeContext.IsActive || CinderMod.RealityStabilizer)
            {
                return;
            }

            Hediff hediff = __instance.health?.hediffSet?
                .GetFirstHediffOfDef(Cider_DefOf.Cinder_PolymerActivation);
            HediffComp_PolymerActivation comp = hediff?.TryGetComp<HediffComp_PolymerActivation>();
            comp?.TryReduce(ref dinfo);
        }
    }

    // Combat Extended overrides ApplyMeleeDamageToTarget, so patch its version
    // too when CE is loaded. Reflection keeps CE optional.
    [HarmonyPatch]
    internal static class Patch_VerbMeleeAttackCE_PolymerActivation
    {
        private static readonly List<MethodBase> Targets = FindTargets();

        private static bool Prepare() => Targets.Count > 0;

        private static IEnumerable<MethodBase> TargetMethods() => Targets;

        private static List<MethodBase> FindTargets()
        {
            var targets = new List<MethodBase>();
            Type type = AccessTools.TypeByName("CombatExtended.Verb_MeleeAttackCE");
            if (type == null)
            {
                return targets;
            }

            MethodInfo method = AccessTools.Method(type, "ApplyMeleeDamageToTarget");
            if (method != null)
            {
                targets.Add(method);
            }
            return targets;
        }

        private static void Prefix(out int __state)
        {
            __state = PolymerActivationMeleeContext.Enter();
        }

        [HarmonyPriority(Priority.First)]
        private static void Postfix(int __state)
        {
            PolymerActivationMeleeContext.Exit(__state);
        }

        private static void Finalizer(Exception __exception, int __state)
        {
            PolymerActivationMeleeContext.Exit(__state);
        }
    }
}
