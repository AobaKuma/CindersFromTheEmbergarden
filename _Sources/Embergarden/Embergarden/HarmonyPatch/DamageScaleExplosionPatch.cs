using System;
using HarmonyLib;
using RimWorld;

namespace Embergarden
{
    /// <summary>
    /// Marks damage generated synchronously by this mod's CompExplosive detonations.
    /// This lets the global damage patch cover ability-created traps even when the
    /// ultimate DamageInfo does not retain a reference to the original mod thing.
    /// </summary>
    internal static class CinderExplosionScaleContext
    {
        private static int depth;

        public static bool IsActive => depth > 0;

        public static void Enter()
        {
            depth++;
        }

        public static void Exit()
        {
            if (depth > 0)
            {
                depth--;
            }
        }
    }

    [HarmonyPatch(typeof(CompExplosive), "Detonate")]
    internal static class Patch_CompExplosive_Detonate_CinderDamageScale
    {
        private static void Prefix(CompExplosive __instance, out bool __state)
        {
            __state = false;
            if (CinderMod.settings == null || !CinderMod.Nerf || CinderMod.CombatExtendedActive)
            {
                return;
            }

            if (__instance?.parent?.def?.modContentPack != CinderMod.ContentPack)
            {
                return;
            }

            if (CinderMod.settings.DamageScalePercent >= 100f)
            {
                return;
            }

            CinderExplosionScaleContext.Enter();
            __state = true;
        }

        private static void Finalizer(Exception __exception, bool __state)
        {
            if (__state)
            {
                CinderExplosionScaleContext.Exit();
            }
        }
    }
}
