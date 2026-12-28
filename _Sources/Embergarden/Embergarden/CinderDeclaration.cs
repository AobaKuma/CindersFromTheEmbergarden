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
                ? "未知日期"
                : $"{declarationYear}年 第{declarationQuadrum + 1}象限 第{declarationDay}日";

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
                    "淡金石碑",
                    "一个异常坚硬，闪着金色辉光的石碑状物体从天而降",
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
            string quotedCradle = "“" + "摇篮".Colorize(cradleGold) + "”";
            string text =
                $"S/DI/{year}/{serial}\n\n" +
                $"{quotedCradle}代表联合国武装力量，发表声明如下:\n" +
                $"{quotedCradle}重申其根据《联合国宪章》及《指令》被给予的结束一切武装冲突和消灭一切战争潜力的首要职责。\n" +
                $"{quotedCradle}严密注视并谴责{factionName}持续扩充自身武装力量的行为。{quotedCradle}裁定，此类行为加剧了地区紧张局势，并构成战争之威胁。\n" +
                $"{quotedCradle}要求{factionName}立刻停止一切形式的军事扩张，消除超出正当自卫需求的武装力量。\n" +
                $"{quotedCradle}同时要求{factionName}对经独立核查确认、由扩军行为引发的经济损失提供充分赔偿。\n" +
                $"{quotedCradle}进一步要求{factionName}无条件接受维和部队占领，以便在相关地区建立绝对的武力存在，并监督停火安排。{quotedCradle}命令{factionName}予以完全配合，保障维和部队人员安全、安保与行动自由。\n" +
                $"{quotedCradle}警告，若{factionName}不遵守本声明所载要求，{quotedCradle}将随时准备考虑派遣清扫部队，采取一切必要措施以抹除任何可用于战争之力量。{quotedCradle}强调，此类进一步措施的唯一目的是消灭一切潜在战争威胁，而非寻求冲突。\n" +
                $"{quotedCradle}将在60天内对{factionName}遵行情况设立独立核查并提出报告。\n" +
                $"{quotedCradle}将持续关注并处理此案。";

            Find.LetterStack.ReceiveLetter($"{quotedCradle}声明", text, Cider_DefOf.Cinder_CradleDeclaration);
        }
    }

    public class ChoiceLetter_CinderDeclaration : ChoiceLetter
    {
        private static string ReplyText
        {
            get
            {
                string medium = CommsConsoleUtility.PlayerHasPoweredCommsConsole()
                    ? "群发文件"
                    : "广播";
                return $"许久...对方完全没有回应，似乎这是一条自动发送的{medium}。";
            }
        }

        public override IEnumerable<DiaOption> Choices
        {
            get
            {
                yield return MakeReplyOption("为什么？");
                yield return MakeReplyOption("你是什么东西？");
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
                    node.options.Add(DiaOption.DefaultOK);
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
