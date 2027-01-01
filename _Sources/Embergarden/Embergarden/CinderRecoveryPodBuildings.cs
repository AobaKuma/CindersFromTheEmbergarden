using System.Collections.Generic;
using RimWorld;
using UnityEngine;
using Verse;
using Verse.Sound;

namespace Embergarden
{
    public class CompProperties_CinderEmergenceSound : CompProperties
    {
        public int ticks = 120;

        public CompProperties_CinderEmergenceSound()
        {
            compClass = typeof(CompCinderEmergenceSound);
        }
    }

    public class CompCinderEmergenceSound : ThingComp
    {
        private Sustainer drillSustainer;
        private int endTick;

        public CompProperties_CinderEmergenceSound Props =>
            (CompProperties_CinderEmergenceSound)props;

        public override void PostSpawnSetup(bool respawningAfterLoad)
        {
            base.PostSpawnSetup(respawningAfterLoad);
            if (respawningAfterLoad || parent == null || !parent.Spawned)
            {
                return;
            }

#if RW_1_7
            SoundDef sound = Cider_DefOf.Cinder_AssaultDrill_BoreLoop ?? SoundDef.Named("Interact_Drill");
#else
            SoundDef sound = SoundDef.Named("Interact_Drill");
#endif
            if (sound != null && sound.sustain)
            {
                drillSustainer = sound.TrySpawnSustainer(
                    SoundInfo.InMap(parent, MaintenanceType.PerTick));
                endTick = GenTicks.TicksGame + Mathf.Max(1, Props.ticks);
            }
        }

        public override void CompTick()
        {
            base.CompTick();
            if (drillSustainer == null)
            {
                return;
            }

            if (GenTicks.TicksGame >= endTick)
            {
                drillSustainer.End();
                drillSustainer = null;
            }
            else
            {
                drillSustainer.Maintain();
            }
        }

        public override void PostDeSpawn(Map map, DestroyMode mode = DestroyMode.Vanish)
        {
            base.PostDeSpawn(map, mode);
            drillSustainer?.End();
            drillSustainer = null;
        }
    }

    public class CompProperties_CinderPodRemains : CompProperties
    {
        public CompProperties_CinderPodRemains()
        {
            compClass = typeof(CompCinderPodRemains);
        }
    }

    public class CompCinderPodRemains : ThingComp
    {
        public override void PostDeSpawn(Map map, DestroyMode mode = DestroyMode.Vanish)
        {
            base.PostDeSpawn(map, mode);
            if (map != null && parent != null && mode != DestroyMode.WillReplace)
            {
                CinderRecoveryUtility.SpawnPodRemains(parent.Position, map);
            }
        }
    }

    public enum CinderPodStage
    {
        Normal,
        Emerging,
        RetractNormal,
        RetractDrill,
        Dust
    }

    public abstract class Building_CinderRecoveryPodBase : Building
    {
        private const int EmergingTicks = 180;
        private const int RetractNormalTicks = 120;
        private const int RetractDrillTicks = 180;
        private const int DustTicks = 180;

        private CinderPodStage stage = CinderPodStage.Normal;
        private int stageTicks;
        private Effecter stageEffecter;
        private Graphic drillGraphic;

        public bool IsNormal => stage == CinderPodStage.Normal;

        public bool IsRetracting =>
            stage == CinderPodStage.RetractNormal ||
            stage == CinderPodStage.RetractDrill ||
            stage == CinderPodStage.Dust;

        public override Graphic Graphic
        {
            get
            {
                if (stage == CinderPodStage.Emerging ||
                    stage == CinderPodStage.RetractDrill)
                {
                    if (drillGraphic == null && def?.graphicData != null)
                    {
                        drillGraphic = GraphicDatabase.Get<Graphic_Single>(
                            "Things/Building/AssaultRecoveryPod_Drill",
                            ShaderDatabase.Cutout,
                            def.graphicData.drawSize,
                            Color.white);
                    }

                    if (drillGraphic != null)
                    {
                        return drillGraphic;
                    }
                }

                return base.Graphic;
            }
        }

        public override void SpawnSetup(Map map, bool respawningAfterLoad)
        {
            base.SpawnSetup(map, respawningAfterLoad);
            if (!respawningAfterLoad)
            {
                return;
            }

            switch (stage)
            {
                case CinderPodStage.Emerging:
                case CinderPodStage.RetractDrill:
                    StartDrillEffect();
                    break;
                case CinderPodStage.RetractNormal:
                    StartRetractPrepEffect(playEngageSound: false);
                    break;
                case CinderPodStage.Dust:
                    StartDustEffect(playSubmergeSound: false);
                    break;
            }
        }

