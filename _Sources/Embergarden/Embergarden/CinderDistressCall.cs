using System;
using System.Collections.Generic;
using LudeonTK;
using RimWorld;
using RimWorld.Planet;
using UnityEngine;
using Verse;

namespace Embergarden
{
    public class GameComponent_CinderDistressCall : GameComponent
    {
        private const int MinIntervalTicks = 50 * 60000;
        private const int MaxIntervalTicks = 70 * 60000;
        private const int CommsCheckIntervalTicks = 600;

        private int nextEventTick = -1;

        public GameComponent_CinderDistressCall(Game game)
        {
        }

        public override void ExposeData()
        {
            base.ExposeData();
            Scribe_Values.Look(ref nextEventTick, "nextEventTick", -1);
        }

        public override void GameComponentTick()
        {
            if (nextEventTick < 0)
            {
                nextEventTick = GenTicks.TicksGame + Rand.RangeInclusive(MinIntervalTicks, MaxIntervalTicks);
                return;
            }

            if (GenTicks.TicksGame < nextEventTick || GenTicks.TicksGame % CommsCheckIntervalTicks != 0)
            {
                return;
            }

            if (!CommsConsoleUtility.PlayerHasPoweredCommsConsole())
            {
                return;
            }

            CinderDistressCallUtility.TryTrigger(requireComms: false);
            nextEventTick = GenTicks.TicksGame + Rand.RangeInclusive(MinIntervalTicks, MaxIntervalTicks);
        }
    }

    internal static class CinderDistressCallUtility
    {
        private const float NearbyFactionBaseWeight = 1f;
        private const float FarFactionBaseWeight = 20f;
        private const float PirateWeight = 5f;
        private const float FarDistanceThreshold = 20f;

        private static readonly string[] DistressTexts =
        {
            "求救，求救，这里是[据点名称]，我们正在遭到不明势力的攻击，对方有重装甲，火力很猛，请求……\n随着一声惨叫，通信被切断了，无线电里只剩下杂音。",
            "“这里是[据点名称]，我们正在与不明武装力量交战！”\n“确认后方清空！”\n“火箭弹命中！不行，没有效果——”\n随着一声爆炸，无线电信号消失了。",
            "“向任何这个频道上的人求救！这里是[据点名称]，我们遭到攻击！那里！冲上来了！快开火！不，不要……”\n随着一声惊恐的惨叫，通信被切断了。",
            "“这里是……[据点名称]……”通信者似乎非常虚弱，“我们遭到了攻击，所有抵抗……已经被击溃……都死了……请求……”\n一声濒死的呻吟后，无线电里没有声音了。",
            "“这里是[据点名称]，我们正在和不明敌对武装交战，对方装备了未知型号的重型机械体，请尽快——火箭弹，趴下！”\n一阵爆炸和无线电杂音后，通信静默了。",
            "“撤退！撤退！这里是[据点名称]，防线被突破了，敌人是……是装备了重装机械体的不明部队！我们需要……该死，啊……”\n一阵持续的惨叫声后，通信安静了。",
            "无线电里的说话者压低了声音:\n“哈……救命，救命！我在[据点名称]，我们被袭击了，他们火力很猛……抵抗的人都死了，快点……噫！我投降！别杀我……”\n无线电里传来一阵尖叫和……似乎是人被拖走的声音，随后归于寂静。",
            "“开火！继续开火！这里是[据点名称]的指挥官，我们与不明势力交火，目前正在依托工事坚守，需要火力支援，坐标是……”\n“长官！机枪对那个三条腿的没有用！炮弹被——”\n“那是……拦截吗……该死，看过来了！”\n无线电里传来一阵爆炸和惨叫后，安静了。"
        };

