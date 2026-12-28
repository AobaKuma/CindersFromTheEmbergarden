using System;
using System.Collections.Generic;
using HarmonyLib;
using RimWorld;
using Verse;

namespace Embergarden
{
    internal sealed class ActiveDefenseProjectileContextState
    {
        internal Pawn PreviousVictim;
        internal float PreviousTotalDamage;
        internal bool PreviousActive;
        internal bool Restored;
    }

    /// <summary>
    /// Groups the primary and extra damage events of one projectile impact so
    /// active defense can evaluate their combined damage against its threshold.
    /// </summary>
    internal static class ActiveDefenseProjectileContext
    {
        [ThreadStatic] private static Pawn activeVictim;
        [ThreadStatic] private static float activeTotalDamage;
        [ThreadStatic] private static bool active;

        internal static ActiveDefenseProjectileContextState Enter(Thing hitThing, float totalDamage)
        {
            var state = new ActiveDefenseProjectileContextState
            {
                PreviousVictim = activeVictim,
                PreviousTotalDamage = activeTotalDamage,
                PreviousActive = active
            };
            activeVictim = hitThing as Pawn;
            activeTotalDamage = totalDamage;
            active = activeVictim != null;
            return state;
        }

        internal static void Exit(ActiveDefenseProjectileContextState state)
        {
            if (state == null || state.Restored)
            {
                return;
            }

            state.Restored = true;
            activeVictim = state.PreviousVictim;
            activeTotalDamage = state.PreviousTotalDamage;
            active = state.PreviousActive;
        }

        internal static bool TryGetTotalDamage(Pawn target, out float totalDamage)
        {
            if (active && ReferenceEquals(activeVictim, target))
            {
                totalDamage = activeTotalDamage;
                return true;
            }

            totalDamage = 0f;
            return false;
        }

        internal static float GetThresholdAmount(Pawn target, in DamageInfo dinfo)
        {
            return TryGetTotalDamage(target, out float totalDamage) ? totalDamage : dinfo.Amount;
        }

        internal static float CalculateTotal(float mainDamage, IEnumerable<ExtraDamage> extras)
        {
            float total = mainDamage;
            if (extras == null)
            {
                return total;
            }

            foreach (ExtraDamage extra in extras)
            {
                if (extra != null)
                {
                    total += extra.amount;
                }
            }

            return total;
        }
    }

    [HarmonyPatch(typeof(Bullet), "Impact")]
    internal static class Patch_Bullet_Impact_ActiveDefenseProjectileContext
    {
        [HarmonyPriority(Priority.First)]
        private static void Prefix(Bullet __instance, Thing hitThing,
            out ActiveDefenseProjectileContextState __state)
        {
            float total = ActiveDefenseProjectileContext.CalculateTotal(
                __instance.DamageAmount, __instance.ExtraDamages);
            __state = ActiveDefenseProjectileContext.Enter(hitThing, total);
        }

        private static void Postfix(ActiveDefenseProjectileContextState __state)
        {
            ActiveDefenseProjectileContext.Exit(__state);
        }

        private static void Finalizer(Exception __exception, ActiveDefenseProjectileContextState __state)
        {
            ActiveDefenseProjectileContext.Exit(__state);
        }
    }

    [HarmonyPatch(typeof(Projectile_Tentacle), "Impact")]
    internal static class Patch_ProjectileTentacle_Impact_ActiveDefenseProjectileContext
    {
        [HarmonyPriority(Priority.First)]
        private static void Prefix(Projectile_Tentacle __instance, Thing hitThing,
            out ActiveDefenseProjectileContextState __state)
        {
            float total = ActiveDefenseProjectileContext.CalculateTotal(
                __instance.DamageAmount, __instance.def.projectile.extraDamages);
            __state = ActiveDefenseProjectileContext.Enter(hitThing, total);
        }

        private static void Postfix(ActiveDefenseProjectileContextState __state)
        {
            ActiveDefenseProjectileContext.Exit(__state);
        }

        private static void Finalizer(Exception __exception, ActiveDefenseProjectileContextState __state)
        {
            ActiveDefenseProjectileContext.Exit(__state);
        }
    }
}
