using System;
using System.Collections.Generic;
using System.Reflection;
using HarmonyLib;
using RimWorld;
using Verse;

namespace Embergarden
{
    internal static class CinderRaidGenerationUtility
    {
        internal const string OurPackageId = "breadmo.cinders";

        internal static bool IsOtherModAssembly(Assembly assembly)
        {
            return assembly != null &&
                   assembly != typeof(IncidentWorker).Assembly &&
                   assembly != typeof(CinderMod).Assembly;
        }

        internal static bool IsOtherModIncident(IncidentWorker worker)
        {
            if (worker == null)
            {
                return false;
            }

            IncidentDef def = worker.def;
            if (def?.modContentPack != null &&
                !def.modContentPack.IsOfficialMod &&
                !string.Equals(def.modContentPack.PackageId, OurPackageId,
                    StringComparison.OrdinalIgnoreCase))
            {
                return true;
            }

            return IsOtherModAssembly(worker.GetType().Assembly);
        }

        internal static bool IsOurCinderFaction(FactionDef factionDef)
        {
            return factionDef != null &&
                   factionDef.modContentPack != null &&
                   string.Equals(factionDef.modContentPack.PackageId, OurPackageId,
                       StringComparison.OrdinalIgnoreCase) &&
                   factionDef.defName != null &&
                   factionDef.defName.StartsWith("Cinder_", StringComparison.Ordinal);
        }

        internal static bool CanHaveCinderResurrection(PawnKindDef kind, FactionDef factionDef)
        {
            if (kind == null || !kind.RaceProps.Humanlike)
            {
                return false;
            }

            if (kind.startingHediffs != null)
            {
                for (int i = 0; i < kind.startingHediffs.Count; i++)
                {
                    if (kind.startingHediffs[i]?.def == Cider_DefOf.Cinder_Resurrect)
                    {
                        return true;
                    }
                }
            }

            if (kind.race?.comps != null)
            {
                for (int i = 0; i < kind.race.comps.Count; i++)
                {
                    if (kind.race.comps[i] is CompProperties_AddHediff addHediff &&
                        addHediff.hediffDefs != null &&
                        addHediff.hediffDefs.Contains(Cider_DefOf.Cinder_Resurrect) &&
                        (addHediff.skipPawnKindDefs == null ||
                         !addHediff.skipPawnKindDefs.Contains(kind)))
                    {
                        return true;
                    }
                }
            }

            XenotypeDef cinderXenotype =
                DefDatabase<XenotypeDef>.GetNamedSilentFail("Cinder_Xenotype");
            if (cinderXenotype != null)
            {
                if (kind.xenotypeSet != null && kind.xenotypeSet.Contains(cinderXenotype))
                {
                    return true;
                }

                if (kind.race == ThingDefOf.Human && kind.useFactionXenotypes &&
                    factionDef?.xenotypeSet != null &&
                    factionDef.xenotypeSet.Contains(cinderXenotype))
                {
                    return true;
                }
            }

            return false;
        }

        internal static bool IsOurHumanCinderKind(PawnKindDef kind)
        {
            return kind != null &&
                   kind.race == ThingDefOf.Human &&
                   kind.modContentPack != null &&
                   string.Equals(kind.modContentPack.PackageId, OurPackageId,
                       StringComparison.OrdinalIgnoreCase) &&
                   CanHaveCinderResurrection(kind, null);
        }

        internal static bool HasResurrection(Pawn pawn)
        {
            HediffDef resurrect = Cider_DefOf.Cinder_Resurrect;
            if (pawn?.health?.hediffSet?.HasHediff(resurrect) == true)
            {
                return true;
            }

            if (pawn?.genes?.GenesListForReading == null)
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

    }

    internal static class CinderRaidGenerationContext
    {
        private struct RaidFrame
        {
            public bool otherMod;
        }

        private static readonly List<RaidFrame> frames = new List<RaidFrame>();

        internal static void Clear()
        {
            frames.Clear();
        }

        internal static bool InRaid => frames.Count > 0;

        internal static bool CurrentIsOtherModRaid =>
            frames.Count > 0 && frames[frames.Count - 1].otherMod;

        internal static void Push(bool otherMod)
        {
            frames.Add(new RaidFrame { otherMod = otherMod });
        }

        internal static void Pop()
        {
            if (frames.Count > 0)
            {
                frames.RemoveAt(frames.Count - 1);
            }
        }
    }

    internal static class CinderIncidentContext
    {
        private static readonly List<bool> otherModFrames = new List<bool>();

        internal static void Clear()
        {
            otherModFrames.Clear();
        }

        internal static bool CurrentIsOtherModIncident =>
            otherModFrames.Count > 0 && otherModFrames[otherModFrames.Count - 1];

        internal static void Push(bool otherMod)
        {
            otherModFrames.Add(otherMod);
        }

        internal static void Pop()
        {
            if (otherModFrames.Count > 0)
            {
                otherModFrames.RemoveAt(otherModFrames.Count - 1);
            }
        }
    }

