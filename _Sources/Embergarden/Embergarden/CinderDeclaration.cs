using System;
using System.Collections.Generic;
using HarmonyLib;
using LudeonTK;
using RimWorld;
using UnityEngine;
using Verse;

namespace Embergarden
{
    public class GameComponent_CinderDeclaration : GameComponent
    {
        private const int DeclarationDelayTicks = 600;
        private int scheduledTick = -1;
        private bool declarationSent;
        private int declarationYear = -1;
        private int declarationQuadrum;
        private int declarationDay;
        private int resolutionSerial;
        private int resolutionYear;
        private bool awaitingFirstCradleRaid;
        private bool resolutionEventTriggered;
        private bool runtimeInitialized;
        private int nextResolutionCheckTick;

        public GameComponent_CinderDeclaration(Game game)
        {
        }

        public override void ExposeData()
        {
            base.ExposeData();
            Scribe_Values.Look(ref scheduledTick, "scheduledTick", -1);
            Scribe_Values.Look(ref declarationSent, "declarationSent", false);
            Scribe_Values.Look(ref declarationYear, "declarationYear", -1);
            Scribe_Values.Look(ref declarationQuadrum, "declarationQuadrum", 0);
            Scribe_Values.Look(ref declarationDay, "declarationDay", 1);
            Scribe_Values.Look(ref resolutionSerial, "resolutionSerial", 0);
            Scribe_Values.Look(ref resolutionYear, "resolutionYear", 0);
            Scribe_Values.Look(ref awaitingFirstCradleRaid, "awaitingFirstCradleRaid", false);
            Scribe_Values.Look(ref resolutionEventTriggered, "resolutionEventTriggered", false);
        }

        internal void ScheduleDeclaration()
        {
            if (declarationSent || scheduledTick >= 0)
            {
                return;
            }

            scheduledTick = GenTicks.TicksGame + DeclarationDelayTicks;
        }

        internal void ResetForTesting()
        {
            scheduledTick = -1;
            declarationSent = false;
        }

        internal void MarkFactionNamed()
        {
            if (declarationYear < 0)
            {
                Map map = Find.AnyPlayerHomeMap ?? Find.CurrentMap;
                CaptureDate(map, out declarationYear, out declarationQuadrum, out declarationDay);
            }

            if (!resolutionEventTriggered)
            {
                awaitingFirstCradleRaid = true;
            }
        }

        internal void NotifyCradleRaid()
        {
            if (!awaitingFirstCradleRaid || resolutionEventTriggered || Find.AnyPlayerHomeMap == null)
            {
                return;
            }

            awaitingFirstCradleRaid = false;
            TriggerResolutionDrop();
        }

        internal void DebugTriggerResolution()
        {
            resolutionEventTriggered = false;
            awaitingFirstCradleRaid = false;
            TriggerResolutionDrop();
        }

        public override void GameComponentTick()
        {
            if (!runtimeInitialized)
            {
                runtimeInitialized = true;
                InitializeRuntimeState();
            }

            if (!declarationSent && scheduledTick >= 0 && GenTicks.TicksGame >= scheduledTick)
            {
                declarationSent = true;
                scheduledTick = -1;
                SendDeclaration();
            }

            TickResolutionMonitor();
        }

        private void InitializeRuntimeState()
        {
            if (Faction.OfPlayer?.HasName != true)
            {
                return;
            }

            if (declarationYear < 0)
            {
                Map map = Find.AnyPlayerHomeMap ?? Find.CurrentMap;
                CaptureDate(map, out declarationYear, out declarationQuadrum, out declarationDay);
            }

            if (!resolutionEventTriggered)
            {
                awaitingFirstCradleRaid = true;
            }

            if (!declarationSent && scheduledTick < 0)
            {
                ScheduleDeclaration();
            }

            RefreshExistingDeclarationLetters();
        }

