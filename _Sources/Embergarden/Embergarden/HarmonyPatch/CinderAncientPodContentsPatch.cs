using System;
using System.Collections.Generic;
using HarmonyLib;
using RimWorld;
using Verse;

namespace Embergarden
{
    [HarmonyPatch(typeof(ThingSetMaker), nameof(ThingSetMaker.Generate), new[] { typeof(ThingSetMakerParams) })]
    internal static class Patch_ThingSetMaker_AncientPodContents_CinderResurrection
    {
        private const int MaxRerolls = 10;

        [ThreadStatic]
        private static bool rerolling;

        private static void Postfix(ThingSetMaker __instance, ThingSetMakerParams parms, ref List<Thing> __result)
        {
            if (rerolling || __result == null ||
                !(__instance is ThingSetMaker_MapGen_AncientPodContents) ||
                !ContainsResurrectionPawn(__result))
            {
                return;
            }

            rerolling = true;
            try
            {
                for (int attempt = 0; attempt < MaxRerolls; attempt++)
                {
                    List<Thing> candidate = __instance.Generate(parms);
                    if (!ContainsResurrectionPawn(candidate))
                    {
                        DestroyGeneratedThings(__result);
                        __result = candidate;
                        return;
                    }

                    DestroyGeneratedThings(candidate);
                }

                for (int i = __result.Count - 1; i >= 0; i--)
                {
                    if (IsResurrectionPawn(__result[i]))
                    {
                        Thing thing = __result[i];
                        __result.RemoveAt(i);
                        DestroyGeneratedThing(thing);
                    }
                }
            }
            finally
            {
                rerolling = false;
            }
        }

        private static bool ContainsResurrectionPawn(List<Thing> things)
        {
            if (things == null)
            {
                return false;
            }

            for (int i = 0; i < things.Count; i++)
            {
                if (IsResurrectionPawn(things[i]))
                {
                    return true;
                }
            }

            return false;
        }

        private static bool IsResurrectionPawn(Thing thing)
        {
            Pawn pawn = thing as Pawn;
            if (pawn == null && thing is Corpse corpse)
            {
                pawn = corpse.InnerPawn;
            }

            if (pawn == null)
            {
                return false;
            }

            HediffDef resurrect = Cider_DefOf.Cinder_Resurrect;
            if (resurrect != null && pawn.health?.hediffSet?.HasHediff(resurrect) == true)
            {
                return true;
            }

            if (!ModsConfig.BiotechActive || pawn.genes?.GenesListForReading == null)
            {
                return false;
            }

            GeneDef revive = DefDatabase<GeneDef>.GetNamedSilentFail("Cinder_Revive");
            if (revive == null)
            {
                return false;
            }

            List<Gene> genes = pawn.genes.GenesListForReading;
            for (int i = 0; i < genes.Count; i++)
            {
                if (genes[i].def == revive && genes[i].Active)
                {
                    return true;
                }
            }

            return false;
        }

        private static void DestroyGeneratedThings(List<Thing> things)
        {
            if (things == null)
            {
                return;
            }

            for (int i = things.Count - 1; i >= 0; i--)
            {
                DestroyGeneratedThing(things[i]);
            }
            things.Clear();
        }

        private static void DestroyGeneratedThing(Thing thing)
        {
            if (thing == null || thing.Destroyed)
            {
                return;
            }

            try
            {
                thing.Destroy(DestroyMode.Vanish);
            }
            catch (Exception exception)
            {
                Log.Warning("[Embergarden] Failed to discard a rejected ancient pod contents pawn: " + exception);
            }
        }
    }
}
