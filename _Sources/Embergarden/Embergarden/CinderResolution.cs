using System.Collections.Generic;
using System.Linq;
using LudeonTK;
using RimWorld;
using UnityEngine;
using Verse;
using Verse.AI;

namespace Embergarden
{
    public class CompProperties_CinderResolution : CompProperties
    {
        public int investigationTicks = 2500;

        public CompProperties_CinderResolution()
        {
            compClass = typeof(CompCinderResolution);
        }
    }

    public class CompCinderResolution : ThingComp
    {
        private const int InvestigationTicksPerDay = 2500;

        // Vanilla monolith rate: 5 study interactions, 1 knowledge total,
        // 600 ticks per interaction before ResearchSpeed. This is a fixed
        // baseline; no monolith needs to exist on the map.
        private const float MonolithKnowledgePerInteraction = 0.2f;

        private bool autoInvestigation;
        private bool investigationActive;
        private ResearchProjectDef currentProject;
        private ResearchProjectDef debugForcedProject;
        private int investigationDay = -1;
        private int investigationTicksToday;
        private int cooldownUntilTick;

        private CompProperties_CinderResolution Props => (CompProperties_CinderResolution)props;

        internal bool AutoInvestigation => autoInvestigation;

        internal ResearchProjectDef CurrentProject => currentProject;

        public override void PostExposeData()
        {
            base.PostExposeData();
            Scribe_Values.Look(ref autoInvestigation, "autoInvestigation", false);
            Scribe_Defs.Look(ref currentProject, "currentProject");
            Scribe_Defs.Look(ref debugForcedProject, "debugForcedProject");
            Scribe_Values.Look(ref investigationDay, "investigationDay", -1);
            Scribe_Values.Look(ref investigationTicksToday, "investigationTicksToday", 0);
            Scribe_Values.Look(ref cooldownUntilTick, "cooldownUntilTick", 0);
        }

        public override void PostSpawnSetup(bool respawningAfterLoad)
        {
            base.PostSpawnSetup(respawningAfterLoad);
            if (parent.Faction != Faction.OfPlayer)
            {
                parent.SetFaction(Faction.OfPlayer);
            }

            if (parent.Rotation != Rot4.North)
            {
                parent.Rotation = Rot4.North;
            }
        }

        public override void CompTick()
        {
            if (!parent.Spawned || parent.Map == null || GenTicks.TicksGame % 250 != 0)
            {
                return;
            }

            if (!autoInvestigation || investigationActive)
            {
                return;
            }

            if (!CanInvestigateNow())
            {
                return;
            }

            if (!EnsureCurrentProject())
            {
                return;
            }

            Pawn researcher = FindResearcher();
            if (researcher == null)
            {
                return;
            }

            Job job = JobMaker.MakeJob(Cider_DefOf.Cinder_InvestigateResolution, parent);
            if (researcher.jobs.TryTakeOrderedJob(job, JobTag.Misc))
            {
                investigationActive = true;
            }
        }

        private Pawn FindResearcher()
        {
            Pawn best = null;
            float bestScore = float.NegativeInfinity;
            foreach (Pawn pawn in parent.Map.mapPawns.FreeColonistsSpawned)
            {
                if (pawn == null ||
                    pawn.Dead ||
                    pawn.Downed ||
                    pawn.Drafted ||
                    pawn.workSettings == null ||
                    !pawn.workSettings.WorkIsActive(WorkTypeDefOf.Research) ||
                    !pawn.CanReach(parent, PathEndMode.Touch, Danger.Deadly))
                {
                    continue;
                }

                float score = pawn.GetStatValue(StatDefOf.ResearchSpeed);
                if (score > bestScore)
                {
                    best = pawn;
                    bestScore = score;
                }
            }

            if (best != null)
            {
                return best;
            }

            foreach (Pawn pawn in parent.Map.mapPawns.FreeColonistsSpawned)
            {
                if (pawn == null ||
                    pawn.Dead ||
                    pawn.Downed ||
                    pawn.Drafted ||
                    !pawn.CanReach(parent, PathEndMode.Touch, Danger.Deadly))
                {
                    continue;
                }

                float score = pawn.GetStatValue(StatDefOf.ResearchSpeed);
                if (score > bestScore)
                {
                    best = pawn;
                    bestScore = score;
                }
            }

            return bestScore > 0f ? best : null;
        }

