using System.Collections.Generic;
using System.Linq;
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

        private bool autoInvestigation;
        private int lastInvestigationDay = -1;
        private bool investigationActive;
        private ResearchProjectDef currentProject;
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
            Scribe_Values.Look(ref lastInvestigationDay, "lastInvestigationDay", -1);
            Scribe_Defs.Look(ref currentProject, "currentProject");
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

            int day = GenTicks.TicksGame / 60000;
            if (lastInvestigationDay == day || !CanInvestigateNow())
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
                lastInvestigationDay = day;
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
                return $"决议调查冷却中：{(cooldownUntilTick - now).ToStringTicksToPeriod()}";
            }

            if (currentProject == null)
            {
                return "自动调查：等待可用科技";
            }

            string prefix = autoInvestigation ? "自动调查：" : "决议调查：";
            return $"{prefix}{currentProject.LabelCap}（{currentProject.ProgressApparentString} / {currentProject.CostApparent:F0}）";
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
                new FloatMenuOption("优先调查决议", delegate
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
                lastInvestigationDay = GenTicks.TicksGame / 60000;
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
                if (project != null &&
                    !project.IsFinished &&
                    !project.IsHidden &&
                    project.baseCost > 0f &&
                    project.techLevel >= TechLevel.Industrial)
                {
                    return true;
                }
            }

            return false;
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
                defaultLabel = "自动开启调查",
                defaultDesc = "调查这个石碑，殖民者可以从这里面学到有用的科技",
                icon = ContentFinder<Texture2D>.Get("UI/Icon/Investigating stela", false),
                isActive = () => autoInvestigation,
                toggleAction = delegate
                {
                    autoInvestigation = !autoInvestigation;
                }
            };

            yield return new Command_Action
            {
                defaultLabel = "查看决议",
                defaultDesc = "查看决议",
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
            int day = GenTicks.TicksGame / 60000;
            if (day > lastInvestigationDay)
            {
                lastInvestigationDay = day;
            }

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
            List<ResearchProjectDef> candidates = new List<ResearchProjectDef>();
            foreach (ResearchProjectDef project in DefDatabase<ResearchProjectDef>.AllDefs)
            {
                if (project == null ||
                    project.IsFinished ||
                    project.IsHidden ||
                    project.baseCost <= 0f ||
                    project.techLevel < TechLevel.Industrial)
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
                project => TechLevelSelectionWeight(project.techLevel));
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
            DiaNode node = new DiaNode(CinderResolutionText.Build());
            node.options.Add(DiaOption.DefaultOK);
            Find.WindowStack.Add(new Dialog_NodeTree(node, title: "联合国武装力量决议"));
        }
    }

    internal static class CinderResolutionText
    {
        internal static string Build()
        {
            Faction player = Faction.OfPlayer;
            GameComponent_CinderDeclaration data =
                Current.Game?.GetComponent<GameComponent_CinderDeclaration>();

            string factionName = player?.Name ?? "殖民地";
            if (player != null)
            {
                factionName = factionName.Colorize(player.Color);
            }

            Color gold = new Color(0.90f, 0.76f, 0.42f, 1f);
            string cradle = "摇篮".Colorize(gold);
            string quotedCradle = "“" + cradle + "”";
            string date = data?.DeclarationDateText ?? "未知日期";
            int year = data?.ResolutionYear ?? 0;
            int serial = data?.ResolutionSerial ?? 0;

            return
                $"S/RES/{serial:0000}（{year}）\n\n" +
                $"{quotedCradle}，\n" +
                $"回顾其{date}声明，其中{cradle}严密注视并谴责{factionName}扩大武装力量的举动，要求{factionName}立即停止军事扩充、裁撤超出正当自卫需求的武装力量，提供充分赔偿并接受维和部队入驻，\n\n" +
                $"重申《联合国宪章》与《指令》赋予{quotedCradle}维护消灭一切战争潜力的首要职责，\n" +
                $"认定{factionName}持续无视{quotedCradle}上述要求，拒不停止军事扩充、拒不消除武装力量、拒不支付赔偿、拒不接受维和部队占领，其行为已构成战争威胁，\n" +
                $"认定{factionName}的不遵守行为表明，{quotedCradle}此前采取的和平手段已不足以实现上述要求，\n" +
                $"铭记《宪章》及《指令》授权{quotedCradle}采取一切必要之军事行动，以消灭一切战争潜力。\n\n" +
                "根据《联合国宪章》第七章采取行动:\n" +
                $"1.谴责{factionName}对{date}声明所载要求的一贯无视与拒不遵守；\n" +
                $"2.要求{factionName}立即、无条件停止一切军事扩充，立刻启动消除超出正当自卫需求的武装力量的进程；\n" +
                $"3.要求{factionName}立即根据{quotedCradle}裁定之经济损失，支付赔偿；\n" +
                $"4.要求{factionName}立刻无条件同意维和部队占领，保障维和部队人员安全、安保与行动自由；\n" +
                "5.授权武装力量编组为清扫部队，采取一切必要措施，强制落实上文第2段至第4段所载要求，并恢复该地区的和平与安全；\n" +
                "6.要求清扫部队在执行本决议过程中严格遵守人道主义法和人权法，并确保军事行动严格限于实现本决议目标；\n" +
                "7.决定继续处理此决议。";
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
}