        public void BeginEmergingFromGround()
        {
            if (stage != CinderPodStage.Normal)
            {
                return;
            }

            stage = CinderPodStage.Emerging;
            stageTicks = EmergingTicks;
            StartDrillEffect();
        }

        public void BeginRetracting()
        {
            if (stage != CinderPodStage.Normal)
            {
                return;
            }

            stage = CinderPodStage.RetractNormal;
            stageTicks = RetractNormalTicks;
            if (Find.Selector.IsSelected(this))
            {
                Find.Selector.Deselect(this);
            }

            StartRetractPrepEffect(playEngageSound: true);
        }

#if RW_1_7
        public override void DeSpawn(DestroyMode mode = DestroyMode.Vanish)
        {
            CleanupStageEffect();
            base.DeSpawn(mode);
        }
#endif

        protected override void DrawAt(Vector3 drawLoc, bool flip = false)
        {
            if (stage == CinderPodStage.Dust)
            {
                return;
            }

            base.DrawAt(drawLoc, flip);
        }

        protected override void Tick()
        {
            base.Tick();
            if (!Spawned || stage == CinderPodStage.Normal)
            {
                return;
            }

            stageEffecter?.EffectTick(this, this);

            switch (stage)
            {
                case CinderPodStage.Emerging:
                    if (--stageTicks <= 0)
                    {
                        CleanupStageEffect();
#if RW_1_7
                        PlaySpindownSound();
#endif
                        stage = CinderPodStage.Normal;
                    }
                    break;
                case CinderPodStage.RetractNormal:
                    if (--stageTicks <= 0)
                    {
                        stage = CinderPodStage.RetractDrill;
                        stageTicks = RetractDrillTicks;
#if RW_1_7
                        StartDrillEffect();
#endif
                    }
                    break;
                case CinderPodStage.RetractDrill:
                    if (--stageTicks <= 0)
                    {
                        stage = CinderPodStage.Dust;
                        stageTicks = DustTicks;
                        CleanupStageEffect();
                        CinderRecoveryUtility.SpawnPodRemains(Position, Map);
                        StartDustEffect(playSubmergeSound: true);
                    }
                    break;
                case CinderPodStage.Dust:
                    if (--stageTicks <= 0)
                    {
                        CleanupStageEffect();
                        OnRetractionComplete();
                        if (Spawned)
                        {
                            Destroy();
                        }
                    }
                    break;
            }
        }

        protected virtual void OnRetractionComplete()
        {
        }

        private void StartDrillEffect()
        {
#if RW_1_7
            StartStageEffect(Cider_DefOf.Cinder_AssaultDrill_Boring ?? EffecterDefOf.Drill);
#else
            StartStageEffect(EffecterDefOf.Drill);
#endif
        }

        private void StartRetractPrepEffect(bool playEngageSound)
        {
#if RW_1_7
            StartStageEffect(Cider_DefOf.Cinder_AssaultDrill_RetractPrepEffecter ?? EffecterDefOf.Drill);
            if (playEngageSound && Spawned && Map != null)
            {
                Cider_DefOf.Cinder_AssaultDrill_HydraulicEngage?.PlayOneShot(new TargetInfo(Position, Map));
            }
#else
            StartDrillEffect();
#endif
        }

        private void StartDustEffect(bool playSubmergeSound)
        {
#if RW_1_7
            EffecterDef dustDef = playSubmergeSound
                ? Cider_DefOf.Cinder_AssaultDrill_SubmergeDust ?? Cider_DefOf.Cinder_DeepDrillDust
                : Cider_DefOf.Cinder_DeepDrillDust ?? DefDatabase<EffecterDef>.GetNamedSilentFail("Cinder_DeepDrillDust");
#else
            EffecterDef dustDef = DefDatabase<EffecterDef>.GetNamedSilentFail("Cinder_DeepDrillDust");
#endif
            StartStageEffect(dustDef);
        }

#if RW_1_7
        private void PlaySpindownSound()
        {
            if (Spawned && Map != null)
            {
                Cider_DefOf.Cinder_AssaultDrill_Spindown?.PlayOneShot(new TargetInfo(Position, Map));
            }
        }
#endif