        private void RefreshExistingDeclarationLetters()
        {
            Faction faction = CinderCradleFactionUtility.GetFaction();
            if (faction == null)
            {
                return;
            }

            string name = faction.Name.CapitalizeFirst();
            foreach (Letter letter in Find.LetterStack.LettersListForReading)
            {
                if (letter?.def != Cider_DefOf.Cinder_CradleDeclaration ||
                    !(letter is ChoiceLetter choice))
                {
                    continue;
                }

                choice.title = CinderCradleFactionUtility.ReplaceQuotedCradleName(
                    choice.title, name);
                choice.Text = CinderCradleFactionUtility.ReplaceQuotedCradleName(
                    choice.Text.Resolve(), name);
            }
        }

        private void TickResolutionMonitor()
        {
            if (!resolutionEventTriggered || GenTicks.TicksGame < nextResolutionCheckTick)
            {
                return;
            }

            nextResolutionCheckTick = GenTicks.TicksGame + 600;
            if (!HasResolutionOnPlayerMaps())
            {
                TriggerResolutionDrop();
            }
        }

        internal string DeclarationDateText =>
            declarationYear < 0
                ? "Cinder_Declaration_DateUnknown".Translate().ToString()
                : "Cinder_Declaration_DateFormat"
                    .Translate(declarationYear, declarationQuadrum + 1, declarationDay)
                    .ToString();

        internal int ResolutionSerial => resolutionSerial;

        internal int ResolutionYear => resolutionYear;

        private void TriggerResolutionDrop()
        {
            Map map = Find.AnyPlayerHomeMap;
            if (map == null)
            {
                return;
            }

            IntVec3 cell = FindResolutionDropCell(map);
            if (!cell.IsValid)
            {
                resolutionEventTriggered = true;
                nextResolutionCheckTick = GenTicks.TicksGame + 600;
                return;
            }

            RemoveExistingResolutions();
            CaptureResolutionData(map);

            resolutionEventTriggered = true;
            if (SpawnResolutionSkyfaller(map, cell))
            {
                Find.LetterStack.ReceiveLetter(
                    "Cinder_Resolution_EventLabel".Translate().ToString(),
                    "Cinder_Resolution_EventText".Translate().ToString(),
                    LetterDefOf.NeutralEvent,
                    new LookTargets(cell, map));
            }

            nextResolutionCheckTick = GenTicks.TicksGame + 600;
        }

        private static void CaptureResolutionData(Map map, out int year, out int serial)
        {
            CaptureDate(map, out year, out _, out _);
            serial = Rand.RangeInclusive(1000, 9999);
        }

        private void CaptureResolutionData(Map map)
        {
            CaptureResolutionData(map, out resolutionYear, out resolutionSerial);
        }

        private static void CaptureDate(Map map, out int year, out int quadrum, out int day)
        {
            if (map == null)
            {
                year = 5500;
                quadrum = 0;
                day = 1;
                return;
            }

            long absTicks = GenTicks.TicksAbs;
            float longitude = Find.WorldGrid.LongLatOf(map.Tile).x;
            year = GenDate.Year(absTicks, longitude);
            quadrum = (int)GenDate.Quadrum(absTicks, longitude);
            day = GenDate.DayOfQuadrum(absTicks, longitude) + 1;
        }

