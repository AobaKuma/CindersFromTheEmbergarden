using HarmonyLib;
using RimWorld;
using UnityEngine;
using Verse;

namespace Embergarden
{
    /// <summary>
    /// Generic anti-bypass layer for APS. Most damage paths go through
    /// Pawn.PreApplyDamage and Pawn_HealthTracker.AddHediff, but some mods add
    /// injuries directly through HediffSet.AddDirect (sometimes through a
    /// Harmony reverse patch). Apply the same APS rules at those lower-level
    /// entry points without depending on any particular mod.
    /// </summary>
    internal static class ActiveDefenseDirectDamage
    {
        internal static bool HasAnyProtection =>
            MapComponent_ActiveDefenseAura.GlobalApsCarrierCount > 0 ||
            MapComponent_ActiveDefenseAura.GlobalActiveHostCount > 0;

        internal static bool TryIntercept(Pawn pawn, in DamageInfo info, float? amountOverride = null)
        {
            if (pawn == null)
            {
                return false;
            }

            bool spawned = pawn.Spawned;
            if (spawned && !HasAnyProtection)
            {
                return false;
            }

            MapComponent_ActiveDefenseAura aura = spawned
                ? MapComponent_ActiveDefenseAura.GetFor(pawn.Map)
                : null;
            HediffComp_ActiveDefenseSystem selfAps = aura != null
                ? aura.TryGetApsComp(pawn)
                : ActiveDefenseAuraUtility.FindApsComp(pawn);

            if (selfAps != null &&
                selfAps.TryInterceptFor(pawn, in info, selfAps.EffectiveThreshold, amountOverride))
            {
                return true;
            }

            return (selfAps == null || !selfAps.IsActiveModeOn) &&
                   aura != null &&
                   aura.HasActiveHosts &&
                   aura.TryAbsorbForAlly(pawn, in info, amountOverride);
        }

        internal static float GetMinInterceptThreshold(Pawn pawn)
        {
            if (pawn == null)
            {
                return float.PositiveInfinity;
            }

            bool spawned = pawn.Spawned;
            if (spawned && !HasAnyProtection)
            {
                return float.PositiveInfinity;
            }

            MapComponent_ActiveDefenseAura aura = spawned
                ? MapComponent_ActiveDefenseAura.GetFor(pawn.Map)
                : null;
            HediffComp_ActiveDefenseSystem selfAps = aura != null
                ? aura.TryGetApsComp(pawn)
                : ActiveDefenseAuraUtility.FindApsComp(pawn);

            float threshold = float.PositiveInfinity;
            if (selfAps != null)
            {
                if (selfAps.IsActiveModeOn)
                {
                    threshold = selfAps.ActiveModeThreshold;
                }
                else if (!(CinderMod.settings != null &&
                           (CinderMod.Nerf || CinderMod.RealityStabilizer)))
                {
                    threshold = selfAps.EffectiveThreshold;
                }
            }

            if (aura != null &&
                (selfAps == null || !selfAps.IsActiveModeOn) &&
                aura.TryGetCoveringActiveThreshold(pawn, out float auraThreshold))
            {
                threshold = Mathf.Min(threshold, auraThreshold);
            }

            return threshold;
        }

        internal static bool RemoveIfIntercepted(Hediff hediff, DamageInfo? dinfo,
            float? amountOverride = null)
        {
            Pawn pawn = hediff?.pawn;
            if (pawn == null || pawn.Dead || (!dinfo.HasValue && !amountOverride.HasValue))
            {
                return false;
            }

            if (pawn.Spawned && !HasAnyProtection)
            {
                return false;
            }

            DamageInfo effective;
            if (dinfo.HasValue && dinfo.Value.Def != null)
            {
                effective = dinfo.Value;
                if (amountOverride.HasValue)
                {
                    effective.SetAmount(amountOverride.Value);
                }
            }
            else
            {
                if (!amountOverride.HasValue)
                {
                    return false;
                }

                effective = new DamageInfo(DamageDefOf.Blunt, amountOverride.Value);
            }

            if (!TryIntercept(pawn, in effective, amountOverride))
            {
                return false;
            }

            HediffSet hediffSet = pawn.health?.hediffSet;
            if (hediffSet == null || !hediffSet.hediffs.Remove(hediff))
            {
                return false;
            }

            hediffSet.DirtyCache();
            return true;
        }
    }

    [HarmonyPatch(typeof(HediffSet), nameof(HediffSet.AddDirect),
        new[] { typeof(Hediff), typeof(DamageInfo?), typeof(DamageWorker.DamageResult) })]
    internal static class Patch_HediffSet_AddDirect_ActiveDefenseDirect
    {
        private static bool Prefix(HediffSet __instance, Hediff hediff, DamageInfo? dinfo)
        {
            Pawn pawn = __instance?.pawn;
            if (pawn == null || pawn.Dead || hediff == null || !dinfo.HasValue)
            {
                return true;
            }

            if (!(hediff is Hediff_Injury) && !(hediff is Hediff_MissingPart))
            {
                return true;
            }

            if (pawn.Spawned && !ActiveDefenseDirectDamage.HasAnyProtection)
            {
                return true;
            }

            return !ActiveDefenseDirectDamage.TryIntercept(pawn, dinfo.Value);
        }
    }

    /// <summary>
    /// Reverse-patched AddDirect copies do not run Harmony prefixes on
    /// AddDirect itself, but they still call the virtual PostAdd method.
    /// Remove the just-added injury there when APS would have absorbed it.
    /// </summary>
    [HarmonyPatch(typeof(Hediff_Injury), nameof(Hediff_Injury.PostAdd), new[] { typeof(DamageInfo?) })]
    internal static class Patch_HediffInjury_PostAdd_ActiveDefenseDirect
    {
        private static bool Prefix(Hediff_Injury __instance, DamageInfo? dinfo)
        {
            return !ActiveDefenseDirectDamage.RemoveIfIntercepted(__instance, dinfo, __instance.Severity);
        }
    }

    [HarmonyPatch(typeof(Hediff_MissingPart), nameof(Hediff_MissingPart.PostAdd), new[] { typeof(DamageInfo?) })]
    internal static class Patch_HediffMissingPart_PostAdd_ActiveDefenseDirect
    {
        private static bool Prefix(Hediff_MissingPart __instance, DamageInfo? dinfo)
        {
            return !ActiveDefenseDirectDamage.RemoveIfIntercepted(__instance, dinfo);
        }
    }

    /// <summary>
    /// AddDirect merges matching injuries before PostAdd is reached. For an APS
    /// target, stop the merge when the incoming injury could be intercepted so
    /// it reaches the PostAdd guard and the correct DamageInfo is preserved.
    /// </summary>
    [HarmonyPatch(typeof(Hediff_Injury), nameof(Hediff_Injury.TryMergeWith))]
    internal static class Patch_HediffInjury_TryMergeWith_ActiveDefenseDirect
    {
        private static bool Prefix(Hediff_Injury __instance, Hediff other, ref bool __result)
        {
            if (!(other is Hediff_Injury incoming))
            {
                return true;
            }

            Pawn pawn = __instance?.pawn;
            if (pawn == null || pawn.Dead)
            {
                return true;
            }

            if (incoming.Severity >= ActiveDefenseDirectDamage.GetMinInterceptThreshold(pawn))
            {
                __result = false;
                return false;
            }

            return true;
        }
    }
}