        public override string CompInspectStringExtra()
        {
            int now = GenTicks.TicksGame;
            if (!autoInvestigation && currentProject == null && now >= cooldownUntilTick)
            {
                return null;
            }

            if (now < cooldownUntilTick)
            {
                return "Cinder_Resolution_InspectCooldown"
                    .Translate((cooldownUntilTick - now).ToStringTicksToPeriod())
                    .ToString();
            }

            if (currentProject == null)
            {
                return "Cinder_Resolution_InspectWaiting".Translate().ToString();
            }

            string prefix = autoInvestigation
                ? "Cinder_Resolution_InspectAutoPrefix".Translate().ToString()
                : "Cinder_Resolution_InspectManualPrefix".Translate().ToString();
            return "Cinder_Resolution_InspectProgress"
                .Translate(prefix, currentProject.LabelCap,
                    currentProject.ProgressApparentString, currentProject.CostApparent.ToString("F0"))
                .ToString();
        }

        public override IEnumerable<FloatMenuOption> CompFloatMenuOptions(Pawn selPawn)
        {
            foreach (FloatMenuOption option in base.CompFloatMenuOptions(selPawn))
            {
                yield return option;
            }

            if (selPawn == null ||
                !selPawn.IsColonist ||
                selPawn.Dead ||
                selPawn.Downed ||
                selPawn.Drafted ||
                selPawn.WorkTypeIsDisabled(WorkTypeDefOf.Research) ||
                selPawn.GetStatValue(StatDefOf.ResearchSpeed) <= 0f ||
                !selPawn.CanReach(parent, PathEndMode.Touch, Danger.Deadly) ||
                !CanInvestigateNow() ||
                !HasInvestigableProject())
            {
                yield break;
            }

            yield return FloatMenuUtility.DecoratePrioritizedTask(
                new FloatMenuOption("Cinder_Resolution_PriorityInvestigate".Translate().ToString(), delegate
                {
                    OrderPriorityInvestigation(selPawn);
                }, MenuOptionPriority.High),
                selPawn,
                parent);
        }

        private void OrderPriorityInvestigation(Pawn selPawn)
        {
            if (!EnsureCurrentProject())
            {
                return;
            }

            Job job = JobMaker.MakeJob(Cider_DefOf.Cinder_InvestigateResolution, parent);
            job.targetB = parent;
            if (selPawn.jobs.TryTakeOrderedJob(job, JobTag.Misc))
            {
                investigationActive = true;
            }
        }

        private bool HasInvestigableProject()
        {
            if (currentProject != null && !currentProject.IsFinished)
            {
                return true;
            }

            foreach (ResearchProjectDef project in DefDatabase<ResearchProjectDef>.AllDefs)
            {
                if (IsInvestigableProject(project))
                {
                    return true;
                }
            }

            return false;
        }

        private static bool IsKnowledgeProject(ResearchProjectDef project)
        {
            return project != null &&
                   project.baseCost <= 0f &&
                   project.knowledgeCost > 0f;
        }

        private static bool IsInvestigableProject(ResearchProjectDef project)
        {
            if (project == null || project.IsFinished)
            {
                return false;
            }

            if (IsKnowledgeProject(project))
            {
                // Anomaly knowledge projects (including DMS sealed projects)
                // are allowed even while hidden by discovery gating. The
                // project is still completed through ResearchManager's normal
                // FinishProject path, so DMS post-completion hooks run.
                return ModsConfig.AnomalyActive &&
                       project.knowledgeCategory != null;
            }

            return !project.IsHidden &&
                   project.baseCost > 0f &&
                   project.techLevel >= TechLevel.Industrial;
        }

