using HarmonyLib;
using RimWorld;
using Verse;

namespace Embergarden
{
    /// <summary>
    /// The construction-site definitions are hidden from the architect menu with
    /// canGenerateDefaultDesignator=false. Vanilla treats such buildings as restricted
    /// ideoligion content, which would block normal construction. These sites are only
    /// created by the Stilt weapon-swap order and must be buildable by every ideoligion.
    /// </summary>
    [HarmonyPatch(typeof(Ideo), nameof(Ideo.MembersCanBuild))]
    internal static class Patch_Ideo_MembersCanBuild_WeaponSwapSite
    {
        private static bool Prefix(Thing thing, ref bool __result)
        {
            if (thing?.def == null) return true;
            BuildableDef buildable = thing.def.entityDefToBuild ?? thing.def;
            if (buildable is ThingDef def && def.thingClass == typeof(Building_WeaponSwapInstallation))
            {
                __result = true;
                return false;
            }
            return true;
        }
    }
}