        private static IntVec3 FindResolutionDropCell(Map map)
        {
            ThingDef skyfallerDef = Cider_DefOf.Cinder_ResolutionSkyfaller;
            ThingDef resolutionDef = Cider_DefOf.Cinder_Resolution;
            TerrainAffordanceDef affordance = resolutionDef.terrainAffordanceNeeded;

            Predicate<IntVec3> strictValidator = x =>
                IsResolutionDropCellValid(x, map, resolutionDef, affordance, avoidPlayerBuildings: true);
            Predicate<IntVec3> relaxedValidator = x =>
                IsResolutionDropCellValid(x, map, resolutionDef, affordance, avoidPlayerBuildings: false);

            if (CellFinderLoose.TryFindSkyfallerCell(
                    skyfallerDef,
                    map,
                    affordance,
                    out IntVec3 cell,
                    minDistToEdge: 10,
                    nearLoc: default(IntVec3),
                    nearLocMaxDist: -1,
                    allowRoofedCells: true,
                    allowCellsWithItems: false,
                    allowCellsWithBuildings: false,
                    colonyReachable: false,
                    avoidColonistsIfExplosive: true,
                    alwaysAvoidColonists: true,
                    extraValidator: strictValidator))
            {
                return cell;
            }

            if (CellFinderLoose.TryFindSkyfallerCell(
                    skyfallerDef,
                    map,
                    affordance,
                    out cell,
                    minDistToEdge: 10,
                    nearLoc: default(IntVec3),
                    nearLocMaxDist: -1,
                    allowRoofedCells: true,
                    allowCellsWithItems: true,
                    allowCellsWithBuildings: false,
                    colonyReachable: false,
                    avoidColonistsIfExplosive: true,
                    alwaysAvoidColonists: true,
                    extraValidator: strictValidator))
            {
                return cell;
            }

            if (CellFinderLoose.TryFindSkyfallerCell(
                    skyfallerDef,
                    map,
                    affordance,
                    out cell,
                    minDistToEdge: 10,
                    nearLoc: default(IntVec3),
                    nearLocMaxDist: -1,
                    allowRoofedCells: true,
                    allowCellsWithItems: true,
                    allowCellsWithBuildings: true,
                    colonyReachable: false,
                    avoidColonistsIfExplosive: true,
                    alwaysAvoidColonists: true,
                    extraValidator: strictValidator))
            {
                return cell;
            }

            if (CellFinderLoose.TryFindSkyfallerCell(
                    skyfallerDef,
                    map,
                    affordance,
                    out cell,
                    minDistToEdge: 10,
                    nearLoc: default(IntVec3),
                    nearLocMaxDist: -1,
                    allowRoofedCells: true,
                    allowCellsWithItems: true,
                    allowCellsWithBuildings: true,
                    colonyReachable: false,
                    avoidColonistsIfExplosive: true,
                    alwaysAvoidColonists: true,
                    extraValidator: relaxedValidator))
            {
                return cell;
            }

            if (CellFinderLoose.TryFindSkyfallerCell(
                    skyfallerDef,
                    map,
                    affordance,
                    out cell,
                    minDistToEdge: 10,
                    nearLoc: default(IntVec3),
                    nearLocMaxDist: -1,
                    allowRoofedCells: true,
                    allowCellsWithItems: true,
                    allowCellsWithBuildings: true,
                    colonyReachable: false,
                    avoidColonistsIfExplosive: false,
                    alwaysAvoidColonists: false,
                    extraValidator: null))
            {
                return cell;
            }

            return IntVec3.Invalid;
        }

        private static bool IsResolutionDropCellValid(
            IntVec3 x,
            Map map,
            ThingDef resolutionDef,
            TerrainAffordanceDef affordance,
            bool avoidPlayerBuildings)
        {
            if ((float)x.DistanceToEdge(map) < 20f + (float)map.Size.x * 0.1f)
            {
                return false;
            }

            CellRect landingRect = GenAdj.OccupiedRect(x, Rot4.North, resolutionDef.size);
            foreach (IntVec3 item in landingRect)
            {
                if (!item.InBounds(map) ||
                    !item.Standable(map) ||
                    !item.GetAffordances(map).Contains(affordance))
                {
                    return false;
                }
            }

            if (avoidPlayerBuildings)
            {
                int blastRadius = Mathf.CeilToInt(Cider_DefOf.Cinder_ResolutionSkyfaller.skyfaller.explosionRadius);
                if (blastRadius > 0)
                {
                    CellRect blastRect = landingRect.ExpandedBy(blastRadius);
                    foreach (Building building in map.listerBuildings.allBuildingsColonist)
                    {
                        if (building.OccupiedRect().Overlaps(blastRect))
                        {
                            return false;
                        }
                    }
                }
            }

            return true;
        }

