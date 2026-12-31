using System;
using System.Collections.Generic;
using System.Reflection;
using HarmonyLib;
using RimWorld;
using Verse;

namespace Embergarden
{
    internal static class CinderDisassemblyRestrictions
    {
        private static MethodInfo autoCutterHeldThingsGetter;

        internal static bool IsProtected(Pawn pawn)
        {
            return CrystallizationComaUtility.HasComa(pawn) ||
                   CinderCrystalCorpseUtility.IsCrystalCorpsePawn(pawn);
        }

        internal static void Apply(Harmony harmony)
        {
            if (harmony == null)
            {
                return;
            }

            // Auto Dissector (workshop 3438175685). This mod has its own
            // building and performs all harvesting in GetPawnDeOrgan(), so
            // both the acceptance check and that final harvesting method need
            // to be gated. The class name is the same in its 1.6 and 1.7
            // assemblies.
            Type bodyCuterType = AccessTools.TypeByName("LingBodyCuter.Building_BodyCuter");
            if (bodyCuterType != null)
            {
                MethodInfo canAccept = AccessTools.Method(bodyCuterType, "CanAcceptPawn", new[] { typeof(Pawn) });
                if (canAccept != null)
                {
                    harmony.Patch(canAccept, prefix: new HarmonyMethod(
                        typeof(CinderDisassemblyRestrictions),
                        nameof(AutoDissectorCanAcceptPawnPrefix)));
                }

                MethodInfo getPawnDeOrgan = AccessTools.Method(bodyCuterType, "GetPawnDeOrgan", new[] { typeof(Pawn) });
                if (getPawnDeOrgan != null)
                {
                    harmony.Patch(getPawnDeOrgan, prefix: new HarmonyMethod(
                        typeof(CinderDisassemblyRestrictions),
                        nameof(AutoDissectorGetPawnDeOrganPrefix)));
                }
            }

            // Auto Cutter (workshop 3492083520). Its GetWorkingThing() selects
            // the first stored thing and its work method then emits direct
            // organ/implant/apparel output before destroying the thing. Skip
            // protected things at the selection point so they are never
            // processed. The same class/method exists in its 1.6 and 1.7
            // assemblies.
            Type itemCuterType = AccessTools.TypeByName("LingItemCuter.Building_ItemCuter");
            if (itemCuterType != null)
            {
                MethodInfo getWorkingThing = AccessTools.Method(itemCuterType, "GetWorkingThing");
                if (getWorkingThing != null)
                {
                    autoCutterHeldThingsGetter =
                        AccessTools.PropertyGetter(itemCuterType, "HeldThings");
                    harmony.Patch(getWorkingThing, postfix: new HarmonyMethod(
                        typeof(CinderDisassemblyRestrictions),
                        nameof(AutoCutterGetWorkingThingPostfix)));
                }
            }
        }

        private static bool IsProtectedThing(Thing thing)
        {
            if (thing is Pawn pawn)
            {
                return IsProtected(pawn);
            }

            if (thing is Corpse corpse)
            {
                return IsProtected(corpse.InnerPawn);
            }

            return false;
        }

        private static void AutoCutterGetWorkingThingPostfix(object __instance, ref Thing __result)
        {
            if (__instance == null || !IsProtectedThing(__result))
            {
                return;
            }

            Thing replacement = null;

            if (autoCutterHeldThingsGetter?.Invoke(__instance, null) is
                IEnumerable<Thing> heldThings)
            {
                foreach (Thing thing in heldThings)
                {
                    if (!IsProtectedThing(thing))
                    {
                        replacement = thing;
                        break;
                    }
                }
            }

            if (replacement == null && __instance is Building_Storage storage &&
                storage.slotGroup != null)
            {
                foreach (Thing thing in storage.slotGroup.HeldThings)
                {
                    if (!IsProtectedThing(thing))
                    {
                        replacement = thing;
                        break;
                    }
                }
            }

            __result = replacement;
        }

        private static bool AutoDissectorCanAcceptPawnPrefix(Pawn pawn, ref AcceptanceReport __result)
        {
            if (!IsProtected(pawn))
            {
                return true;
            }

            __result = CrystallizationComaUtility.HasComa(pawn)
                ? "Cinder_CrystalComa_BlockedSurgery".Translate()
                : "Cinder_CrystalCorpse_BlockedDissection".Translate();
            return false;
        }

        private static bool AutoDissectorGetPawnDeOrganPrefix(Pawn pawn)
        {
            return !IsProtected(pawn);
        }

        [HarmonyPatch(typeof(Building_GeneExtractor), nameof(Building_GeneExtractor.CanAcceptPawn))]
        internal static class Patch_BuildingGeneExtractor_CanAcceptPawn_CinderDisassembly
        {
            private static bool Prefix(Pawn pawn, ref AcceptanceReport __result)
            {
                if (!IsProtected(pawn))
                {
                    return true;
                }

                __result = CrystallizationComaUtility.HasComa(pawn)
                    ? "Cinder_CrystalComa_BlockedSurgery".Translate()
                    : "Cinder_CrystalCorpse_BlockedDissection".Translate();
                return false;
            }
        }
    }
}
