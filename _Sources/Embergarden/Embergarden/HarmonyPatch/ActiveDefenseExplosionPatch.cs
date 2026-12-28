using System;
using HarmonyLib;
using Verse;

namespace Embergarden
{
    /// <summary>
    /// Explosion damage is applied by <see cref="Explosion"/> over several ticks,
    /// rather than synchronously inside GenExplosion.DoExplosion. Mark each affected
    /// cell so the active-defense hediff can distinguish area damage from direct hits.
    /// </summary>
    internal static class ActiveDefenseExplosionContext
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

    [HarmonyPatch(typeof(Explosion), "AffectCell")]
    internal static class Patch_Explosion_AffectCell_ActiveDefense
    {
        private static void Prefix()
        {
            ActiveDefenseExplosionContext.Enter();
        }

        private static void Finalizer(Exception __exception)
        {
            ActiveDefenseExplosionContext.Exit();
        }
    }
}
