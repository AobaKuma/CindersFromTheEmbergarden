using System;
using System.Collections.Generic;
using HarmonyLib;
using RimWorld;
using UnityEngine;
using Verse;
using Verse.AI;

namespace Embergarden
{
    [HarmonyPatch(typeof(FloatMenuMakerMap), nameof(FloatMenuMakerMap.GetOptions))]
    internal static class Patch_FloatMenuMakerMap_GetOptions_WeaponSwapPrioritize
    {
        private static readonly string[] PriorityWorkGivers =
        {
            "ConstructFinishFrames",
            "ConstructDeliverResourcesToFrames",
            "ConstructDeliverResourcesToBlueprints"
        };

        private static void Postfix(List<Pawn> selectedPawns, Vector3 clickPos, List<FloatMenuOption> __result)
        {
            if (__result == null || selectedPawns == null || selectedPawns.Count != 1) return;

            Map map = Find.CurrentMap;
            if (map == null) return;

            Pawn pawn = selectedPawns[0];
            if (pawn == null || !pawn.Spawned || pawn.Map != map || pawn.Downed || pawn.Drafted ||
                pawn.Faction != Faction.OfPlayer || pawn.workSettings == null || pawn.RaceProps.IsMechanoid)
            {
                return;
            }
            if (!FloatMenuMakerMap.ShouldGenerateFloatMenuForPawn(pawn).Accepted) return;

            var context = new FloatMenuContext(selectedPawns, clickPos, map);
            if (!context.ClickedCell.InBounds(map)) return;

            var seenSites = new HashSet<int>();
            foreach (Thing clickedThing in context.ClickedThings)
            {
                Thing site = ResolveSwapSite(clickedThing);
                if (site == null || !site.Spawned || site.Map != map || !seenSites.Add(site.thingIDNumber)) continue;

                // If vanilla already supplied an enabled prioritize option for the
                // site itself, do not add a second one. The Stilt building has no
                // such option, because its construction target is the separate site.
                if (HasEnabledSiteOption(__result, site)) continue;

                FloatMenuOption option = BuildPrioritizeOption(pawn, site);
                if (option != null) __result.Add(option);
            }
        }

        private static Thing ResolveSwapSite(Thing clickedThing)
        {
            if (clickedThing == null) return null;

            if (clickedThing is Blueprint_Build blueprint && IsSwapSiteDef(blueprint.BuildDef))
                return blueprint;
            if (clickedThing is Frame frame && IsSwapSiteDef(frame.BuildDef))
                return frame;

            CompUseEffect_ActivateMech comp = clickedThing.TryGetComp<CompUseEffect_ActivateMech>();
            if (comp != null && comp.HasPendingWeaponSwap)
                return comp.PendingSwapSiteThing;

            return null;
        }

        private static bool IsSwapSiteDef(ThingDef def)
        {
            return def != null && def.thingClass == typeof(Building_WeaponSwapInstallation);
        }

        private static bool HasEnabledSiteOption(List<FloatMenuOption> options, Thing site)
        {
            foreach (FloatMenuOption option in options)
            {
                if (option != null && option.revalidateClickTarget == site)
                    return true;
            }
            return false;
        }

        private static FloatMenuOption BuildPrioritizeOption(Pawn pawn, Thing site)
        {
            WorkGiver_Scanner scanner = null;
            Job job = null;
            string failReason = null;

            foreach (string defName in PriorityWorkGivers)
            {
                WorkGiverDef def = DefDatabase<WorkGiverDef>.GetNamedSilentFail(defName);
                if (!(def?.Worker is WorkGiver_Scanner candidate)) continue;
                if (!candidate.def.directOrderable) continue;
                if (!candidate.PotentialWorkThingRequest.Accepts(site)) continue;
                if (pawn.Drafted && !candidate.def.canBeDoneWhileDrafted) continue;

                JobFailReason.Clear();
                if (candidate.ShouldSkip(pawn, forced: true)) continue;

                if (candidate.HasJobOnThing(pawn, site, forced: true))
                {
                    Job candidateJob = candidate.JobOnThing(pawn, site, forced: true);
                    if (candidateJob != null)
                    {
                        scanner = candidate;
                        job = candidateJob;
                        break;
                    }
                }
                if (JobFailReason.HaveReason)
                    failReason = JobFailReason.Reason;
            }

            string label = "Cinder_WeaponSwapPrioritize".Translate(site.LabelCap).Resolve();
            if (job == null || scanner == null)
            {
                string reason = failReason.NullOrEmpty()
                    ? "Cinder_WeaponSwapPrioritizeUnavailable".Translate().Resolve()
                    : failReason;
                return new FloatMenuOption(label + ": " + reason.CapitalizeFirst(), null, MenuOptionPriority.High);
            }

            WorkTypeDef workType = scanner.def.workType;
            PawnCapacityDef missingCapacity = scanner.MissingRequiredCapacity(pawn);
            string disableReason = null;
            if (missingCapacity != null)
            {
                disableReason = "CannotMissingHealthActivities".Translate(missingCapacity.label).Resolve();
            }
            else if (pawn.WorkTagIsDisabled(scanner.def.workTags))
            {
                disableReason = "CannotPrioritizeWorkGiverDisabled".Translate(scanner.def.label).Resolve();
            }
            else if (workType != null && pawn.WorkTypeIsDisabled(workType))
            {
                disableReason = "CannotPrioritizeWorkTypeDisabled".Translate(workType.gerundLabel).Resolve();
            }
            else if (workType != null && pawn.workSettings.GetPriority(workType) == 0)
            {
                disableReason = "CannotPrioritizeNotAssignedToWorkType".Translate(workType.gerundLabel).Resolve();
            }
            else if (site.IsForbidden(pawn))
            {
                disableReason = "CannotPrioritizeForbidden".Translate(site.Label, site).Resolve();
            }
            else if (!pawn.CanReach(site, scanner.PathEndMode, Danger.Deadly))
            {
                disableReason = "NoPath".Translate().Resolve();
            }

            if (disableReason != null)
                return new FloatMenuOption(label + ": " + disableReason.CapitalizeFirst(), null, MenuOptionPriority.High);

            job.workGiverDef = scanner.def;
            var option = new FloatMenuOption(label, delegate
            {
                pawn.jobs.TryTakeOrderedJobPrioritizedWork(job, scanner, site.Position);
            }, MenuOptionPriority.High);
            return FloatMenuUtility.DecoratePrioritizedTask(option, pawn, site);
        }
    }
}
