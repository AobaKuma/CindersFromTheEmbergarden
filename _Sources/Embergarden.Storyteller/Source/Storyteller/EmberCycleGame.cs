using System;
using System.Collections.Generic;
using System.Linq;
using RimWorld;
using Verse;

namespace Embergarden.Storytelling
{
    public sealed class EmberCycleGame : GameComponent
    {
        public readonly CycleSchedule Schedule = new CycleSchedule();
        private BattleEncounter encounter;
        private int pendingDialog;
        private bool pendingMechOrCradle;
        private bool pastEncounterTimeout;
        private int lastProcessedTick = -1;
        private HashSet<int> battleDeaths = new HashSet<int>();
        private DialoguePlayback dialogue;

        public int BattleDeaths => battleDeaths.Count;
        public DialoguePlayback Dialogue => dialogue;

        public static EmberCycleGame Current => Verse.Current.Game?.GetComponent<EmberCycleGame>();
        public static bool Selected => Verse.Current.Game != null
            && Find.Storyteller?.def?.defName == CycleTuning.StorytellerName;
        public static bool IsCalm => Selected && Current != null && !Current.Schedule.Battle;
        private static bool AllowBigThreats => Find.Storyteller?.difficulty?.allowBigThreats == true;
        private const int UpdateErrorKey = 0x434501;

        public EmberCycleGame(Game game) { }

        public void EnsureInitialized()
        {
            if (Selected && !Schedule.Initialized && Find.TickManager != null && HasPlayerHome())
            {
                StartCalm(Find.TickManager.TicksGame, false);
                RaidGenerationLog.Info("初始化平静期");
            }
        }

        private static bool HasPlayerHome() => Verse.Current.Game != null && Find.Maps != null
            && Find.Maps.Any(m => m != null && m.IsPlayerHome);

        private static bool TrySelectHomeMap(out Map map)
        {
            map = null;
            return Verse.Current.Game != null && Find.Maps != null
                && Find.Maps.Where(m => m != null && m.IsPlayerHome).TryRandomElement(out map);
        }

        private static bool HasActiveHomeDanger() => Verse.Current.Game != null && Find.Maps != null
            && Find.Maps.Any(m => m != null && m.IsPlayerHome && m.dangerWatcher != null
                && m.dangerWatcher.DangerRating != StoryDanger.None);

        public void Advance(StorytellerComp_EmberCycle source)
        {
            if (!Selected)
            {
                RaidGenerationLog.Blocked("not-selected", "当前未选择余烬花园叙事者");
                return;
            }
            if (Find.TickManager == null) return;
            int now = Find.TickManager.TicksGame;
            if (lastProcessedTick == now) return;
            if (!HasPlayerHome())
            {
                RaidGenerationLog.Blocked("no-home", "没有玩家基地地图");
                return;
            }
            lastProcessedTick = now;
            if (!Schedule.Initialized) StartCalm(now, false);
            if (!CanAdvance()) return;
            if (HandleEncounter(now)) return;
            if (!pastEncounterTimeout && HasActiveHomeDanger())
            {
                RaidGenerationLog.Blocked("danger-active", "基地仍处于原版活动威胁状态");
                return;
            }
            if (Schedule.Battle) AdvanceBattle(source, now);
            else AdvanceCalm(source, now);
        }

        private bool CanAdvance()
        {
            if (pendingDialog != 0)
            {
                RaidGenerationLog.Blocked("dialog", "阶段对话尚未关闭");
                return false;
            }
            if (AllowBigThreats) return true;
            RaidGenerationLog.Blocked("big-threats-disabled", "当前难度禁止大型威胁");
            return false;
        }

        private bool HandleEncounter(int now, bool expiredCalm = false)
        {
            EnsureEncounterTimeout(now);
            if (encounter == null) return false;
            if (encounter.IsClear(now))
            {
                encounter = null;
                if (!HasActiveHomeDanger()) pastEncounterTimeout = false;
                if (Schedule.Battle) WaitAfterEncounter(now);
                return false;
            }
            if (!encounter.IsTimedOut(now))
            {
                if (expiredCalm)
                    RaidGenerationLog.Blocked("expired-encounter-active", "到期时仍有未清除威胁");
                else
                    RaidGenerationLog.Blocked("encounter-active", "上一批威胁尚未清除");
                return true;
            }
            encounter = null;
            pastEncounterTimeout = true;
            if (Schedule.Battle) Schedule.NextThreatTick = now;
            RaidGenerationLog.Info(Schedule.Battle
                ? "本波袭击超时 立即推进下一波" : "平静期威胁超时 恢复周期推进");
            return false;
        }