        private void StartStageEffect(EffecterDef effectDef)
        {
            CleanupStageEffect();
            if (Spawned)
            {
                stageEffecter = effectDef?.Spawn(this, Map);
            }
        }

        private void CleanupStageEffect()
        {
            stageEffecter?.Cleanup();
            stageEffecter = null;
        }

        public override void ExposeData()
        {
            base.ExposeData();
            Scribe_Values.Look(ref stage, "recoveryPodStage", CinderPodStage.Normal);
            Scribe_Values.Look(ref stageTicks, "recoveryPodStageTicks", 0);
        }
    }
    public class Building_AssaultRecoveryPod : Building_CinderRecoveryPodBase
    {
        private int pendingPaymentSilver = -1;
        private CompTransporter Transporter => GetComp<CompTransporter>();

        internal void SetPendingPayment(int totalSilver)
        {
            pendingPaymentSilver = totalSilver;
        }

        protected override void OnRetractionComplete()
        {
            base.OnRetractionComplete();
            if (pendingPaymentSilver < 0)
            {
                return;
            }

            int total = pendingPaymentSilver;
            pendingPaymentSilver = -1;
            Faction lantern = CinderRecoveryUtility.GetLanternFaction();
            if (lantern != null)
            {
                CinderRecoveryUtility.OpenPaymentLetter(total, lantern);
            }
        }

        public override void ExposeData()
        {
            base.ExposeData();
            Scribe_Values.Look(ref pendingPaymentSilver, "pendingPaymentSilver", defaultValue: -1);
        }

        public override IEnumerable<Gizmo> GetGizmos()
        {
            if (!IsNormal)
            {
                yield break;
            }

            foreach (Gizmo gizmo in base.GetGizmos())
            {
                yield return gizmo;
            }

            CompTransporter transporter = Transporter;
            if (transporter == null)
            {
                yield break;
            }

            Command_Action autoLoad = new Command_Action
            {
                defaultLabel = "Cinder_Recovery_AutoLoad".Translate().ToString(),
                defaultDesc = "Cinder_Recovery_AutoLoadDesc".Translate().ToString(),
                icon = ContentFinder<Texture2D>.Get("UI/Commands/LoadTransporter"),
                action = AutoLoadComaPawns
            };
            yield return autoLoad;

            Command_Action launch = new Command_Action
            {
                defaultLabel = "Cinder_Recovery_Launch".Translate().ToString(),
                defaultDesc = "Cinder_Recovery_LaunchDesc".Translate().ToString(),
                icon = ContentFinder<Texture2D>.Get("UI/Commands/LaunchShip"),
                action = LaunchAssaultPod
            };
            if (transporter.innerContainer.Count == 0)
            {
                launch.Disable("Cinder_Recovery_LaunchEmpty".Translate().ToString());
            }

            yield return launch;
        }

        private void AutoLoadComaPawns()
        {
            CompTransporter transporter = Transporter;
            Map map = Map;
            if (transporter == null || map == null || !IsNormal)
            {
                return;
            }

            float plannedMass = GetPlannedMass(transporter);
            int added = 0;
            List<Pawn> pawns = new List<Pawn>(map.mapPawns.AllPawnsSpawned);
            for (int i = 0; i < pawns.Count; i++)
            {
                Pawn pawn = pawns[i];
                if (!CinderRecoveryUtility.IsRecoverableComaPawn(pawn) ||
                    IsAlreadyScheduledForLoading(transporter, pawn))
                {
                    continue;
                }

                float pawnMass = pawn.GetStatValue(StatDefOf.Mass);
                if (plannedMass + pawnMass > transporter.MassCapacity)
                {
                    continue;
                }

                TransferableOneWay transferable = new TransferableOneWay();
                transferable.things.Add(pawn);
                transporter.AddToTheToLoadList(transferable, 1);
                plannedMass += pawnMass;
                added++;
            }

            if (added <= 0)
            {
                Messages.Message("Cinder_Recovery_AutoLoadNone".Translate().ToString(),
                    MessageTypeDefOf.RejectInput, false);
                return;
            }

            if (!transporter.LoadingInProgressOrReadyToLaunch)
            {
                TransporterUtility.InitiateLoading(new List<CompTransporter> { transporter });
            }

            Messages.Message("Cinder_Recovery_AutoLoadStarted".Translate(added).ToString(),
                MessageTypeDefOf.TaskCompletion, false);
        }