        private static bool SpawnResolutionSkyfaller(Map map, IntVec3 cell)
        {
            if (!cell.IsValid)
            {
                return false;
            }

            Skyfaller skyfaller = (Skyfaller)ThingMaker.MakeThing(Cider_DefOf.Cinder_ResolutionSkyfaller);
            Building building = (Building)ThingMaker.MakeThing(Cider_DefOf.Cinder_Resolution);
            building.SetFaction(Faction.OfPlayer);
            building.Rotation = Rot4.North;
            skyfaller.Rotation = Rot4.North;
            skyfaller.innerContainer.TryAdd(building);
            GenSpawn.Spawn(skyfaller, cell, map);
            return true;
        }

        private static void RemoveExistingResolutions()
        {
            ThingDef resolutionDef = Cider_DefOf.Cinder_Resolution;
            ThingDef skyfallerDef = Cider_DefOf.Cinder_ResolutionSkyfaller;
            foreach (Map map in Find.Maps)
            {
                List<Thing> remove = new List<Thing>();
                foreach (Thing thing in map.listerThings.AllThings)
                {
                    if (thing.def == resolutionDef ||
                        thing.def == skyfallerDef ||
                        (thing is MinifiedThing minified && minified.InnerThing?.def == resolutionDef))
                    {
                        remove.Add(thing);
                    }
                }

                foreach (Thing thing in remove)
                {
                    thing.Destroy(DestroyMode.Vanish);
                }
            }
        }

        private static bool HasResolutionOnPlayerMaps()
        {
            ThingDef resolutionDef = Cider_DefOf.Cinder_Resolution;
            ThingDef skyfallerDef = Cider_DefOf.Cinder_ResolutionSkyfaller;
            foreach (Map map in Find.Maps)
            {
                if (!map.IsPlayerHome)
                {
                    continue;
                }

                foreach (Thing thing in map.listerThings.AllThings)
                {
                    if (thing.def == resolutionDef ||
                        thing.def == skyfallerDef ||
                        (thing is MinifiedThing minified && minified.InnerThing?.def == resolutionDef) ||
                        (thing is Blueprint_Install install && install.ThingToInstall?.def == resolutionDef) ||
                        (thing is Blueprint_Build build && build.BuildDef == resolutionDef))
                    {
                        return true;
                    }
                }

                foreach (Pawn pawn in map.mapPawns.AllPawnsSpawned)
                {
                    if (pawn?.carryTracker?.CarriedThing is MinifiedThing carried &&
                        carried.InnerThing?.def == resolutionDef)
                    {
                        return true;
                    }

                    if (pawn?.inventory?.innerContainer != null)
                    {
                        foreach (Thing item in pawn.inventory.innerContainer)
                        {
                            if (item is MinifiedThing inInventory &&
                                inInventory.InnerThing?.def == resolutionDef)
                            {
                                return true;
                            }
                        }
                    }
                }
            }

            return false;
        }

        private void SendDeclaration()
        {
            Faction player = Faction.OfPlayer;
            if (player == null)
            {
                return;
            }

            Map map = Find.AnyPlayerHomeMap ?? Find.CurrentMap;
            CaptureDate(map, out declarationYear, out declarationQuadrum, out declarationDay);
            int year = declarationYear;
            int serial = Rand.RangeInclusive(100, 999);
            string factionName = player.Name.Colorize(player.Color);
            Color cradleGold = new Color(0.90f, 0.76f, 0.42f, 1f);
            Faction cradleFaction = CinderCradleFactionUtility.GetFaction();
            string cradleName = CinderCradleFactionUtility.GetDisplayName();
            string quotedCradle = "“" + cradleName.Colorize(cradleGold) + "”";
            string text = "Cinder_Declaration_Body"
                .Translate(year, serial, quotedCradle, factionName)
                .ToString();
            string title = "Cinder_Declaration_Title".Translate(quotedCradle).ToString();

            Find.LetterStack.ReceiveLetter(
                title,
                text,
                Cider_DefOf.Cinder_CradleDeclaration,
                null,
                cradleFaction);
        }
    }

