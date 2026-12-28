using HarmonyLib;
using Verse;
using Verse.Profile;

namespace Embergarden
{
    [HarmonyPatch(typeof(Pawn), nameof(Pawn.PreApplyDamage))]
    internal static class ActiveDefenseAuraPatch
    {
        private static bool Prefix(Pawn __instance, ref DamageInfo dinfo, ref bool absorbed)
        {
            if (MapComponent_ActiveDefenseAura.GlobalActiveHostCount <= 0)
            {
                return true;
            }

            if (absorbed || __instance == null || !__instance.Spawned || __instance.Dead ||
                __instance.Map == null || __instance.Faction == null)
            {
                return true;
            }

            var auraMap = MapComponent_ActiveDefenseAura.GetFor(__instance.Map);
            if (auraMap == null || !auraMap.HasActiveHosts ||
                auraMap.HasSelfActiveDefenseMode(__instance))
            {
                return true;
            }

            if (auraMap.TryAbsorbForAlly(__instance, in dinfo))
            {
                absorbed = true;
                return false;
            }

            return true;
        }
    }

    [HarmonyPatch(typeof(MemoryUtility), nameof(MemoryUtility.ClearAllMapsAndWorld))]
    internal static class ActiveDefenseAuraClearWorldPatch
    {
        private static void Postfix() => MapComponent_ActiveDefenseAura.ResetStaticCaches();
    }

    [HarmonyPatch(typeof(Game), nameof(Game.ClearCaches))]
    internal static class ActiveDefenseAuraClearGamePatch
    {
        private static void Postfix() => MapComponent_ActiveDefenseAura.ResetStaticCaches();
    }

    [HarmonyPatch(typeof(Pawn), nameof(Pawn.SpawnSetup))]
    internal static class ActiveDefenseAuraSpawnPatch
    {
        private static void Postfix(Pawn __instance, bool respawningAfterLoad)
        {
            if (__instance != null && !respawningAfterLoad && __instance.Spawned)
            {
                ActiveDefenseAuraUtility.FindApsComp(__instance)?.UpdateAuraRegistration(syncImmediately: true);
            }
        }
    }

    [HarmonyPatch(typeof(Pawn), nameof(Pawn.DeSpawn))]
    internal static class ActiveDefenseAuraDespawnPatch
    {
        private static void Prefix(Pawn __instance, out MapComponent_ActiveDefenseAura __state)
        {
            __state = null;
            if (__instance == null)
            {
                return;
            }

            var auraMap = MapComponent_ActiveDefenseAura.GetFor(__instance.Map);
            if (auraMap == null || (MapComponent_ActiveDefenseAura.GlobalApsCarrierCount <= 0 && !auraMap.HasTrackedBuffs))
            {
                return;
            }

            __state = auraMap;
        }

        private static void Postfix(Pawn __instance, MapComponent_ActiveDefenseAura __state)
        {
            if (__instance == null || __state == null)
            {
                return;
            }

            __state.TryGetApsComp(__instance)?.UpdateAuraRegistration();
            __state.NotifyAuraBuffRemoved(__instance);
        }
    }

    [HarmonyPatch(typeof(Pawn), nameof(Pawn.SetFaction))]
    internal static class ActiveDefenseAuraFactionPatch
    {
        private static void Postfix(Pawn __instance)
        {
            if (MapComponent_ActiveDefenseAura.GlobalApsCarrierCount <= 0 || __instance == null)
            {
                return;
            }

            MapComponent_ActiveDefenseAura.GetFor(__instance.Map)?.TryGetApsComp(__instance)?.UpdateAuraRegistration();
        }
    }

    [HarmonyPatch]
    internal static class ActiveDefenseAuraModePatch
    {
        // 绑定 1.7 模式变更签名
        private static System.Collections.Generic.IEnumerable<System.Reflection.MethodBase> TargetMethods()
        {
            yield return AccessTools.DeclaredMethod(typeof(Pawn_HealthTracker), nameof(Pawn_HealthTracker.AddHediff),
                new[] { typeof(Hediff), typeof(BodyPartRecord), typeof(DamageInfo?), typeof(DamageWorker.DamageResult) });
            yield return AccessTools.DeclaredMethod(typeof(Pawn_HealthTracker), nameof(Pawn_HealthTracker.RemoveHediff),
                new[] { typeof(Hediff) });
        }

        private static void Postfix(Hediff hediff)
        {
            if (MapComponent_ActiveDefenseAura.GlobalApsCarrierCount <= 0 || hediff == null)
            {
                return;
            }

            Pawn pawn = hediff.pawn;
            if (pawn == null)
            {
                return;
            }

            var comp = MapComponent_ActiveDefenseAura.GetFor(pawn.Map)?.TryGetApsComp(pawn);
            if (comp?.UsesActiveModeHediff(hediff.def) == true)
            {
                comp.UpdateAuraRegistration(syncImmediately: true);
            }
        }
    }

#if RW_1_7
    // 绑定 1.7 倒地签名
    [HarmonyPatch(typeof(Pawn_HealthTracker), "MakeDowned", typeof(DamageInfo?), typeof(Hediff))]
    internal static class ActiveDefenseAuraDownedPatch
    {
        private static void Postfix(Pawn ___pawn)
        {
            if (MapComponent_ActiveDefenseAura.GlobalApsCarrierCount <= 0 || ___pawn == null)
            {
                return;
            }

            MapComponent_ActiveDefenseAura.GetFor(___pawn.Map)?.TryGetApsComp(___pawn)?.UpdateAuraRegistration();
        }
    }

    // 绑定 1.7 起身签名
    [HarmonyPatch(typeof(Pawn_HealthTracker), "MakeUndowned", typeof(Hediff))]
    internal static class ActiveDefenseAuraUndownedPatch
    {
        private static void Postfix(Pawn ___pawn)
        {
            if (MapComponent_ActiveDefenseAura.GlobalApsCarrierCount <= 0 || ___pawn == null)
            {
                return;
            }

            MapComponent_ActiveDefenseAura.GetFor(___pawn.Map)?.TryGetApsComp(___pawn)?.UpdateAuraRegistration(syncImmediately: true);
        }
    }
#endif
}