        private static bool IsAlreadyScheduledForLoading(CompTransporter transporter, Pawn pawn)
        {
            if (transporter.leftToLoad == null)
            {
                return false;
            }

            for (int i = 0; i < transporter.leftToLoad.Count; i++)
            {
                TransferableOneWay transferable = transporter.leftToLoad[i];
                if (transferable.CountToTransfer > 0 && transferable.things.Contains(pawn))
                {
                    return true;
                }
            }

            return false;
        }

        private static float GetPlannedMass(CompTransporter transporter)
        {
            float mass = transporter.MassUsage;
            if (transporter.leftToLoad == null)
            {
                return mass;
            }

            for (int i = 0; i < transporter.leftToLoad.Count; i++)
            {
                TransferableOneWay transferable = transporter.leftToLoad[i];
                if (transferable.CountToTransfer > 0 && transferable.AnyThing != null)
                {
                    mass += transferable.AnyThing.GetStatValue(StatDefOf.Mass) *
                            transferable.CountToTransfer;
                }
            }

            return mass;
        }

        private void LaunchAssaultPod()
        {
            CompTransporter transporter = Transporter;
            if (!IsNormal)
            {
                return;
            }

            if (transporter == null || transporter.innerContainer.Count == 0)
            {
                Messages.Message("Cinder_Recovery_LaunchEmpty".Translate().ToString(),
                    MessageTypeDefOf.RejectInput, false);
                return;
            }

            CinderRecoveryUtility.CompletePlayerPod(this, transporter);
        }
    }

    public class Building_CinderOneTimeRecoveryPod : Building_CinderRecoveryPodBase, IThingHolder
    {
        private ThingOwner<Thing> contents;
        private int ticksUntilDrop = 120;
        private int ticksUntilRetract;

        public Building_CinderOneTimeRecoveryPod()
        {
            contents = new ThingOwner<Thing>(this, LookMode.Deep, removeContentsIfDestroyed: false);
        }

        internal void SetInitialDropDelay(int delay)
        {
            ticksUntilDrop = Mathf.Max(0, delay);
        }

        internal void SetRetractDelay(int delay)
        {
            ticksUntilRetract = Mathf.Max(0, delay);
        }

        public void AddContent(Thing thing)
        {
            if (thing == null)
            {
                return;
            }

            contents.TryAddOrTransfer(thing);
        }

        public ThingOwner GetDirectlyHeldThings()
        {
            return contents;
        }

        public void GetChildHolders(List<IThingHolder> outChildren)
        {
            ThingOwnerUtility.AppendThingHoldersFromThings(outChildren, contents);
        }

        protected override void Tick()
        {
            base.Tick();
            if (!Spawned || !IsNormal)
            {
                return;
            }

            if (ticksUntilDrop > 0)
            {
                ticksUntilDrop--;
                return;
            }

            if (contents != null && contents.Count > 0)
            {
                contents.TryDropAll(InteractionCell, Map, ThingPlaceMode.Near);
            }

            if (ticksUntilRetract > 0)
            {
                ticksUntilRetract--;
                return;
            }

            BeginRetracting();
        }

        public override void ExposeData()
        {
            base.ExposeData();
            Scribe_Deep.Look(ref contents, "contents", this);
            Scribe_Values.Look(ref ticksUntilDrop, "ticksUntilDrop", 120);
            Scribe_Values.Look(ref ticksUntilRetract, "ticksUntilRetract", 0);
        }
    }

    public class Building_CinderAshRecoveryPod : Building_CinderRecoveryPodBase, IThingHolder
    {
        private ThingOwner<Thing> contents;
        private bool recoveryHandled;
        private bool recoverySucceeded;
        private int ticksUntilDestroy = 120;

        public Building_CinderAshRecoveryPod()
        {
            contents = new ThingOwner<Thing>(this, LookMode.Deep, removeContentsIfDestroyed: false);
        }

        public void AddContent(Thing thing)
        {
            if (thing != null)
            {
                contents.TryAddOrTransfer(thing);
            }
        }

        public ThingOwner GetDirectlyHeldThings()
        {
            return contents;
        }

        public void GetChildHolders(List<IThingHolder> outChildren)
        {
            ThingOwnerUtility.AppendThingHoldersFromThings(outChildren, contents);
        }

        public override void SpawnSetup(Map map, bool respawningAfterLoad)
        {
            base.SpawnSetup(map, respawningAfterLoad);
            if (!respawningAfterLoad)
            {
                ticksUntilDestroy = 120;
            }
        }

