using System.Collections.Generic;
using System.Linq;
using HarmonyLib;
using RimWorld;
using Verse;

namespace Embergarden
{
    [HarmonyPatch(typeof(Building_CommsConsole), nameof(Building_CommsConsole.GetFloatMenuOptions))]
    internal static class Patch_CinderCommsConsoleRecoveryOption
    {
        private static void Postfix(Building_CommsConsole __instance, Pawn myPawn,
            ref IEnumerable<FloatMenuOption> __result)
        {
            if (!CinderRecoveryUtility.IsContactOptionAvailable(__instance, myPawn))
            {
                return;
            }

            IEnumerable<FloatMenuOption> original = __result;
            __result = AppendRecoveryOption(original, __instance, myPawn);
        }

        private static IEnumerable<FloatMenuOption> AppendRecoveryOption(
            IEnumerable<FloatMenuOption> original,
            Building_CommsConsole console,
            Pawn pawn)
        {
            foreach (FloatMenuOption option in original)
            {
                yield return option;
            }

            Faction lantern = CinderRecoveryUtility.GetLanternFaction();
            if (lantern == null)
            {
                yield break;
            }

            FloatMenuOption contact = new FloatMenuOption(
                "Cinder_Recovery_ContactOption".Translate().ToString(),
                delegate
                {
                    CinderRecoveryUtility.StartContactJob(console, pawn);
                },
                lantern.def.FactionIcon,
                lantern.Color,
                MenuOptionPriority.InitiateSocial);
            yield return FloatMenuUtility.DecoratePrioritizedTask(contact, pawn, console);
        }
    }

    [HarmonyPatch(typeof(TransporterUtility), nameof(TransporterUtility.AllSendableItems))]
    internal static class Patch_CinderRecoveryLoadItems
    {
        private static void Postfix(List<CompTransporter> transporters,
            ref IEnumerable<Thing> __result)
        {
            if (!IsPlayerRecoveryPodGroup(transporters))
            {
                return;
            }

            __result = __result.Where(IsAllowedRecoveryPodItem);
        }

        private static bool IsAllowedRecoveryPodItem(Thing thing)
        {
            return thing is Corpse ||
                   thing.def.IsWeapon ||
                   thing.def.IsApparel;
        }

        internal static bool IsPlayerRecoveryPodGroup(List<CompTransporter> transporters)
        {
            return transporters != null &&
                   transporters.Any(transporter =>
                       transporter?.parent?.def?.defName == "Cinder_AssaultRecoveryPod");
        }
    }

    [HarmonyPatch(typeof(TransporterUtility), nameof(TransporterUtility.AllSendablePawns))]
    internal static class Patch_CinderRecoveryLoadPawns
    {
        private static void Postfix(List<CompTransporter> transporters, Map map,
            ref IEnumerable<Pawn> __result)
        {
            if (!Patch_CinderRecoveryLoadItems.IsPlayerRecoveryPodGroup(transporters) ||
                map == null)
            {
                return;
            }

            __result = map.mapPawns.AllPawnsSpawned
                .Where(CinderRecoveryUtility.IsRecoverableComaPawn);
        }
    }
}