        public override IEnumerable<Gizmo> CompGetGizmosExtra()
        {
            foreach (Gizmo gizmo in base.CompGetGizmosExtra())
            {
                yield return gizmo;
            }

            if (parent?.Faction != Faction.OfPlayer)
            {
                yield break;
            }

            yield return new Command_Toggle
            {
                defaultLabel = "Cinder_Resolution_AutoLabel".Translate().ToString(),
                defaultDesc = "Cinder_Resolution_AutoDesc".Translate().ToString(),
                icon = ContentFinder<Texture2D>.Get("UI/Icon/Investigating stela", false),
                isActive = () => autoInvestigation,
                toggleAction = delegate
                {
                    autoInvestigation = !autoInvestigation;
                }
            };

            yield return new Command_Action
            {
                defaultLabel = "Cinder_Resolution_ViewLabel".Translate().ToString(),
                defaultDesc = "Cinder_Resolution_ViewDesc".Translate().ToString(),
                icon = ContentFinder<Texture2D>.Get("UI/Icon/ReviewResolution", false),
                action = OpenResolution
            };
        }

        internal void AddInvestigationProgress(Pawn researcher, int delta)
        {
            int now = GenTicks.TicksGame;
            SyncInvestigationDay(now);
            if (now < cooldownUntilTick || investigationTicksToday >= InvestigationTicksPerDay)
            {
                return;
            }

            ResearchProjectDef project = currentProject;
            if (researcher == null || project == null)
            {
                currentProject = null;
                return;
            }

            if (project.IsFinished)
            {
                if (!project.PrerequisitesCompleted)
                {
                    FinishProjectIgnoringPrerequisites(project, researcher);
                }

                currentProject = null;
                return;
            }

            if (IsKnowledgeProject(project))
            {
                bool useMonolithRate = ModsConfig.AnomalyActive &&
                    ResearchTabDefOf.Anomaly != null &&
                    project.tab == ResearchTabDefOf.Anomaly;
                AddKnowledgeProgress(project, researcher, delta, now, useMonolithRate);
                return;
            }

            float amount = researcher.GetStatValue(StatDefOf.ResearchSpeed);
            amount *= GetInvestigationSpeedFactor();
            amount *= delta;
            amount *= 0.00825f;
            amount *= Find.Storyteller.difficulty.researchSpeedFactor;
            if (researcher.Faction != null)
            {
                amount /= project.CostFactor(researcher.Faction.def.techLevel);
            }

            if (DebugSettings.fastResearch)
            {
                amount *= 500f;
            }

            researcher.records?.AddTo(RecordDefOf.ResearchPointsResearched, amount);
            bool prerequisitesWereCompleted = project.PrerequisitesCompleted;
            Find.ResearchManager.AddProgress(project, amount, researcher);
            researcher.skills?.Learn(SkillDefOf.Intellectual, 0.1f * delta);

            investigationTicksToday++;
            if (investigationTicksToday >= InvestigationTicksPerDay)
            {
                cooldownUntilTick = now + 60000;
            }

            if (project.IsFinished)
            {
                if (!prerequisitesWereCompleted)
                {
                    FinishProjectIgnoringPrerequisites(project, researcher);
                }

                currentProject = null;
            }
        }

        private void AddKnowledgeProgress(ResearchProjectDef project, Pawn researcher,
            int delta, int now, bool useMonolithRate)
        {
            if (!ModsConfig.AnomalyActive || project.knowledgeCategory == null)
            {
                currentProject = null;
                return;
            }

            bool prerequisitesWereCompleted = project.PrerequisitesCompleted;
            float amount;
            if (useMonolithRate)
            {
                float researchSpeed = researcher.GetStatValue(StatDefOf.ResearchSpeed);
                float studyEfficiency = researcher.GetStatValue(StatDefOf.StudyEfficiency);
                float studyTicks = 600f / Mathf.Max(researchSpeed, 0.001f);
                amount = MonolithKnowledgePerInteraction * studyEfficiency * delta / studyTicks;
            }
            else
            {
                amount = researcher.GetStatValue(StatDefOf.ResearchSpeed);
                amount *= GetInvestigationSpeedFactor();
                amount *= delta;
                amount *= 0.00825f;
                amount *= Find.Storyteller.difficulty.researchSpeedFactor;
                if (researcher.Faction != null)
                {
                    amount /= project.CostFactor(researcher.Faction.def.techLevel);
                }

                if (DebugSettings.fastResearch)
                {
                    amount *= 500f;
                }

                researcher.records?.AddTo(RecordDefOf.ResearchPointsResearched, amount);
            }

            bool finishedByKnowledge = Find.ResearchManager.ApplyKnowledge(
                project, amount, out float remainder);
            researcher.skills?.Learn(SkillDefOf.Intellectual, 0.1f * delta);

            investigationTicksToday++;
            if (investigationTicksToday >= InvestigationTicksPerDay)
            {
                cooldownUntilTick = now + 60000;
            }

            if (finishedByKnowledge &&
                remainder > 0f &&
                project.knowledgeCategory.overflowCategory != null)
            {
                Find.ResearchManager.ApplyKnowledge(
                    project.knowledgeCategory.overflowCategory, remainder);
            }

            if (project.IsFinished)
            {
                if (!prerequisitesWereCompleted)
                {
                    FinishProjectIgnoringPrerequisites(project, researcher);
                }

                currentProject = null;
            }
        }