        private void WaitAfterEncounter(int now)
        {
            int interval = Rand.RangeInclusive(CycleTuning.BattleIntervalMinTicks,
                CycleTuning.BattleIntervalMaxTicks);
            Schedule.WaitAfterBattle(now, interval);
            RaidGenerationLog.Info($"上一批已清除 下一次检查Tick {Schedule.NextThreatTick}");
        }

        private void AdvanceCalm(StorytellerComp_EmberCycle source, int now)
        {
            if (now >= Schedule.CalmEndTick)
            {
                BeginBattle(now);
                return;
            }
            if (Schedule.CanSendCalmThreat(now)) FireBatch(source, 1, now);
        }

        private void AdvanceBattle(StorytellerComp_EmberCycle source, int now)
        {
            if (Schedule.WavesSent >= Schedule.WaveGoal)
            {
                RaidGenerationLog.Info($"战斗期波次完成 {Schedule.WavesSent}/{Schedule.WaveGoal}");
                StartCalm(now, true);
                return;
            }
            if (now < Schedule.NextThreatTick)
            {
                RaidGenerationLog.Blocked("interval", $"等待下一次检查Tick {Schedule.NextThreatTick}");
                return;
            }
            int count = pendingMechOrCradle ? 1
                : Schedule.BatchSize(Rand.Chance(CycleTuning.DoubleWaveChance));
            FireBatch(source, count, now);
        }

        private void FireBatch(StorytellerComp_EmberCycle source, int count, int now)
        {
            if (!TrySelectHomeMap(out Map map))
            {
                RaidGenerationLog.Blocked("no-home", "没有玩家基地地图");
                Schedule.RetryLater(now);
                return;
            }
            RaidGenerationLog.Info($"开始尝试生成 {count} 波 当前Tick {now} 已发送 {Schedule.WavesSent}/{Schedule.WaveGoal}");
            BattleEncounter candidate = new BattleEncounter(map, pastEncounterTimeout);
            BatchFireResult result = FireWaves(source, map, count);
            if (result.Fired)
            {
                candidate.SetTimeout(now, NextEncounterTimeout());
                if (result.MechClusterFired && Schedule.WavesSent < Schedule.WaveGoal)
                    pendingMechOrCradle = true;
                encounter = candidate;
            }
            Schedule.RetryLater(now);
            RaidGenerationLog.Info($"本批结束 已发送 {Schedule.WavesSent}/{Schedule.WaveGoal} 下次检查Tick {Schedule.NextThreatTick}");
        }

        private static int NextEncounterTimeout()
            => Rand.RangeInclusive(CycleTuning.EncounterTimeoutMinTicks,
                CycleTuning.EncounterTimeoutMaxTicks);

        private void EnsureEncounterTimeout(int now)
        {
            if (encounter != null && !encounter.HasTimeout)
                encounter.EnsureTimeout(now, NextEncounterTimeout());
        }

        private BatchFireResult FireWaves(StorytellerComp_EmberCycle source, Map map, int count)
        {
            if (pendingMechOrCradle)
            {
                BatchFireResult forced = FireForcedFactionWave(source, map);
                pendingMechOrCradle = false;
                if (forced.Fired) return forced;
                RaidGenerationLog.Failure("forced-mech-cradle-fallback",
                    "机械族/摇篮强制后续波次失败 回退常规战斗池");
            }
            return FireRegularWaves(source, map, count);
        }

        private BatchFireResult FireForcedFactionWave(StorytellerComp_EmberCycle source, Map map)
        {
            try
            {
                if (!source.TryFireForcedMechOrCradle(map)) return default;
            }
            catch (Exception ex)
            {
                Log.Error($"[CinderStory] 机械族/摇篮强制后续波次异常 {ex}");
                return default;
            }
            Schedule.RecordSuccess();
            return new BatchFireResult { Fired = true };
        }