        internal static bool TryTrigger(bool requireComms = true)
        {
            if (requireComms && !CommsConsoleUtility.PlayerHasPoweredCommsConsole())
            {
                return false;
            }

            List<Settlement> candidates = FindCandidateBases();
            if (candidates.Count == 0)
            {
                return false;
            }

            List<PlanetTile> playerTiles = FindPlayerFactionTiles();
            HashSet<Faction> failedFactions = new HashSet<Faction>();

            while (true)
            {
                List<Settlement> available = new List<Settlement>();
                for (int i = 0; i < candidates.Count; i++)
                {
                    if (!failedFactions.Contains(candidates[i].Faction))
                    {
                        available.Add(candidates[i]);
                    }
                }

                if (available.Count == 0)
                {
                    return false;
                }

                Settlement baseToDestroy = available.RandomElementByWeight(
                    settlement => BaseSelectionWeight(settlement, playerTiles));
                Faction faction = baseToDestroy.Faction;
                string baseName = baseToDestroy.LabelCap.ToString();

                if (!TryCreateNewBase(
                        faction,
                        baseToDestroy.Tile.Layer,
                        playerTiles,
                        out Settlement newBase))
                {
                    failedFactions.Add(faction);
                    continue;
                }

                CinderAbandonedSettlement destroyed = TryDestroySettlement(baseToDestroy);
                if (destroyed == null)
                {
                    DestroyWorldObjectSafely(newBase);
                    failedFactions.Add(faction);
                    continue;
                }

                string text = DistressTexts[Rand.Range(0, DistressTexts.Length)]
                    .Replace("[据点名称]", baseName);
                Find.LetterStack.ReceiveLetter(
                    "绝望的求援",
                    text,
                    LetterDefOf.NegativeEvent,
                    new LookTargets(destroyed));
                return true;
            }
        }

        private static List<Settlement> FindCandidateBases()
        {
            List<Settlement> candidates = new List<Settlement>();
            List<Settlement> settlements = Find.WorldObjects.SettlementBases;
            for (int i = 0; i < settlements.Count; i++)
            {
                Settlement settlement = settlements[i];
                if (settlement == null ||
                    settlement.Destroyed ||
                    settlement.HasMap)
                {
                    continue;
                }

                Faction faction = settlement.Faction;
                if (faction == null ||
                    faction.IsPlayer ||
                    faction.Hidden ||
                    faction.temporary ||
                    faction.defeated ||
                    faction.def.techLevel < TechLevel.Spacer)
                {
                    continue;
                }

                candidates.Add(settlement);
            }

            return candidates;
        }

        private static List<PlanetTile> FindPlayerFactionTiles()
        {
            List<PlanetTile> tiles = new List<PlanetTile>();
            foreach (Settlement settlement in Find.WorldObjects.Settlements)
            {
                if (settlement.Faction == Faction.OfPlayer)
                {
                    tiles.Add(settlement.Tile);
                }
            }

            foreach (Caravan caravan in Find.WorldObjects.Caravans)
            {
                if (caravan.Faction == Faction.OfPlayer)
                {
                    tiles.Add(caravan.Tile);
                }
            }

            return tiles;
        }

        private static float BaseSelectionWeight(
            Settlement settlement,
            List<PlanetTile> playerTiles)
        {
            float weight = DistanceWeight(settlement.Tile, playerTiles);
            if (IsPirateFaction(settlement.Faction))
            {
                weight *= PirateWeight;
            }

            return weight;
        }

        private static bool IsPirateFaction(Faction faction)
        {
            if (faction?.def == null)
            {
                return false;
            }

            string defName = faction.def.defName ?? string.Empty;
            string label = faction.def.label ?? string.Empty;
            return defName.IndexOf("Pirate", StringComparison.OrdinalIgnoreCase) >= 0 ||
                   label.IndexOf("pirate", StringComparison.OrdinalIgnoreCase) >= 0;
        }

        private static float DistanceWeight(PlanetTile tile, List<PlanetTile> playerTiles)
        {
            return DistanceToPlayer(tile, playerTiles) > FarDistanceThreshold
                ? FarFactionBaseWeight
                : NearbyFactionBaseWeight;
        }

