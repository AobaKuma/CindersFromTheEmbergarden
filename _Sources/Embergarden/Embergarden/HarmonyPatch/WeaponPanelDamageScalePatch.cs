using System;
using System.Collections.Generic;
using System.Text;
using HarmonyLib;
using RimWorld;
using UnityEngine;
using Verse;

namespace Embergarden
{
    /// <summary>
    /// Active only while a Cinder weapon's information card is being enumerated.
    /// Keeps the panel-only damage scaling separate from real combat damage.
    /// </summary>
    internal static class CinderDamageDisplayContext
    {
        [ThreadStatic]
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

    [HarmonyPatch(typeof(ThingDef), nameof(ThingDef.SpecialDisplayStats))]
    internal static class Patch_ThingDef_SpecialDisplayStats_CinderWeaponPanel
    {
        private static void Postfix(ThingDef __instance, ref IEnumerable<StatDrawEntry> __result)
        {
            if (!ShouldScale(__instance) || __result == null)
            {
                return;
            }

            __result = EnumerateWithDisplayContext(__result);
        }

        private static bool ShouldScale(ThingDef def)
        {
            if (CinderMod.settings == null || !CinderMod.Nerf || CinderMod.CombatExtendedActive)
            {
                return false;
            }

            float percent = Mathf.Clamp(CinderMod.settings.DamageScalePercent, 50f, 100f);
            if (percent >= 100f)
            {
                return false;
            }

            if (def == null || def.modContentPack != CinderMod.ContentPack)
            {
                return false;
            }

            // Only item weapon cards. Cinder turret buildings delegate to their gun def,
            // whose card is enumerated separately with category Item.
            if (def.category != ThingCategory.Item)
            {
                return false;
            }

            List<VerbProperties> verbs = def.Verbs;
            if (verbs == null)
            {
                return false;
            }

            for (int i = 0; i < verbs.Count; i++)
            {
                if (verbs[i].defaultProjectile?.projectile != null)
                {
                    return true;
                }
            }

            return false;
        }

        private static IEnumerable<StatDrawEntry> EnumerateWithDisplayContext(IEnumerable<StatDrawEntry> source)
        {
            using (IEnumerator<StatDrawEntry> enumerator = source.GetEnumerator())
            {
                while (true)
                {
                    bool hasNext;
                    CinderDamageDisplayContext.Enter();
                    try
                    {
                        hasNext = enumerator.MoveNext();
                    }
                    finally
                    {
                        CinderDamageDisplayContext.Exit();
                    }

                    if (!hasNext)
                    {
                        yield break;
                    }

                    yield return enumerator.Current;
                }
            }
        }
    }

    [HarmonyPatch(typeof(ProjectileProperties), "GetDamageAmount",
        new[] { typeof(float), typeof(Thing), typeof(StringBuilder) })]
    internal static class Patch_ProjectileProperties_GetDamageAmount_CinderWeaponPanel
    {
        private static void Postfix(Thing weapon, StringBuilder explanation, ref int __result)
        {
            if (!CinderDamageDisplayContext.IsActive || explanation == null)
            {
                return;
            }

            if (CinderMod.settings == null || !CinderMod.Nerf || CinderMod.CombatExtendedActive)
            {
                return;
            }

            if (weapon != null && weapon.def.modContentPack != CinderMod.ContentPack)
            {
                return;
            }

            float percent = Mathf.Clamp(CinderMod.settings.DamageScalePercent, 50f, 100f);
            if (percent >= 100f)
            {
                return;
            }

            int original = __result;
            int scaled = Mathf.CeilToInt(original * (percent / 100f));
            __result = scaled;

            // Keep the expanded stat explanation's "Final value" line consistent.
            string oldSuffix = "StatsReport_FinalValue".Translate() + ": " + original;
            string text = explanation.ToString();
            if (text.EndsWith(oldSuffix, StringComparison.Ordinal))
            {
                explanation.Length = text.Length - original.ToString().Length;
                explanation.Append(scaled);
            }
        }
    }

    [HarmonyPatch(typeof(StatWorker), nameof(StatWorker.GetStatDrawEntryLabel))]
    internal static class Patch_StatWorker_GetStatDrawEntryLabel_CinderMeleePanel
    {
        private static void Postfix(StatDef stat, float value, ToStringNumberSense numberSense,
            StatRequest optionalReq, bool finalized, ref string __result)
        {
            if (stat != StatDefOf.MeleeWeapon_AverageDPS)
            {
                return;
            }

            if (CinderMod.settings == null || !CinderMod.Nerf || CinderMod.CombatExtendedActive)
            {
                return;
            }

            if (optionalReq.Def == null || optionalReq.Def.modContentPack != CinderMod.ContentPack)
            {
                return;
            }

            if (!(optionalReq.Def is ThingDef def) || !(def.IsWeapon || def.isTechHediff))
            {
                return;
            }

            float percent = Mathf.Clamp(CinderMod.settings.DamageScalePercent, 50f, 100f);
            if (percent >= 100f)
            {
                return;
            }

            __result = Mathf.CeilToInt(value * (percent / 100f)).ToString();
        }
    }
}