        private BatchFireResult FireRegularWaves(StorytellerComp_EmberCycle source,
            Map map, int count)
        {
            BatchFireResult result = default;
            Faction previousFaction = null;
            for (int i = 0; i < count; i++)
            {
                try
                {
                    if (source.TryFireThreat(map, count == 2, previousFaction, out Faction firedFaction))
                    {
                        Schedule.RecordSuccess();
                        result.Fired = true;
                        result.MechClusterFired |= Schedule.Battle && source.LastFiredIncident != null
                            && source.LastFiredIncident == IncidentDefOf.MechCluster;
                        previousFaction = firedFaction;
                        continue;
                    }
                    RaidGenerationLog.Failure($"batch-{count}-wave-{i + 1}",
                        $"第 {i + 1} 波未执行 当前已发送 {Schedule.WavesSent}/{Schedule.WaveGoal}");
                }
                catch (Exception ex)
                {
                    Log.Error($"[CinderStory] 第 {i + 1} 波生成异常 {ex}");
                    RaidGenerationLog.Failure("batch-wave-exception", $"第 {i + 1} 波生成异常");
                }
                break;
            }
            return result;
        }

        private struct BatchFireResult
        {
            public bool Fired;
            public bool MechClusterFired;
        }

        private void StartCalm(int now, bool announce)
        {
            StorytellerSettings settings = CinderStorytellerMod.Settings ?? new StorytellerSettings();
            settings.Normalize();
            int days = Rand.RangeInclusive(settings.CalmMinDays, settings.CalmMaxDays);
            int duration = days * CycleTuning.TicksPerDay;
            int offset = Rand.Chance(CycleTuning.CalmThreatChance)
                ? (int)(duration * Rand.Range(CycleTuning.CalmThreatEarliest, CycleTuning.CalmThreatLatest)) : -1;
            int completedWaves = Schedule.WavesSent;
            Schedule.StartCalm(now, duration, offset);
            pendingMechOrCradle = false;
            pastEncounterTimeout = false;
            RaidGenerationLog.Reset();
            RaidGenerationLog.Info($"进入平静期 截止Tick {Schedule.CalmEndTick} 计划威胁Tick {Schedule.CalmThreatTick}");
            if (announce) Announce(false, completedWaves);
        }

        private void Announce(bool battle, int waves)
        {
            pendingDialog = battle ? 1 : 2;
            dialogue = DialoguePlayback.Create(battle, DialogueContext.Capture(this, waves));
            StorytellerPortraits.Refresh();
        }

        public void BeginBattle(int now)
        {
            if (!HasPlayerHome())
            {
                RaidGenerationLog.Blocked("begin-battle-no-home", "进入战斗期时没有玩家基地地图");
                return;
            }
            Schedule.StartBattle(now, Rand.RangeInclusive(CycleTuning.WaveMin, CycleTuning.WaveMax));
            pendingMechOrCradle = false;
            pastEncounterTimeout = pastEncounterTimeout && HasActiveHomeDanger();
            RaidGenerationLog.Reset();
            RaidGenerationLog.Info($"进入战斗期 目标波次 {Schedule.WaveGoal} 当前Tick {now}");
            battleDeaths.Clear();
            TryFireFirstWave(now);
            Announce(true, Schedule.WaveGoal);
        }

        private void TryFireFirstWave(int now)
        {
            try
            {
                if (AllowBigThreats && CycleSource() is StorytellerComp_EmberCycle source)
                    FireBatch(source, 1, now);
                else
                    RaidGenerationLog.Failure("begin-battle-source", "首波未尝试 叙事者组件或大型威胁开关不可用");
            }
            catch (Exception ex)
            {
                Schedule.RetryLater(now);
                Log.Error($"[CinderStory] 战斗期首波生成异常 {ex}");
                RaidGenerationLog.Failure("begin-battle-exception", "战斗期首波生成异常");
            }
        }

        private static StorytellerComp_EmberCycle CycleSource()
            => Find.Storyteller?.storytellerComps?.OfType<StorytellerComp_EmberCycle>().FirstOrDefault();

        public void ToggleCycle(int now)
        {
            if (!Selected) return;
            EnsureInitialized();
            encounter = null;
            if (Schedule.Battle)
            {
                StartCalm(now, true);
                return;
            }
            BeginBattle(now);
        }

