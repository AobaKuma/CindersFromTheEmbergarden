using HarmonyLib;
using RimWorld;
using Verse;

namespace Embergarden
{
    /// <summary>
    /// Allows the APS ability to refresh its own active-mode hediff without being
    /// blocked by the external-removal guard below.
    /// </summary>
    internal static class ActiveDefenseHediffRemovalContext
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

    /// <summary>
    /// A few modded damage paths add injuries directly instead of going through
    /// Pawn.PreApplyDamage. Catch those at the common AddHediff entry point so the
    /// existing APS check still applies. Also make restoring a good hediff that
    /// APS refused to let a mod remove idempotent.
    /// </summary>
    [HarmonyPatch(typeof(Pawn_HealthTracker), nameof(Pawn_HealthTracker.AddHediff),
        new[] { typeof(Hediff), typeof(BodyPartRecord), typeof(DamageInfo?), typeof(DamageWorker.DamageResult) })]
    internal static class Patch_PawnHealthTracker_AddHediff_ActiveDefense
    {
        private static bool Prefix(Pawn ___pawn, Hediff hediff, DamageInfo? dinfo)
        {
            if (___pawn == null || hediff == null) return true;

            // Some mods strip good hediffs, run a penetration damage pass, and
            // then restore the hediff objects they saved. APS refuses to be
            // stripped, so skip re-adding the same object (and never create a
            // second APS/active-mode instance).
            HediffDef def = hediff.def;
            if (def != null && (def == Cider_DefOf.Cinder_ActiveDefenseSystem ||
                def == Cider_DefOf.Cinder_ActiveDefenseSystemActiveMode))
            {
                HediffSet hediffSet = ___pawn.health?.hediffSet;
                return hediffSet == null ||
                       (!hediffSet.hediffs.Contains(hediff) && !hediffSet.HasHediff(def));
            }
            if (!dinfo.HasValue || ___pawn.Dead) return true;

            bool spawned = ___pawn.Spawned;
            if (MapComponent_ActiveDefenseAura.GlobalApsCarrierCount <= 0 && spawned)
            {
                return true;
            }
            if (!(hediff is Hediff_Injury) && !(hediff is Hediff_MissingPart))
            {
                return true;
            }

            DamageInfo info = dinfo.Value;
            return !TryIntercept(___pawn, spawned, in info);
        }

        private static bool TryIntercept(Pawn pawn, bool spawned, in DamageInfo info)
        {
            MapComponent_ActiveDefenseAura aura = spawned ? MapComponent_ActiveDefenseAura.GetFor(pawn.Map) : null;
            HediffComp_ActiveDefenseSystem selfAps = aura != null
                ? aura.TryGetApsComp(pawn)
                : ActiveDefenseAuraUtility.FindApsComp(pawn);
            if (selfAps != null &&
                selfAps.TryInterceptFor(pawn, in info, selfAps.EffectiveThreshold))
            {
                return true;
            }

            // Mirror the normal pre-damage aura path for targeted direct injuries.
            return (selfAps == null || !selfAps.IsActiveModeOn) &&
                   aura != null && aura.HasActiveHosts && aura.TryAbsorbForAlly(pawn, in info);
        }
    }

    /// <summary>
    /// Keeps APS alive while its owner is alive. Other mods may temporarily strip
    /// good hediffs (both APS and its active-mode state) before applying
    /// penetration damage; APS must remain effective through that sequence.
    /// Natural active-mode expiry and the APS ability's own refresh are allowed.
    /// </summary>
    [HarmonyPatch(typeof(Pawn_HealthTracker), nameof(Pawn_HealthTracker.RemoveHediff))]
    internal static class Patch_PawnHealthTracker_RemoveHediff_ActiveDefense
    {
        private static bool Prefix(Pawn ___pawn, Hediff hediff)
        {
            HediffDef def = hediff?.def;
            if (def == null || (def != Cider_DefOf.Cinder_ActiveDefenseSystem && def != Cider_DefOf.Cinder_ActiveDefenseSystemActiveMode))
            {
                return true;
            }
            if (___pawn == null || ___pawn.Dead)
            {
                return true;
            }

            if (def == Cider_DefOf.Cinder_ActiveDefenseSystem)
            {
                return false;
            }

            if (!ActiveDefenseHediffRemovalContext.IsActive)
            {
                HediffComp_Disappears disappears = hediff.TryGetComp<HediffComp_Disappears>();
                if (disappears == null || disappears.ticksToDisappear > 0)
                {
                    return false;
                }
            }

            return true;
        }
    }
}
