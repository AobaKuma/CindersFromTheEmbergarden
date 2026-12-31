using HarmonyLib;
using Verse;

namespace Embergarden
{
    // Clear transient harmony state when a game is initialized or loaded.
    // Finalizers normally pop these, but this is a belt-and-suspenders recovery
    // for a broken third-party patch flow that leaves a context or permission
    // depth behind.
    [HarmonyPatch(typeof(Game), nameof(Game.FinalizeInit))]
    internal static class Patch_Game_FinalizeInit_CinderRuntimeState
    {
        private static void Postfix()
        {
            CinderCrystalCorpseUtility.ResetTransientState();
            CinderRaidGenerationContext.Clear();
            CinderIncidentContext.Clear();
        }
    }
}