        internal void DebugSetCurrentProject(ResearchProjectDef project)
        {
            debugForcedProject = project;
            currentProject = project;
            int now = GenTicks.TicksGame;
            investigationDay = now / 60000;
            investigationTicksToday = 0;
            cooldownUntilTick = 0;
        }

        internal bool DebugCompleteCurrentProject(out ResearchProjectDef project)
        {
            project = currentProject ?? debugForcedProject;
            if (project == null)
            {
                return false;
            }

            if (!project.IsFinished)
            {
                FinishProjectIgnoringPrerequisites(project, null);
            }

            currentProject = null;
            debugForcedProject = null;
            int now = GenTicks.TicksGame;
            investigationDay = now / 60000;
            investigationTicksToday = 0;
            cooldownUntilTick = 0;
            return true;
        }

        internal bool CanInvestigateNow()
        {
            int now = GenTicks.TicksGame;
            SyncInvestigationDay(now);
            return now >= cooldownUntilTick && investigationTicksToday < InvestigationTicksPerDay;
        }

        private void SyncInvestigationDay(int now)
        {
            int day = now / 60000;
            if (day != investigationDay)
            {
                investigationDay = day;
                investigationTicksToday = 0;
            }
        }

        internal void NotifyInvestigationEnded()
        {
            investigationActive = false;
        }

        private float GetInvestigationSpeedFactor()
        {
            float? benchFactor = null;
            if (parent.TryGetComp<CompFacility>() is CompFacility facility &&
                facility.LinkedBuildings != null)
            {
                foreach (Thing linked in facility.LinkedBuildings)
                {
                    if (linked is Building_ResearchBench bench)
                    {
                        float value = bench.GetStatValue(StatDefOf.ResearchSpeedFactor);
                        benchFactor = benchFactor.HasValue
                            ? Mathf.Max(benchFactor.Value, value)
                            : value;
                    }
                }
            }

            return benchFactor ?? parent.GetStatValue(StatDefOf.ResearchSpeedFactor);
        }

        private bool EnsureCurrentProject()
        {
            if (debugForcedProject != null)
            {
                if (!debugForcedProject.IsFinished)
                {
                    currentProject = debugForcedProject;
                    return true;
                }

                debugForcedProject = null;
            }

            List<ResearchProjectDef> candidates = new List<ResearchProjectDef>();
            foreach (ResearchProjectDef project in DefDatabase<ResearchProjectDef>.AllDefs)
            {
                if (project == null ||
                    project.IsFinished ||
                    !IsInvestigableProject(project))
                {
                    continue;
                }

                candidates.Add(project);
            }

            if (candidates.Count == 0)
            {
                currentProject = null;
                return false;
            }

            List<ResearchProjectDef> polymerProjects = candidates
                .Where(project => project.tab?.defName == "Cinder_Tab")
                .ToList();

            if (polymerProjects.Count > 0)
            {
                if (currentProject != null &&
                    !currentProject.IsFinished &&
                    currentProject.tab?.defName == "Cinder_Tab")
                {
                    return true;
                }

                currentProject = PreferNonActiveProject(polymerProjects).RandomElement();
                return true;
            }

            if (currentProject != null && !currentProject.IsFinished)
            {
                return true;
            }

            currentProject = PreferNonActiveProject(candidates).RandomElementByWeight(
                ProjectSelectionWeight);
            return true;
        }

        private static List<ResearchProjectDef> PreferNonActiveProject(
            List<ResearchProjectDef> candidates)
        {
            ResearchProjectDef activeProject = Find.ResearchManager.GetProject();
            if (activeProject == null)
            {
                return candidates;
            }

            List<ResearchProjectDef> alternatives =
                candidates.Where(project => project != activeProject).ToList();
            return alternatives.Count > 0 ? alternatives : candidates;
        }