        private static float DistanceToPlayer(PlanetTile tile, List<PlanetTile> playerTiles)
        {
            if (playerTiles.Count == 0)
            {
                return 0f;
            }

            // ApproxDistanceInTiles indexes both tiles in the first tile's layer.
            // Player settlements/caravans may be on another planet layer, whose
            // tile IDs are much larger than the candidate layer's tile count.
            PlanetLayer layer = tile.Layer;
            if (layer == null || tile.tileId < 0 || tile.tileId >= layer.TilesCount)
            {
                return 0f;
            }

            float min = float.MaxValue;
            bool foundSameLayer = false;
            for (int i = 0; i < playerTiles.Count; i++)
            {
                PlanetTile playerTile = playerTiles[i];
                if (!playerTile.Valid ||
                    !ReferenceEquals(playerTile.Layer, layer) ||
                    playerTile.tileId < 0 ||
                    playerTile.tileId >= layer.TilesCount)
                {
                    continue;
                }

                foundSameLayer = true;
                float distance = Find.WorldGrid.ApproxDistanceInTiles(tile, playerTile);
                if (distance < min)
                {
                    min = distance;
                }
            }

            // No player presence on this layer: treat the destination as far
            // rather than comparing tile IDs across incompatible layers.
            return foundSameLayer ? min : float.PositiveInfinity;
        }

        private static bool TryCreateNewBase(
            Faction faction,
            PlanetLayer layer,
            List<PlanetTile> playerTiles,
            out Settlement settlement)
        {
            settlement = null;
            if (faction == null || layer?.Def?.SettlementWorldObjectDef == null)
            {
                return false;
            }

            List<PlanetTile> candidates = new List<PlanetTile>();
            for (int i = 0; i < layer.TilesCount; i++)
            {
                PlanetTile tile = layer[i].tile;
                if (TileFinder.IsValidTileForNewSettlement(tile))
                {
                    candidates.Add(tile);
                }
            }

            if (candidates.Count == 0)
            {
                return false;
            }

            PlanetTile newTile = candidates.RandomElementByWeight(
                tile => DistanceWeight(tile, playerTiles));

            try
            {
                WorldObject worldObject = WorldObjectMaker.MakeWorldObject(
                    layer.Def.SettlementWorldObjectDef);
                worldObject.Tile = newTile;
                worldObject.SetFaction(faction);
                if (worldObject is INameableWorldObject nameable)
                {
                    nameable.Name = SettlementNameGenerator.GenerateSettlementName(worldObject);
                }

                Find.WorldObjects.Add(worldObject);
                settlement = worldObject as Settlement;
                return settlement != null;
            }
            catch (Exception ex)
            {
                Log.Warning("Cinder distress call: failed to generate replacement base for "
                    + faction + ": " + ex);
                return false;
            }
        }

        private static CinderAbandonedSettlement TryDestroySettlement(Settlement settlement)
        {
            if (settlement == null ||
                settlement.Destroyed ||
                settlement.Faction == null ||
                settlement.HasMap)
            {
                return null;
            }

            PlanetTile tile = settlement.Tile;
            Faction faction = settlement.Faction;
            CinderAbandonedSettlement destroyed = null;

            try
            {
                destroyed = (CinderAbandonedSettlement)WorldObjectMaker.MakeWorldObject(
                    Cider_DefOf.Cinder_AbandonedDistressSettlement);
                destroyed.Tile = tile;
                destroyed.SetFaction(faction);
                Find.WorldObjects.Add(destroyed);

                settlement.Destroy();
                if (!settlement.Destroyed)
                {
                    DestroyWorldObjectSafely(destroyed);
                    return null;
                }

                return destroyed;
            }
            catch (Exception ex)
            {
                Log.Warning("Cinder distress call: failed to destroy base "
                    + settlement + ": " + ex);
                DestroyWorldObjectSafely(destroyed);
                return null;
            }
        }

        private static void DestroyWorldObjectSafely(WorldObject worldObject)
        {
            if (worldObject == null || worldObject.Destroyed)
            {
                return;
            }

            try
            {
                worldObject.Destroy();
            }
            catch (Exception ex)
            {
                Log.Warning("Cinder distress call: failed to remove world object "
                    + worldObject + ": " + ex);
            }
        }
    }

    internal static class DebugAction_CinderDistressCall
    {
        [DebugAction("General", "Cinder test: trigger desperate distress call", false, false, false, false, false, 0, false,
            actionType = DebugActionType.Action, allowedGameStates = AllowedGameStates.Playing)]
        private static void TriggerDistressCall()
        {
            CinderDistressCallUtility.TryTrigger(requireComms: false);
        }
    }
}
