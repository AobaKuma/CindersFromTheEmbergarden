using System;
using System.Collections.Generic;
using HarmonyLib;
using RimWorld;
using Verse;

namespace Embergarden
{
    // The global Prefs.DevMode flag is not a reliable indication that the player
    // is deliberately using a developer tool. Only the actual developer actions
    // that destroy or resurrect things open the crystal-corpse whitelist.
    [HarmonyPatch(typeof(DebugToolsGeneral), "Destroy")]
    internal static class Patch_DebugToolsGeneral_Destroy_CinderCrystalCorpse
    {
        private static void Prefix(out bool __state)
        {
            CinderCrystalCorpseUtility.PushDestructionAllowed();
            __state = true;
        }

        private static void Finalizer(bool __state)
        {
            if (__state)
            {
                CinderCrystalCorpseUtility.PopDestructionAllowed();
            }
        }
    }

    [HarmonyPatch(typeof(DebugToolsGeneral), "Kill")]
    internal static class Patch_DebugToolsGeneral_Kill_CinderCrystalCorpse
    {
        private static void Prefix(out bool __state)
        {
            CinderCrystalCorpseUtility.PushDestructionAllowed();
            __state = true;
        }

        private static void Finalizer(bool __state)
        {
            if (__state)
            {
                CinderCrystalCorpseUtility.PopDestructionAllowed();
            }
        }
    }

    [HarmonyPatch(typeof(DebugToolsGeneral), "Discard")]
    internal static class Patch_DebugToolsGeneral_Discard_CinderCrystalCorpse
    {
        private static void Prefix(out bool __state)
        {
            CinderCrystalCorpseUtility.PushDestructionAllowed();
            __state = true;
        }

        private static void Finalizer(bool __state)
        {
            if (__state)
            {
                CinderCrystalCorpseUtility.PopDestructionAllowed();
            }
        }
    }

    [HarmonyPatch(typeof(DebugToolsPawns), "Resurrect")]
    internal static class Patch_DebugToolsPawns_Resurrect_CinderCrystalCorpse
    {
        private static void Prefix(out bool __state)
        {
            CinderCrystalCorpseUtility.PushResurrectionAllowed();
            __state = true;
        }

        private static void Finalizer(bool __state)
        {
            if (__state)
            {
                CinderCrystalCorpseUtility.PopResurrectionAllowed();
            }
        }
    }

    // The corpse's own "DEV: Resurrect" gizmo installs a lambda that calls
    // TryResurrect directly, so wrap that command when the gizmos are built.
    [HarmonyPatch(typeof(Corpse), nameof(Corpse.GetGizmos))]
    internal static class Patch_Corpse_GetGizmos_CinderCrystalCorpse
    {
        private static void Postfix(ref IEnumerable<Gizmo> __result)
        {
            if (__result != null)
            {
                __result = WrapDevResurrect(__result);
            }
        }

        private static IEnumerable<Gizmo> WrapDevResurrect(IEnumerable<Gizmo> gizmos)
        {
            foreach (Gizmo gizmo in gizmos)
            {
                if (gizmo is Command_Action command &&
                    command.defaultLabel == "DEV: Resurrect")
                {
                    Action original = command.action;
                    command.action = delegate
                    {
                        CinderCrystalCorpseUtility.PushResurrectionAllowed();
                        try
                        {
                            original?.Invoke();
                        }
                        finally
                        {
                            CinderCrystalCorpseUtility.PopResurrectionAllowed();
                        }
                    };
                }

                yield return gizmo;
            }
        }
    }
}