        private void CheckExpiredCalm()
        {
            if (!Selected || Find.TickManager == null) return;
            EnsureInitialized();
            if (!Schedule.Initialized || Schedule.Battle || pendingDialog != 0) return;
            int now = Find.TickManager.TicksGame;
            if (now < Schedule.CalmEndTick) return;
            if (!HasPlayerHome())
            {
                RaidGenerationLog.Blocked("expired-no-home", "到期时没有玩家基地地图");
                return;
            }
            if (!CanEndCalm() || HandleEncounter(now, expiredCalm: true)) return;
            if (!pastEncounterTimeout && HasActiveHomeDanger())
            {
                RaidGenerationLog.Blocked("expired-danger-active", "到期时基地仍处于原版活动威胁状态");
                return;
            }
            BeginBattle(now);
        }

        private static bool CanEndCalm()
        {
            if (!DebugSettings.enableStoryteller)
            {
                RaidGenerationLog.Blocked("debug-storyteller-disabled", "叙事者调度被开发设置关闭");
                return false;
            }
            if (AllowBigThreats) return true;
            RaidGenerationLog.Blocked("expired-big-threats-disabled", "到期时当前难度禁止大型威胁");
            return false;
        }

        public override void GameComponentUpdate()
        {
            try
            {
                if (!Selected || Verse.Current.ProgramState != ProgramState.Playing) return;
                CheckExpiredCalm();
                ShowPendingDialog();
            }
            catch (Exception ex)
            {
                Log.ErrorOnce($"[CinderStory] 周期更新或阶段对话异常 {ex}", UpdateErrorKey);
            }
        }

        private void ShowPendingDialog()
        {
            if (pendingDialog == 0) return;
            if (Find.WindowStack == null || Find.WindowStack.IsOpen<Dialog_EmberPhase>()) return;
            if (dialogue == null)
                dialogue = DialoguePlayback.Create(pendingDialog == 1,
                    DialogueContext.Capture(this, Schedule.WaveGoal));
            Find.WindowStack.Add(new Dialog_EmberPhase(this, pendingDialog == 1));
        }

        public void AcknowledgeDialog(DialoguePlayback expected)
        {
            if (!ReferenceEquals(dialogue, expected)) return;
            pendingDialog = 0;
            dialogue = null;
        }

        public void RecordColonistDeath(Pawn pawn)
        {
            if (pawn != null && Selected && Schedule.Battle) battleDeaths.Add(pawn.thingIDNumber);
        }

        public override void LoadedGame()
        {
            RestoreEncounterTimeout();
            EnsureInitialized();
            StorytellerPortraits.Refresh();
        }

        public override void StartedNewGame() => LoadedGame();

        private void RestoreEncounterTimeout()
        {
            if (Verse.Current.Game != null && Find.TickManager != null)
                EnsureEncounterTimeout(Find.TickManager.TicksGame);
        }

        public override void ExposeData()
        {
            Scribe_Values.Look(ref Schedule.Initialized, "initialized");
            Scribe_Values.Look(ref Schedule.Battle, "battle");
            Scribe_Values.Look(ref Schedule.CalmEndTick, "calmEndTick");
            Scribe_Values.Look(ref Schedule.CalmThreatTick, "calmThreatTick", -1);
            Scribe_Values.Look(ref Schedule.CalmThreatSpent, "calmThreatSpent");
            Scribe_Values.Look(ref Schedule.WaveGoal, "waveGoal");
            Scribe_Values.Look(ref Schedule.WavesSent, "wavesSent");
            Scribe_Values.Look(ref Schedule.NextThreatTick, "nextThreatTick");
            Scribe_Values.Look(ref pendingDialog, "pendingDialog");
            Scribe_Values.Look(ref pendingMechOrCradle, "pendingMechOrCradle");
            Scribe_Values.Look(ref pastEncounterTimeout, "pastEncounterTimeout");
            Scribe_Deep.Look(ref encounter, "encounter");
            Scribe_Collections.Look(ref battleDeaths, "battleDeaths", LookMode.Value);
            Scribe_Deep.Look(ref dialogue, "dialogue");
            if (Scribe.mode != LoadSaveMode.PostLoadInit) return;
            battleDeaths ??= new HashSet<int>();
            if (dialogue != null) dialogue.Context ??= new DialogueContext();
            RestoreEncounterTimeout();
        }
    }
}