        private static float ProjectSelectionWeight(ResearchProjectDef project)
        {
            if (IsKnowledgeProject(project) && project.techLevel < TechLevel.Industrial)
            {
                // Vanilla Anomaly projects usually leave techLevel Undefined.
                return 1f;
            }

            return TechLevelSelectionWeight(project.techLevel);
        }

        private static float TechLevelSelectionWeight(TechLevel techLevel)
        {
            int stepsAboveIndustrial = (int)techLevel - (int)TechLevel.Industrial;
            if (stepsAboveIndustrial < 0)
            {
                return 0f;
            }

            return Mathf.Max(0.1f, 2f - 0.5f * stepsAboveIndustrial);
        }

        private static void FinishProjectIgnoringPrerequisites(ResearchProjectDef project, Pawn researcher)
        {
            List<ResearchProjectDef> prerequisites = project.prerequisites;
            project.prerequisites = null;
            try
            {
                Find.ResearchManager.FinishProject(project, true, researcher, true);
            }
            finally
            {
                project.prerequisites = prerequisites;
            }
        }

        private void OpenResolution()
        {
            Faction cradleFaction = CinderCradleFactionUtility.GetFaction();
            DiaOption viewFaction = CinderCradleFactionUtility.MakeViewOption();
            DiaNode node = new DiaNode(CinderResolutionText.Build());
            DiaOption confirm = new DiaOption("OK".Translate())
            {
                resolveTree = true,
                action = delegate
                {
                    DiaNode followUp = new DiaNode(CinderResolutionText.BuildFollowUp());
                    DiaOption followUpViewFaction = CinderCradleFactionUtility.MakeViewOption();
                    if (followUpViewFaction != null)
                    {
                        followUp.options.Add(followUpViewFaction);
                    }
                    followUp.options.Add(DiaOption.DefaultOK);
                    Find.WindowStack.Add(new Dialog_NodeTreeWithFactionInfo(
                        followUp,
                        cradleFaction,
                        title: null));
                }
            };

            if (viewFaction != null)
            {
                node.options.Add(viewFaction);
            }
            node.options.Add(confirm);
            Find.WindowStack.Add(new Dialog_NodeTreeWithFactionInfo(
                node,
                cradleFaction,
                title: "Cinder_Resolution_Title".Translate().ToString()));
        }
    }

    internal static class CinderResolutionText
    {
        internal static string Build()
        {
            Faction player = Faction.OfPlayer;
            GameComponent_CinderDeclaration data =
                Current.Game?.GetComponent<GameComponent_CinderDeclaration>();

            string factionName = player?.Name
                ?? "Cinder_Resolution_FallbackColony".Translate().ToString();
            if (player != null)
            {
                factionName = factionName.Colorize(player.Color);
            }

            Color gold = new Color(0.90f, 0.76f, 0.42f, 1f);
            string cradle = CinderCradleFactionUtility.GetDisplayName().Colorize(gold);
            string quotedCradle = "“" + cradle + "”";
            string date = data?.DeclarationDateText
                ?? "Cinder_Declaration_DateUnknown".Translate().ToString();
            int year = data?.ResolutionYear ?? 0;
            int serial = data?.ResolutionSerial ?? 0;

            return "Cinder_Resolution_Body"
                .Translate(serial.ToString("0000"), year, date, quotedCradle, cradle, factionName)
                .ToString();
        }

        internal static string BuildFollowUp()
        {
            Faction player = Faction.OfPlayer;
            string factionName = player?.Name
                ?? "Cinder_Resolution_FallbackColony".Translate().ToString();
            if (player != null)
            {
                factionName = factionName.Colorize(player.Color);
            }

            return "Cinder_Resolution_FollowUp".Translate(factionName).ToString();
        }
    }

    public class JobDriver_InvestigateResolution : JobDriver
    {
        public override bool TryMakePreToilReservations(bool errorOnFailed)
        {
            return pawn.Reserve(job.targetA, job, 1, -1, null, errorOnFailed);
        }

