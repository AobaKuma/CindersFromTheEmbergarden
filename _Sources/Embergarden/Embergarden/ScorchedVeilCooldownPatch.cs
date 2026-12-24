using HarmonyLib;
using RimWorld;
using Verse;

namespace Embergarden
{
    [HarmonyPatch(typeof(Ability), nameof(Ability.StartCooldown))]
    internal static class Patch_Ability_StartCooldown_ScorchedVeil
    {
        private static void Prefix(Ability __instance, ref int ticks)
        {
            if (__instance?.def?.defName != "Cinder_ScorchedVeil" ||
                CinderMod.settings == null || !CinderMod.Nerf)
            {
                return;
            }

            ticks *= 2;
        }
    }

    // AbilityDef caches its tooltip, so adjust the displayed cooldown at read time
    // as well as the actual cooldown started by StartCooldown.
    [HarmonyPatch(typeof(AbilityDef), nameof(AbilityDef.GetTooltip))]
    internal static class Patch_AbilityDef_GetTooltip_ScorchedVeil
    {
        private static void Postfix(AbilityDef __instance, ref string __result)
        {
            if (__instance?.defName != "Cinder_ScorchedVeil" || __result.NullOrEmpty() ||
                CinderMod.settings == null || !CinderMod.Nerf)
            {
                return;
            }

            int baseTicks = __instance.cooldownTicksRange.min;
            if (baseTicks <= 0)
            {
                return;
            }

            string baseLine = CooldownLine(baseTicks);
            string nerfLine = CooldownLine(baseTicks * 2);
            __result = __result.Replace(baseLine, nerfLine);
        }

        private static string CooldownLine(int ticks)
        {
            return "StatsReport_Cooldown".Translate() + ": " + ticks.ToStringTicksToPeriod(
                allowSeconds: true, shortForm: false, canUseDecimals: true, allowYears: false);
        }
    }
}
