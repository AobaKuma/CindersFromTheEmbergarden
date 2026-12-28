using HarmonyLib;
using Verse;

namespace Embergarden
{
    /// <summary>
    /// Applies the optional vanilla-rebalance damage multiplier at damage resolution time.
    /// The scaling is intentionally disabled while Combat Extended is active.
    /// </summary>
    [HarmonyPatch(typeof(Thing), "TakeDamage")]
    internal static class Patch_Thing_TakeDamage_CinderDamageScale
    {
        private static void Prefix(ref DamageInfo dinfo)
        {
            if (CinderMod.settings == null || !CinderMod.Nerf || CinderMod.CombatExtendedActive)
            {
                return;
            }

            float percent = CinderMod.settings.DamageScalePercent;
            if (percent > 100f)
            {
                percent = 100f;
            }
            else if (percent < 50f)
            {
                percent = 50f;
            }

            if (percent >= 100f)
            {
                return;
            }

            // Only scale actual health damage. Status-style DamageDefs such as Stun
            // use the amount for non-damage effects and must not be touched here.
            if (dinfo.Def == null || !dinfo.Def.harmsHealth)
            {
                return;
            }

            ModContentPack mod = CinderMod.ContentPack;
            if (mod == null || (!IsCinderDamage(dinfo, mod) && !CinderExplosionScaleContext.IsActive))
            {
                return;
            }

            dinfo.SetAmount(dinfo.Amount * (percent / 100f));
        }

        private static bool IsCinderDamage(DamageInfo dinfo, ModContentPack mod)
        {
            if (IsOwned(dinfo.Weapon, mod) || IsOwned(dinfo.Def, mod))
            {
                return true;
            }

            Thing instigator = dinfo.Instigator;
            if (instigator == null || !IsOwned(instigator.def, mod))
            {
                return false;
            }

            // Scale weaponless attacks and abilities from this mod's pawns/things.
            // If such a pawn is holding a foreign weapon, that weapon's damage is left alone.
            return dinfo.Weapon == null;
        }

        private static bool IsOwned(Def def, ModContentPack mod)
        {
            return def != null && def.modContentPack == mod;
        }
    }
}