        protected override IEnumerable<Toil> MakeNewToils()
        {
            this.FailOnDespawnedOrNull(TargetIndex.A);
            this.FailOn(() =>
            {
                if (!(TargetThingA is ThingWithComps thing))
                {
                    return true;
                }

                CompCinderResolution comp = thing.TryGetComp<CompCinderResolution>();
                if (comp == null || !comp.CanInvestigateNow())
                {
                    return true;
                }

                if (comp.AutoInvestigation)
                {
                    return false;
                }

                return job.targetB.Thing != TargetThingA;
            });

            AddFinishAction(delegate
            {
                if (TargetThingA is ThingWithComps thing)
                {
                    thing.TryGetComp<CompCinderResolution>()?.NotifyInvestigationEnded();
                }
            });

            yield return Toils_Goto.GotoThing(TargetIndex.A, PathEndMode.Touch);

            Toil wait = Toils_General.Wait(2500, TargetIndex.A);
            wait.AddPreTickAction(delegate
            {
                if (TargetThingA is ThingWithComps thing &&
                    thing.TryGetComp<CompCinderResolution>() is CompCinderResolution comp)
                {
                    comp.AddInvestigationProgress(pawn, 1);
                }
            });
            wait.WithEffect(EffecterDefOf.Research, TargetIndex.A);
            wait.WithProgressBar(TargetIndex.A, () =>
            {
                if (TargetThingA is ThingWithComps thing &&
                    thing.TryGetComp<CompCinderResolution>() is CompCinderResolution comp &&
                    comp.CurrentProject != null)
                {
                    return comp.CurrentProject.ProgressPercent;
                }

                return 0f;
            });
            wait.FailOn(() =>
            {
                if (TargetThingA is ThingWithComps thing &&
                    thing.TryGetComp<CompCinderResolution>() is CompCinderResolution comp)
                {
                    return comp.CurrentProject == null;
                }

                return true;
            });
            yield return wait;
        }
    }

    internal static class DebugAction_CinderResolutionTest
    {
        [DebugAction("General", "Cinder test: set Resolution research project", false, false, false, false, false, 0, false,
            actionType = DebugActionType.Action, allowedGameStates = AllowedGameStates.PlayingOnMap)]
        private static void SetResolutionResearchProject()
        {
            CompCinderResolution comp = FindResolutionComp();
            if (comp == null)
            {
                Messages.Message("Cinder_Debug_Resolution_NoResolution".Translate(),
                    MessageTypeDefOf.RejectInput, false);
                return;
            }

            OpenTabPicker(comp);
        }

        [DebugAction("General", "Cinder test: instantly complete Resolution project", false, false, false, false, false, 0, false,
            actionType = DebugActionType.Action, allowedGameStates = AllowedGameStates.PlayingOnMap)]
        private static void CompleteResolutionProject()
        {
            CompCinderResolution comp = FindResolutionComp();
            if (comp == null)
            {
                Messages.Message("Cinder_Debug_Resolution_NoResolution".Translate(),
                    MessageTypeDefOf.RejectInput, false);
                return;
            }

            if (!comp.DebugCompleteCurrentProject(out ResearchProjectDef project))
            {
                Messages.Message("Cinder_Debug_Resolution_NoTarget".Translate(),
                    MessageTypeDefOf.RejectInput, false);
                return;
            }

            Messages.Message(
                "Cinder_Debug_Resolution_Completed".Translate(project.LabelCap, project.defName),
                MessageTypeDefOf.TaskCompletion, false);
        }

        private static CompCinderResolution FindResolutionComp()
        {
            foreach (Map map in Find.Maps)
            {
                if (map == null)
                {
                    continue;
                }

                foreach (Thing thing in map.listerThings.ThingsOfDef(
                             Cider_DefOf.Cinder_Resolution))
                {
                    if (thing == null || thing.Faction != Faction.OfPlayer)
                    {
                        continue;
                    }

                    CompCinderResolution comp =
                        thing.TryGetComp<CompCinderResolution>();
                    if (comp != null)
                    {
                        return comp;
                    }
                }
            }

            return null;
        }

        private static List<ResearchProjectDef> GetDebugProjects(ResearchTabDef tab,
            bool allProjects)
        {
            return DefDatabase<ResearchProjectDef>.AllDefsListForReading
                .Where(project =>
                    project != null &&
                    !project.IsFinished &&
                    (project.baseCost > 0f || project.knowledgeCost > 0f) &&
                    (allProjects || project.tab == tab))
                .OrderBy(project => project.LabelCap.ToString())
                .ToList();
        }

