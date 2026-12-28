using System.Collections.Generic;
using System.Linq;
using System.Text;
using HarmonyLib;
using RimWorld;
using UnityEngine;
using Verse;

namespace Embergarden
{
    // Vanilla's info card only adds the BurstShotCount row when the raw
    // VerbProperties.burstShotCount is greater than 1, ignoring weapon trait
    // multipliers. Add the row ourselves when traits raise a single-shot weapon
    // to a multi-shot one, without changing the weapon's actual stats.
    [HarmonyPatch(typeof(CompUniqueWeapon), nameof(CompUniqueWeapon.SpecialDisplayStats))]
    internal static class CompUniqueWeapon_BurstShotDisplayPatch
    {
        public static void Postfix(CompUniqueWeapon __instance, ref IEnumerable<StatDrawEntry> __result)
        {
            if (__result == null || __instance?.parent == null)
            {
                return;
            }

            List<WeaponTraitDef> traits = __instance.TraitsListForReading;
            if (traits.NullOrEmpty())
            {
                return;
            }

            CompEquippable equippable = __instance.parent.TryGetComp<CompEquippable>();
            Verb verb = equippable?.PrimaryVerb;
            if (verb?.verbProps == null || !verb.verbProps.Ranged || !verb.verbProps.showBurstShotStats)
            {
                return;
            }

            int baseBurst = verb.verbProps.burstShotCount;
            if (baseBurst > 1)
            {
                return;
            }

            int effectiveBurst = verb.BurstShotCount;
            if (effectiveBurst <= 1)
            {
                return;
            }

            StringBuilder explanation = new StringBuilder("Stat_Thing_Weapon_BurstShotCount_Desc".Translate());
            explanation.AppendLine();
            explanation.AppendLine();
            explanation.AppendLine("StatsReport_BaseValue".Translate() + ": " + baseBurst);

            bool traitHeaderAdded = false;
            foreach (WeaponTraitDef trait in traits)
            {
                if (Mathf.Approximately(trait.burstShotCountMultiplier, 1f))
                {
                    continue;
                }

                if (!traitHeaderAdded)
                {
                    explanation.AppendLine();
                    explanation.AppendLine("StatsReport_WeaponTraits".Translate() + ":");
                    traitHeaderAdded = true;
                }

                explanation.AppendLine("    " + trait.LabelCap + ": " + trait.burstShotCountMultiplier.ToStringByStyle(ToStringStyle.PercentOne, ToStringNumberSense.Factor));
            }

            explanation.AppendLine();
            explanation.AppendLine("StatsReport_FinalValue".Translate() + ": " + effectiveBurst);

            __result = __result.Append(new StatDrawEntry(
                StatCategoryDefOf.Weapon_Ranged,
                "BurstShotCount".Translate(),
                effectiveBurst.ToString(),
                explanation.ToString(),
                5391));
        }
    }
}