    public class ChoiceLetter_CinderDeclaration : ChoiceLetter
    {
        private static string ReplyText
        {
            get
            {
                bool hasComms = CommsConsoleUtility.PlayerHasPoweredCommsConsole();
                string medium = hasComms
                    ? "Cinder_Declaration_MediumFile".Translate().ToString()
                    : "Cinder_Declaration_MediumBroadcast".Translate().ToString();
                string afterword = hasComms
                    ? "Cinder_Declaration_AfterwordFile".Translate().ToString()
                    : "Cinder_Declaration_AfterwordBroadcast".Translate().ToString();
                return "Cinder_Declaration_Reply".Translate(medium, afterword).ToString();
            }
        }

        public override IEnumerable<DiaOption> Choices
        {
            get
            {
                DiaOption viewFaction = CinderCradleFactionUtility.MakeViewOption();
                if (viewFaction != null)
                {
                    yield return viewFaction;
                }

                yield return MakeReplyOption("Cinder_Declaration_ChoiceWhy".Translate().ToString());
                yield return MakeReplyOption("Cinder_Declaration_ChoiceWhat".Translate().ToString());
            }
        }

        private DiaOption MakeReplyOption(string label)
        {
            return new DiaOption(label)
            {
                resolveTree = true,
                action = delegate
                {
                    Find.LetterStack.RemoveLetter(this);
                    DiaNode node = new DiaNode(ReplyText);
                    DiaOption ready = new DiaOption("Cinder_Declaration_ChoiceReady".Translate().ToString());
                    ready.resolveTree = true;
                    node.options.Add(ready);
                    Find.WindowStack.Add(new Dialog_NodeTree(node));
                }
            };
        }
    }

    [HarmonyPatch(typeof(Faction), nameof(Faction.Name), MethodType.Setter)]
    internal static class Patch_Faction_Name_CinderDeclaration
    {
        private static void Postfix(Faction __instance)
        {
            if (__instance == null ||
                !__instance.IsPlayer ||
                !__instance.HasName ||
                Scribe.mode != LoadSaveMode.Inactive)
            {
                return;
            }

            var component = Current.Game?.GetComponent<GameComponent_CinderDeclaration>();
            component?.MarkFactionNamed();
            component?.ScheduleDeclaration();
        }
    }

    internal static class CinderDeclarationTestUtility
    {
        internal static void PrepareAndOpenNaming()
        {
            if (Current.Game == null)
            {
                Messages.Message("Cinder_DevTestNeedsGame".Translate(), MessageTypeDefOf.RejectInput, false);
                return;
            }

            var component = Current.Game.GetComponent<GameComponent_CinderDeclaration>();
            if (component == null)
            {
                component = new GameComponent_CinderDeclaration(Current.Game);
                Current.Game.components.Add(component);
            }

            component.ResetForTesting();
            Find.WindowStack.Add(new Dialog_NamePlayerFaction());
        }
    }

    internal static class DebugAction_CinderDeclarationTest
    {
        [DebugAction("General", "Cinder test: open faction naming", false, false, false, false, false, 0, false,
            actionType = DebugActionType.Action, allowedGameStates = AllowedGameStates.PlayingOnMap)]
        private static void OpenFactionNaming()
        {
            CinderDeclarationTestUtility.PrepareAndOpenNaming();
        }

        [DebugAction("General", "Cinder test: trigger Pale Gold Stele", false, false, false, false, false, 0, false,
            actionType = DebugActionType.Action, allowedGameStates = AllowedGameStates.PlayingOnMap)]
        private static void TriggerPaleGoldStele()
        {
            Current.Game?.GetComponent<GameComponent_CinderDeclaration>()?.DebugTriggerResolution();
        }
    }
}