        private static void OpenTabPicker(CompCinderResolution comp)
        {
            List<ResearchProjectDef> projects = GetDebugProjects(null, allProjects: true);
            if (projects.Count == 0)
            {
                Messages.Message("Cinder_Debug_Resolution_NoUnfinished".Translate(),
                    MessageTypeDefOf.RejectInput, false);
                return;
            }

            List<ResearchTabDef> tabs = projects
                .Where(project => project.tab != null)
                .Select(project => project.tab)
                .Distinct()
                .OrderBy(tab => tab.LabelCap.ToString())
                .ToList();

            DiaNode node = new DiaNode(
                "Cinder_Debug_Resolution_PickerIntro".Translate().ToString());
            foreach (ResearchTabDef tab in tabs)
            {
                ResearchTabDef capturedTab = tab;
                int count = projects.Count(project => project.tab == capturedTab);
                node.options.Add(new DiaOption(
                    $"{capturedTab.LabelCap} [{count}]")
                {
                    resolveTree = true,
                    action = delegate { OpenProjectPicker(comp, capturedTab, false); }
                });
            }

            node.options.Add(new DiaOption("Cinder_Debug_Resolution_AllProjectsOption".Translate(projects.Count).ToString())
            {
                resolveTree = true,
                action = delegate { OpenProjectPicker(comp, null, true); }
            });
            node.options.Add(new DiaOption("Cinder_Debug_Resolution_Cancel".Translate().ToString()) { resolveTree = true });
            Find.WindowStack.Add(new Dialog_NodeTree(node,
                title: "Cinder_Debug_Resolution_PickerTitle".Translate().ToString()));
        }

        private static void OpenProjectPicker(CompCinderResolution comp,
            ResearchTabDef tab, bool allProjects)
        {
            List<ResearchProjectDef> projects = GetDebugProjects(tab, allProjects);
            if (projects.Count == 0)
            {
                Messages.Message("Cinder_Debug_Resolution_NoUnfinishedInCategory".Translate(),
                    MessageTypeDefOf.RejectInput, false);
                return;
            }

            string header = allProjects
                ? "Cinder_Debug_Resolution_HeaderAll".Translate().ToString()
                : "Cinder_Debug_Resolution_HeaderCategory".Translate(tab.LabelCap).ToString();
            DiaNode node = new DiaNode(
                header + "\n\n" + "Cinder_Debug_Resolution_PickerPrompt".Translate().ToString());
            foreach (ResearchProjectDef project in projects)
            {
                ResearchProjectDef capturedProject = project;
                string flags = string.Empty;
                if (project.knowledgeCost > 0f)
                {
                    flags += "Cinder_Debug_Resolution_FlagKnowledge".Translate().ToString();
                }

                if (project.IsHidden)
                {
                    flags += "Cinder_Debug_Resolution_FlagHidden".Translate().ToString();
                }

                node.options.Add(new DiaOption(
                    $"{project.LabelCap} ({project.defName}){flags}")
                {
                    resolveTree = true,
                    action = delegate
                    {
                        if (capturedProject.IsFinished)
                        {
                            Messages.Message(
                                "Cinder_Debug_Resolution_AlreadyFinished".Translate(),
                                MessageTypeDefOf.RejectInput, false);
                            return;
                        }

                        comp.DebugSetCurrentProject(capturedProject);
                        Messages.Message(
                            "Cinder_Debug_Resolution_TargetSet".Translate(capturedProject.LabelCap, capturedProject.defName),
                            MessageTypeDefOf.TaskCompletion, false);
                    }
                });
            }

            node.options.Add(new DiaOption("Cinder_Debug_Resolution_BackToCategories".Translate().ToString())
            {
                resolveTree = true,
                action = delegate { OpenTabPicker(comp); }
            });
            node.options.Add(new DiaOption("Cinder_Debug_Resolution_Cancel".Translate().ToString()) { resolveTree = true });
            Find.WindowStack.Add(new Dialog_NodeTree(node,
                title: "Cinder_Debug_Resolution_PickerTitle".Translate().ToString()));
        }
    }
}
