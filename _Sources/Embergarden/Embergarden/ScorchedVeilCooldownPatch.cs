using HarmonyLib;
using RimWorld;
using UnityEngine;
using Verse;

namespace Embergarden
{
    [HarmonyPatch(typeof(Ability), nameof(Ability.StartCooldown))]
    internal static class Patch_Ability_StartCooldown_ErosionAbilities
    {
        private static void Prefix(Ability __instance, ref int ticks)
        {
            float multiplier = ErosionAbilityCooldown.GetMultiplier(__instance?.def);
            if (multiplier <= 1f)
            {
                return;
            }

            ticks = Mathf.RoundToInt(ticks * multiplier);
        }
    }

    // AbilityDef caches its tooltip, so adjust the displayed cooldown at read time
    // as well as the actual cooldown started by StartCooldown.
    [HarmonyPatch(typeof(AbilityDef), nameof(AbilityDef.GetTooltip))]
    internal static class Patch_AbilityDef_GetTooltip_ErosionAbilities
    {
        private static void Postfix(AbilityDef __instance, ref string __result)
        {
            if (__instance == null || __result.NullOrEmpty())
            {
                return;
            }

            float multiplier = ErosionAbilityCooldown.GetMultiplier(__instance);
            if (multiplier <= 1f)
            {
                return;
            }

            int baseTicks = __instance.cooldownTicksRange.min;
            if (baseTicks <= 0)
            {
                return;
            }

            string baseLine = CooldownLine(baseTicks);
            string slowedLine = CooldownLine(Mathf.RoundToInt(baseTicks * multiplier));
            __result = __result.Replace(baseLine, slowedLine);
        }

        private static string CooldownLine(int ticks)
        {
            return "StatsReport_Cooldown".Translate() + ": " + ticks.ToStringTicksToPeriod(
                allowSeconds: true, shortForm: false, canUseDecimals: true, allowYears: false);
        }
    }
}