        protected override void Tick()
        {
            base.Tick();
            if (!Spawned || !IsNormal)
            {
                return;
            }

            if (!recoveryHandled)
            {
                recoveryHandled = true;
                RecoverTarget();
            }

            if (ticksUntilDestroy-- <= 0)
            {
                BeginRetracting();
            }
        }

        private void RecoverTarget()
        {
            Faction lantern = CinderRecoveryUtility.GetLanternFaction();
            bool recovered = false;
            if (contents != null && contents.Count > 0 &&
                contents[0] is Pawn pawn &&
                CinderRecoveryUtility.IsRecoverableComaPawn(pawn, requireSpawned: false) &&
                lantern != null)
            {
                contents.Remove(pawn);
                CinderRecoveryUtility.DeliverPawnToLantern(pawn, lantern);
                recovered = true;
            }

            recoverySucceeded = recovered;
        }

        protected override void OnRetractionComplete()
        {
            base.OnRetractionComplete();
            Current.Game?.GetComponent<GameComponent_CinderRecoveryService>()
                ?.NotifyAshRecoveryFinished(recoverySucceeded);
        }

        public override void ExposeData()
        {
            base.ExposeData();
            Scribe_Deep.Look(ref contents, "contents", this);
            Scribe_Values.Look(ref recoveryHandled, "recoveryHandled", defaultValue: false);
            Scribe_Values.Look(ref recoverySucceeded, "recoverySucceeded", defaultValue: false);
            Scribe_Values.Look(ref ticksUntilDestroy, "ticksUntilDestroy", 120);
        }
    }
    public abstract class CinderRecoveryGroundSpawnerBase : GroundSpawner
    {
#if RW_1_7
        private const string ApproachProgressParam = "Progress";
        private Sustainer approachSustainer;
        private int initialSpawnDelayTicks;

        protected override SoundDef SustainerSound => null;
#endif

        public override void SpawnSetup(Map map, bool respawningAfterLoad)
        {
            base.SpawnSetup(map, respawningAfterLoad);
#if RW_1_7
            if (!respawningAfterLoad || initialSpawnDelayTicks <= 0)
            {
                initialSpawnDelayTicks = Mathf.Max(1, TicksUntilSpawn);
            }

            LongEventHandler.ExecuteWhenFinished(StartApproachSustainer);
#endif
            if (!respawningAfterLoad)
            {
                CinderRecoveryUtility.SpawnPodRemains(Position, map);
            }
        }

#if RW_1_7
        public override void ExposeData()
        {
            base.ExposeData();
            Scribe_Values.Look(ref initialSpawnDelayTicks, "initialSpawnDelayTicks", 0);
        }

        protected override void Tick()
        {
            if (Spawned)
            {
                initialSpawnDelayTicks = Mathf.Max(initialSpawnDelayTicks, TicksUntilSpawn);
                UpdateApproachSustainer();
            }

            base.Tick();
        }

        public override void DeSpawn(DestroyMode mode = DestroyMode.Vanish)
        {
            EndApproachSustainer();
            base.DeSpawn(mode);
        }

        private void StartApproachSustainer()
        {
            if (!Spawned || Destroyed || Map == null || approachSustainer != null)
            {
                return;
            }

            SoundDef sound = Cider_DefOf.Cinder_AssaultDrill_Approach ?? SoundDefOf.Tunnel;
            SoundInfo info = SoundInfo.InMap(this, MaintenanceType.PerTick);
            float progress = GetApproachProgress();
            info.SetParameter(ApproachProgressParam, progress);
            approachSustainer = sound?.TrySpawnSustainer(info);
            if (approachSustainer != null)
            {
                approachSustainer.externalParams[ApproachProgressParam] = progress;
            }
        }

        private void UpdateApproachSustainer()
        {
            if (approachSustainer == null || approachSustainer.Ended)
            {
                return;
            }

            if (secondarySpawnTick <= Find.TickManager.TicksGame)
            {
                approachSustainer.externalParams[ApproachProgressParam] = 1f;
                EndApproachSustainer();
                return;
            }

            approachSustainer.externalParams[ApproachProgressParam] = GetApproachProgress();
            approachSustainer.Maintain();
        }

        private float GetApproachProgress() =>
            Mathf.Clamp01(1f - (float)TicksUntilSpawn / Mathf.Max(1, initialSpawnDelayTicks));

        private void EndApproachSustainer()
        {
            if (approachSustainer is { Ended: false })
            {
                approachSustainer.End();
            }
            approachSustainer = null;
        }
#endif
    }