    [HarmonyPatch(typeof(IncidentWorker), nameof(IncidentWorker.TryExecute))]
    internal static class Patch_IncidentWorker_TryExecute_CinderRaidGeneration
    {
        private static void Prefix(IncidentWorker __instance, out int __state)
        {
            __state = 0;
            if (__instance == null)
            {
                return;
            }

            CinderIncidentContext.Push(
                CinderRaidGenerationUtility.IsOtherModIncident(__instance));
            __state = 1;
        }

        private static void Finalizer(int __state)
        {
            if (__state == 1)
            {
                CinderIncidentContext.Pop();
            }
        }
    }

    [HarmonyPatch(typeof(IncidentWorker_Raid), "TryExecuteWorker")]
    internal static class Patch_IncidentWorkerRaid_TryExecuteWorker_CinderRaidGeneration
    {
        private static void Prefix(IncidentWorker_Raid __instance, out int __state)
        {
            __state = 0;
            if (__instance == null)
            {
                return;
            }

            bool otherMod = false;
            IncidentDef def = __instance.def;
            if (def?.modContentPack != null &&
                !def.modContentPack.IsOfficialMod &&
                !string.Equals(def.modContentPack.PackageId,
                    CinderRaidGenerationUtility.OurPackageId,
                    StringComparison.OrdinalIgnoreCase))
            {
                otherMod = true;
            }

            if (CinderRaidGenerationUtility.IsOtherModAssembly(__instance.GetType().Assembly))
            {
                otherMod = true;
            }

            CinderRaidGenerationContext.Push(otherMod);
            __state = 1;
        }

        private static void Finalizer(int __state)
        {
            if (__state == 1)
            {
                CinderRaidGenerationContext.Pop();
            }
        }
    }

    [HarmonyPatch(typeof(PawnGroupMakerUtility), nameof(PawnGroupMakerUtility.PawnGenOptionValid))]
    internal static class Patch_PawnGroupMakerUtility_PawnGenOptionValid_CinderRaidGeneration
    {
        private static bool Prefix(PawnGenOption o, PawnGroupMakerParms groupParms, ref bool __result)
        {
            if (o?.kind == null)
            {
                return true;
            }

            bool inRaid = CinderRaidGenerationContext.InRaid ||
                          groupParms?.raidStrategy != null;
            if (!inRaid)
            {
                return true;
            }

            FactionDef factionDef = groupParms?.faction?.def;
            if (!CinderRaidGenerationUtility.CanHaveCinderResurrection(o.kind, factionDef))
            {
                return true;
            }

            bool otherMod = CinderRaidGenerationContext.CurrentIsOtherModRaid ||
                            CinderIncidentContext.CurrentIsOtherModIncident;
            bool ownCinderFaction = CinderRaidGenerationUtility.IsOurCinderFaction(factionDef);
            if (otherMod || !ownCinderFaction)
            {
                __result = false;
                return false;
            }

            return true;
        }
    }

    [HarmonyPatch(typeof(PawnGroupKindWorker), nameof(PawnGroupKindWorker.GeneratePawns),
        new[] { typeof(PawnGroupMakerParms), typeof(PawnGroupMaker), typeof(bool) })]
    internal static class Patch_PawnGroupKindWorker_GeneratePawns_CinderRaidGeneration
    {
        private static void Postfix(PawnGroupMakerParms parms, ref List<Pawn> __result)
        {
            if (__result == null || parms == null ||
                (parms.raidStrategy == null && !CinderRaidGenerationContext.InRaid))
            {
                return;
            }

            bool otherMod = CinderRaidGenerationContext.CurrentIsOtherModRaid ||
                            CinderIncidentContext.CurrentIsOtherModIncident;
            FactionDef factionDef = parms.faction?.def;
            bool ownCinderFaction = CinderRaidGenerationUtility.IsOurCinderFaction(factionDef);

            // Safety net for third-party raid generators that bypass the vanilla
            // option validation. Normal selection already filters these kinds.
            if (otherMod || !ownCinderFaction)
            {
                for (int i = __result.Count - 1; i >= 0; i--)
                {
                    Pawn pawn = __result[i];
                    if (pawn == null)
                    {
                        __result.RemoveAt(i);
                        continue;
                    }

                    if (CinderRaidGenerationUtility.HasResurrection(pawn))
                    {
                        __result.RemoveAt(i);
                        pawn.Destroy(DestroyMode.Vanish);
                    }
                }
            }

            Dictionary<PawnKindDef, int> counts = new Dictionary<PawnKindDef, int>();
            for (int i = 0; i < __result.Count; i++)
            {
                Pawn pawn = __result[i];
                PawnKindDef kind = pawn?.kindDef;
                if (!CinderRaidGenerationUtility.IsOurHumanCinderKind(kind) ||
                    kind.maxPerGroup <= 0 ||
                    kind.maxPerGroup == int.MaxValue)
                {
                    continue;
                }

                counts.TryGetValue(kind, out int count);
                count++;
                counts[kind] = count;
                if (count <= kind.maxPerGroup)
                {
                    continue;
                }

                __result.RemoveAt(i);
                i--;
                pawn.Destroy(DestroyMode.Vanish);
            }
        }
    }
}
