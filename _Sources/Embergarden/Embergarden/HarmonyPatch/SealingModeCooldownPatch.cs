using HarmonyLib;
using RimWorld;
using Verse;

namespace Embergarden
{
    // Old saves do not have the ability in their serialized ability lists yet.
    // Add it when such a mech next spawns; new pawns already get it from PawnKindDef.
    [HarmonyPatch(typeof(Pawn), nameof(Pawn.SpawnSetup))]
    internal static class Patch_Pawn_SpawnSetup_SealingModeMigration
    {
        private static void Postfix(Pawn __instance)
        {
            if (__instance.abilities == null ||
                __instance.kindDef?.GetModExtension<DefModExtension_SealingMode>() == null)
            {
                return;
            }

            AbilityDef def = Cider_DefOf.Cinder_SealingMode;
            if (def == null || __instance.abilities.GetAbility(def) != null)
            {
                return;
            }

            __instance.abilities.GainAbility(def);
        }
    }

    [HarmonyPatch(typeof(Pawn_AbilityTracker), nameof(Pawn_AbilityTracker.GainAbility))]
    internal static class Patch_PawnAbilityTracker_GainAbility_SealingMode
    {
        private static void Prefix(Pawn_AbilityTracker __instance, AbilityDef def, out bool __state)
        {
            __state = true;
            if (def == Cider_DefOf.Cinder_SealingMode)
            {
                __state = __instance.GetAbility(def) != null;
            }
        }

        private static void Postfix(Pawn_AbilityTracker __instance, AbilityDef def, bool __state)
        {
            if (__state || def != Cider_DefOf.Cinder_SealingMode)
            {
                return;
            }

            Ability ability = __instance.GetAbility(def);
            if (ability != null && def.cooldownTicksRange.max > 0)
            {
                ability.StartCooldown(def.cooldownTicksRange.RandomInRange);
            }
        }
    }
}
