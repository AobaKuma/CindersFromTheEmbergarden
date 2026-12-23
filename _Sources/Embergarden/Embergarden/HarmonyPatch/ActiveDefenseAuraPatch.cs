using HarmonyLib;
using Verse;

namespace Embergarden
{
    [HarmonyPatch(typeof(Pawn), nameof(Pawn.PreApplyDamage))]
    internal static class ActiveDefenseAuraPatch
    {
        private static bool Prefix(Pawn __instance, ref DamageInfo dinfo, ref bool absorbed)
        {
            if (absorbed || __instance == null || !__instance.Spawned || __instance.Dead ||
                __instance.Map == null || __instance.Faction == null)
            {
                return true;
            }

            var auraMap = __instance.Map.GetComponent<MapComponent_ActiveDefenseAura>();
            if (auraMap == null || !auraMap.HasActiveHosts ||
                ActiveDefenseAuraUtility.HasSelfActiveDefenseMode(__instance))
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
}