    public class CinderRecoveryPodSpawner : CinderRecoveryGroundSpawnerBase
    {
        private static readonly IntRange SpawnDelay = new IntRange(120, 120);

        protected override IntRange ResultSpawnDelay => SpawnDelay;

        protected override void Spawn(Map map, IntVec3 loc)
        {
            ThingDef podDef = DefDatabase<ThingDef>.GetNamedSilentFail("Cinder_AssaultRecoveryPod");
            if (podDef == null)
            {
                return;
            }

            IntVec3 podCell = CinderRecoveryUtility.FindFreePodCell(loc, map);
            Thing pod = GenSpawn.Spawn(ThingMaker.MakeThing(podDef), podCell, map, Rot4.North,
                WipeMode.Vanish);
            if (pod != null)
            {
                pod.SetFaction(Faction.OfPlayer);
                if (pod is Building_AssaultRecoveryPod recoveryPod)
                {
                    recoveryPod.BeginEmergingFromGround();
                }
            }
        }
    }

    public class CinderOneTimePodSpawner : CinderRecoveryGroundSpawnerBase, IThingHolder
    {
        private ThingOwner<Thing> contents;
        public Faction podFaction;
        public int dropDelay = 120;
        public int arrivalDelayTicks = 120;
        public int retractDelay;

        public CinderOneTimePodSpawner()
        {
            contents = new ThingOwner<Thing>(this, LookMode.Deep, removeContentsIfDestroyed: false);
        }

        public void AddContent(Thing thing)
        {
            if (thing != null)
            {
                contents.TryAddOrTransfer(thing);
            }
        }

        public ThingOwner GetDirectlyHeldThings()
        {
            return contents;
        }

        public void GetChildHolders(List<IThingHolder> outChildren)
        {
            ThingOwnerUtility.AppendThingHoldersFromThings(outChildren, contents);
        }

        protected override IntRange ResultSpawnDelay =>
            new IntRange(arrivalDelayTicks, arrivalDelayTicks);

        public override void ExposeData()
        {
            base.ExposeData();
            Scribe_Deep.Look(ref contents, "contents", this);
            Scribe_References.Look(ref podFaction, "podFaction");
            Scribe_Values.Look(ref dropDelay, "dropDelay", 120);
            Scribe_Values.Look(ref arrivalDelayTicks, "arrivalDelayTicks", 120);
            Scribe_Values.Look(ref retractDelay, "retractDelay", 0);
        }

        protected override void Spawn(Map map, IntVec3 loc)
        {
            ThingDef podDef =
                DefDatabase<ThingDef>.GetNamedSilentFail("Cinder_OneTimeAssaultRecoveryPod");
            if (podDef == null || contents == null)
            {
                return;
            }

            Building_CinderOneTimeRecoveryPod pod =
                ThingMaker.MakeThing(podDef) as Building_CinderOneTimeRecoveryPod;
            if (pod == null)
            {
                return;
            }

            List<Thing> things = new List<Thing>();
            for (int i = 0; i < contents.Count; i++)
            {
                things.Add(contents[i]);
            }

            for (int i = 0; i < things.Count; i++)
            {
                Thing thing = things[i];
                if (contents.Remove(thing))
                {
                    pod.AddContent(thing);
                }
            }

            IntVec3 podCell = CinderRecoveryUtility.FindFreePodCell(loc, map);
            pod.SetInitialDropDelay(dropDelay);
            pod.SetRetractDelay(retractDelay);
            Thing spawned = GenSpawn.Spawn(pod, podCell, map, Rot4.North, WipeMode.Vanish);
            if (spawned != null)
            {
                spawned.SetFaction(podFaction ?? Faction.OfPlayer);
                if (spawned is Building_CinderOneTimeRecoveryPod oneTimePod)
                {
                    oneTimePod.BeginEmergingFromGround();
                }
            }
        }
    }

    public class CinderAshPodSpawner : CinderRecoveryGroundSpawnerBase
    {
        private static readonly IntRange SpawnDelay = new IntRange(120, 120);
        public Pawn targetPawn;

        protected override IntRange ResultSpawnDelay => SpawnDelay;

        public override void ExposeData()
        {
            base.ExposeData();
            Scribe_References.Look(ref targetPawn, "targetPawn");
        }

        protected override void Spawn(Map map, IntVec3 loc)
        {
            CinderRecoveryUtility.SpawnAshPodWithTarget(targetPawn, loc, map);
        }
    }
}





