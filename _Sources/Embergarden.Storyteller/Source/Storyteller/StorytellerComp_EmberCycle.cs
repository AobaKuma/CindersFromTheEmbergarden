using System;
using System.Collections.Generic;
using RimWorld;
using Verse;

namespace Embergarden.Storytelling
{
    public sealed class StorytellerCompProperties_EmberCycle : StorytellerCompProperties
    {
        public List<IncidentDef> battleIncidents = new List<IncidentDef>();

        public StorytellerCompProperties_EmberCycle()
        {
            compClass = typeof(StorytellerComp_EmberCycle);
        }
    }

    public sealed class StorytellerComp_EmberCycle : StorytellerComp
    {
        private const int IntervalErrorKey = 0x434502;
        private StorytellerCompProperties_EmberCycle Props => (StorytellerCompProperties_EmberCycle)props;
        public IncidentDef LastFiredIncident { get; private set; }

        public override IEnumerable<FiringIncident> MakeIntervalIncidents(IIncidentTarget target)
        {
            try
            {
                EmberCycleGame.Current?.Advance(this);
            }
            catch (Exception ex)
            {
                Log.ErrorOnce($"[CinderStory] 叙事者间隔调度异常 {ex}", IntervalErrorKey);
            }
            yield break;
        }

        public bool TryFireThreat(Map map, bool requireFactionRaid, Faction excludedFaction,
            out Faction firedFaction)
        {
            firedFaction = null;
            LastFiredIncident = null;
            IncidentParms parms = GenerateParms(IncidentCategoryDefOf.ThreatBig, map);
            List<IncidentDef> candidates = FindCandidates(parms, requireFactionRaid);
            if (candidates.Count == 0)
            {
                RaidGenerationLog.Failure("no-candidates", $"没有可执行事件 点数 {parms.points:0.##}");
                return false;
            }
            if (!TrySelectRandomIncident(candidates, out IncidentDef incident, map)) return false;
            if (incident.Worker is IncidentWorker_RaidEnemy raid
                && !CradleRaidSelection.TryPrepare(raid, parms, excludedFaction))
            {
                RaidGenerationLog.Failure($"faction-{incident.defName}",
                    $"事件 {incident.defName} 没有合法袭击派系");
                return false;
            }
            bool success = Find.Storyteller.TryFire(new FiringIncident(incident, this, parms));
            if (success)
            {
                firedFaction = parms.faction;
                LastFiredIncident = incident;
                RaidGenerationLog.Success($"事件 {incident.defName} 派系 {parms.faction?.def?.defName ?? "无"}");
            }
            else
                RaidGenerationLog.Failure($"execute-{incident.defName}",
                    $"事件 {incident.defName} 通过预检但执行失败");
            return success;
        }

        public bool TryFireForcedMechOrCradle(Map map)
        {
            LastFiredIncident = null;
            List<Faction> choices = AvailableMechOrCradleFactions();
            if (choices.Count == 0)
            {
                RaidGenerationLog.Failure("forced-mech-cradle-none", "机械族与摇篮派系均不可用");
                return false;
            }
            choices.Shuffle();
            foreach (Faction faction in choices)
            {
                if (TryFireForcedFaction(map, faction)) return true;
            }
            return false;
        }

        private bool TryFireForcedFaction(Map map, Faction faction)
        {
            string name = faction.def?.defName ?? "未知";
            try
            {
                IncidentParms parms = GenerateParms(IncidentCategoryDefOf.ThreatBig, map);
                parms.faction = faction;
                parms.forced = true;
                if (!Find.Storyteller.TryFire(new FiringIncident(IncidentDefOf.RaidEnemy, this, parms)))
                    return false;
            }
            catch (Exception ex)
            {
                Log.Error($"[CinderStory] 派系 {name} 强制袭击异常 {ex}");
                RaidGenerationLog.Failure("forced-mech-cradle-exception", $"派系 {name} 强制袭击异常");
                return false;
            }
            LastFiredIncident = IncidentDefOf.RaidEnemy;
            RaidGenerationLog.Success($"机械族摇篮二选一 派系 {name}");
            return true;
        }

        private static List<Faction> AvailableMechOrCradleFactions()
        {
            List<Faction> choices = new List<Faction>();
            if (Current.Game?.World == null || Find.FactionManager == null) return choices;
            Faction mechanoid = Faction.OfMechanoids;
            if (IsAvailable(mechanoid)) choices.Add(mechanoid);
            FactionDef cradleDef = DefDatabase<FactionDef>
                .GetNamedSilentFail(CycleTuning.CradleFactionName);
            Faction cradle = cradleDef == null ? null
                : Find.FactionManager.FirstFactionOfDef(cradleDef);
            if (IsAvailable(cradle)) choices.Add(cradle);
            return choices;
        }

        private static bool IsAvailable(Faction faction)
        {
            if (faction == null) return false;
#if !RW15
            if (faction.deactivated) return false;
#endif
            Faction player = Faction.OfPlayer;
            return player == null || (faction != player && IsHostileToPlayer(faction, player));
        }

        private static bool IsHostileToPlayer(Faction faction, Faction player)
        {
            try
            {
                return faction.RelationWith(player, allowNull: true)?.kind == FactionRelationKind.Hostile;
            }
            catch (Exception ex)
            {
                Log.Error($"[CinderStory] 派系 {faction.def?.defName} 敌对关系检查异常 {ex}");
                RaidGenerationLog.Failure("forced-mech-cradle-relation", "无法读取候选派系的敌对关系");
                return false;
            }
        }

        private List<IncidentDef> FindCandidates(IncidentParms parms, bool requireFactionRaid)
        {
            List<IncidentDef> candidates = new List<IncidentDef>();
            if (Props.battleIncidents.NullOrEmpty())
            {
                RaidGenerationLog.Failure("empty-config", "战斗事件列表为空");
                return candidates;
            }
            foreach (IncidentDef incident in Props.battleIncidents)
            {
                if (incident == null) continue;
                if (CanUseIncident(incident, parms, requireFactionRaid)) candidates.Add(incident);
            }
            return candidates;
        }

        private static bool CanUseIncident(IncidentDef incident, IncidentParms parms, bool requireFactionRaid)
        {
            try
            {
                IncidentWorker worker = incident.Worker;
                if (requireFactionRaid && worker is not IncidentWorker_RaidEnemy)
                {
                    RaidGenerationLog.Failure($"non-raid-{incident.defName}",
                        $"双波跳过非敌对袭击事件 {incident.defName}");
                    return false;
                }
                if (worker.CanFireNow(parms)) return true;
                RaidGenerationLog.Failure($"can-fire-{incident.defName}",
                    $"原版 CanFireNow 拒绝 {incident.defName} 早期天数 {incident.earliestDay:0.##} "
                    + $"威胁点范围 {incident.minThreatPoints:0.##}-{incident.maxThreatPoints:0.##}");
            }
            catch (Exception ex)
            {
                Log.Error($"[CinderStory] 事件 {incident.defName} 预检异常 {ex}");
                RaidGenerationLog.Failure("can-fire-exception", $"事件 {incident.defName} 预检异常");
            }
            return false;
        }
    }
}
