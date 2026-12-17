using System;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using System.Reflection.Emit;
using HarmonyLib;
using RimWorld;
using Verse;

namespace Embergarden.Storytelling
{
    // 原版天数筛选无独立回调
    [HarmonyPatch]
    public static class CradleRaidTimingPatch
    {
        private const float NoRaidDelay = 0f;
        private static readonly FieldInfo EarliestRaidDaysField =
            AccessTools.Field(typeof(FactionDef), nameof(FactionDef.earliestRaidDays));
        private static readonly MethodInfo ResolveRaidDaysMethod =
            AccessTools.Method(typeof(CradleRaidTimingPatch), nameof(EarliestRaidDays));

        private static MethodBase TargetMethod()
        {
#if RW15
            var parameters = new[] { typeof(Faction), typeof(Map), typeof(bool) };
#else
            var parameters = new[] { typeof(Faction), typeof(IncidentParms), typeof(bool) };
#endif
            return AccessTools.Method(typeof(IncidentWorker_RaidEnemy),
                "FactionCanBeGroupSource", parameters);
        }

        private static bool Prepare()
        {
            if (TargetMethod() != null && EarliestRaidDaysField != null && ResolveRaidDaysMethod != null)
                return true;
            Log.Error("[CinderStory] 未找到派系袭击天数目标方法 跳过摇篮天数补丁");
            return false;
        }

        public static IEnumerable<CodeInstruction> Transpiler(IEnumerable<CodeInstruction> instructions)
        {
            List<CodeInstruction> original = instructions.ToList();
            if (EarliestRaidDaysField == null || ResolveRaidDaysMethod == null) return original;
            try
            {
                List<CodeInstruction> matches = original
                    .Where(instruction => instruction.LoadsField(EarliestRaidDaysField)).ToList();
                if (matches.Count != 1)
                {
                    Log.Error("[CinderStory] 未匹配派系袭击天数判定 保留原版行为");
                    return original;
                }
                var result = new List<CodeInstruction>(original);
                int index = original.IndexOf(matches[0]);
                result[index] = new CodeInstruction(matches[0])
                {
                    opcode = OpCodes.Call,
                    operand = ResolveRaidDaysMethod
                };
                return result;
            }
            catch (Exception ex)
            {
                Log.Error($"[CinderStory] 摇篮袭击天数补丁转换异常 {ex}");
                return original;
            }
        }

        public static float EarliestRaidDays(FactionDef faction)
        {
            if (faction == null) return NoRaidDelay;
            if (EmberCycleGame.Selected && faction.defName == CycleTuning.CradleFactionName)
                return NoRaidDelay;
            return faction.earliestRaidDays;
        }
    }
}
