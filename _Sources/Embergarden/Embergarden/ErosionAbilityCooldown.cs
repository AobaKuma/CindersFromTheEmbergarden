using System;
using System.Collections.Generic;
using RimWorld;
using Verse;

namespace Embergarden
{
    internal static class ErosionAbilityCooldown
    {
        private static readonly Lazy<HashSet<AbilityDef>> ErosionAbilities =
            new Lazy<HashSet<AbilityDef>>(BuildErosionAbilities);

        internal static float GetMultiplier(AbilityDef def)
        {
            if (def == null)
            {
                return 1f;
            }

            bool realityStabilizer = CinderMod.RealityStabilizer;
            bool nerf = CinderMod.settings != null && CinderMod.Nerf;

            // Equivalent Dispersal has a dedicated 1.5x cooldown (10 -> 15 days)
            // under either option. It must not stack to 2x or 2.25x.
            if (def.defName == "Cinder_EquivalentDispersal")
            {
                return realityStabilizer || nerf ? 1.5f : 1f;
            }

            if (realityStabilizer && ErosionAbilities.Value.Contains(def))
            {
                return 2f;
            }

            if (nerf && def.defName == "Cinder_ScorchedVeil")
            {
                return 2f;
            }

            return 1f;
        }

        private static HashSet<AbilityDef> BuildErosionAbilities()
        {
            var abilities = new HashSet<AbilityDef>();
            ThingDef erosionAgent = DefDatabase<ThingDef>.GetNamedSilentFail("Cinder_ErosionAgent");
            if (erosionAgent?.comps == null)
            {
                return abilities;
            }

            for (int i = 0; i < erosionAgent.comps.Count; i++)
            {
                if (!(erosionAgent.comps[i] is CompProperties_UseEffect_RandomAbilityGain gain) ||
                    gain.abilityDefs == null)
                {
                    continue;
                }

                for (int j = 0; j < gain.abilityDefs.Count; j++)
                {
                    AbilityDef ability = gain.abilityDefs[j];
                    if (ability != null)
                    {
                        abilities.Add(ability);
                    }
                }
            }

            return abilities;
        }
    }
}
