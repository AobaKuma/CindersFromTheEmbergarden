using System;
using System.Collections.Generic;
using System.Linq;
using HarmonyLib;
using RimWorld;
using Verse;
using Verse.AI;

namespace Embergarden.Storytelling
{
    [StaticConstructorOnStartup]
    public static class StorytellerPatchEntry
    {
        static StorytellerPatchEntry()
        {
            ApplyAll(new Harmony("BreadMo.Cinders.Storyteller"));
        }

        public static int ApplyAll(Harmony harmony)
        {
            IEnumerable<Type> patchTypes = AccessTools.GetTypesFromAssembly(typeof(StorytellerPatchEntry).Assembly)
                .Where(type => Attribute.IsDefined(type, typeof(HarmonyPatch), false));
            return ApplyPatchTypes(harmony, patchTypes);
        }

        public static int ApplyPatchTypes(Harmony harmony, IEnumerable<Type> patchTypes)
        {
            int count = 0;
            foreach (Type type in patchTypes)
            {
                try
                {
                    var patched = harmony.CreateClassProcessor(type).Patch();
                    if (patched != null && patched.Count > 0) count++;
                }
                catch (Exception ex)
                {
                    Log.Error($"[CinderStory] 补丁 {type?.Name} 安装失败 已隔离跳过: {ex}");
                }
            }
            return count;
        }
    }

    // 原版私有判定无扩展入口
    [HarmonyPatch(typeof(MentalBreaker), "TestMoodMentalBreak")]
    public static class CalmMentalBreakPatch
    {
        private const int ErrorKey = 0x434503;

        public static void Postfix(Pawn ___pawn, ref bool __result)
        {
            if (!__result || ___pawn == null) return;
            try
            {
                if (___pawn.IsColonist && EmberCycleGame.IsCalm)
                    __result = Rand.Chance(CycleTuning.MentalBreakChanceFactor);
            }
            catch (Exception ex)
            {
                Log.ErrorOnce($"[CinderStory] 平静期精神崩溃判定异常 {ex}", ErrorKey);
            }
        }
    }

    // 原版绘制无阶段回调
    [HarmonyPatch(typeof(StorytellerUI), nameof(StorytellerUI.DrawStorytellerSelectionInterface))]
    public static class StorytellerPortraitPatch
    {
        private const int ErrorKey = 0x434504;

        public static void Prefix()
        {
            try
            {
                StorytellerPortraits.Refresh();
            }
            catch (Exception ex)
            {
                Log.ErrorOnce($"[CinderStory] 叙事者立绘刷新异常 {ex}", ErrorKey);
            }
        }
    }

    // 原版事件入口无筛选回调
    [HarmonyPatch(typeof(Storyteller), nameof(Storyteller.TryFire))]
    public static class EmberThreatBudgetPatch
    {
        private const int ErrorKey = 0x434505;

        public static bool Prefix(FiringIncident fi)
        {
            if (fi == null || fi.parms == null || fi.def == null) return true;
            try
            {
                if (!EmberCycleGame.Selected || fi.source is StorytellerComp_EmberCycle) return true;
                if (fi.source == null || fi.sourceQuestPart != null || fi.parms.quest != null || fi.parms.forced)
                    return true;
                return fi.def.category != IncidentCategoryDefOf.ThreatBig;
            }
            catch (Exception ex)
            {
                Log.ErrorOnce($"[CinderStory] 大型威胁筛选异常 {ex}", ErrorKey);
                return true;
            }
        }
    }

    // 原版死亡通知无模组事件
    [HarmonyPatch(typeof(Pawn), nameof(Pawn.Kill))]
    public static class EmberColonistDeathPatch
    {
        private const int PrefixErrorKey = 0x434506;
        private const int PostfixErrorKey = 0x434507;

        public static void Prefix(Pawn __instance, out bool __state)
        {
            __state = false;
            if (__instance == null) return;
            try
            {
                __state = !__instance.Dead && __instance.IsColonist;
            }
            catch (Exception ex)
            {
                Log.ErrorOnce($"[CinderStory] 殖民者死亡前检查异常 {ex}", PrefixErrorKey);
            }
        }

        public static void Postfix(Pawn __instance, bool __state)
        {
            if (!__state || __instance == null) return;
            try
            {
                if (__instance.Dead) EmberCycleGame.Current?.RecordColonistDeath(__instance);
            }
            catch (Exception ex)
            {
                Log.ErrorOnce($"[CinderStory] 殖民者死亡记录异常 {ex}", PostfixErrorKey);
            }
        }
    }

    // 原版切换无初始化事件
    [HarmonyPatch(typeof(Storyteller), nameof(Storyteller.Notify_DefChanged))]
    public static class EmberStorytellerChangedPatch
    {
        private const int ErrorKey = 0x434508;

        public static void Postfix()
        {
            try
            {
                EmberCycleGame.Current?.EnsureInitialized();
                StorytellerPortraits.Refresh();
            }
            catch (Exception ex)
            {
                Log.ErrorOnce($"[CinderStory] 切换叙事者同步异常 {ex}", ErrorKey);
            }
        }
    }
}
