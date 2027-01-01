using System;
using System.Collections.Generic;
using System.Runtime.CompilerServices;
using HarmonyLib;
using RimWorld;
using Verse;
using Verse.Profile;

namespace Embergarden
{
    internal static class CrystallizationComaTracker
    {
        private static readonly HashSet<Pawn> comaCarriers = new HashSet<Pawn>(new PawnReferenceComparer());

        internal static int GlobalComaCarrierCount => comaCarriers.Count;

        internal static bool IsTracked(Pawn pawn) => comaCarriers.Contains(pawn);

        internal static void Register(Pawn pawn)
        {
            if (pawn != null && !pawn.Dead && !pawn.Destroyed)
            {
                comaCarriers.Add(pawn);
            }
        }

        internal static void Unregister(Pawn pawn) => comaCarriers.Remove(pawn);

        internal static void ClearAll() => comaCarriers.Clear();

        internal static void ResetAndResync()
        {
            ClearAll();
            if (Current.Game == null)
            {
                return;
            }

            ResyncLivePawns();
        }

        internal static void ResyncLivePawns()
        {
            Game game = Current.Game;
            if (game?.Maps != null)
            {
                foreach (Map map in game.Maps)
                {
                    RegisterLiveCarriers(map.mapPawns?.AllPawns);
                }
            }

            RegisterLiveCarriers(game?.World?.worldPawns?.AllPawnsAlive);
        }

        private static void RegisterLiveCarriers(IEnumerable<Pawn> pawns)
        {
            if (pawns == null)
            {
                return;
            }

            foreach (Pawn pawn in pawns)
            {
                RegisterIfCarrying(pawn);
            }
        }

        internal static void RegisterIfCarrying(Pawn pawn)
        {
            HediffDef def = Cider_DefOf.Cinder_ResurrectComa;
            if (def != null && pawn?.health?.hediffSet?.HasHediff(def) == true)
            {
                Register(pawn);
            }
        }

        // 载体身份独立于游戏编号
        private sealed class PawnReferenceComparer : IEqualityComparer<Pawn>
        {
            public bool Equals(Pawn x, Pawn y) => ReferenceEquals(x, y);

            public int GetHashCode(Pawn pawn) => RuntimeHelpers.GetHashCode(pawn);
        }
    }

    // 登记成功附加的载体
    [HarmonyPatch(typeof(HediffSet), nameof(HediffSet.AddDirect),
        new[] { typeof(Hediff), typeof(DamageInfo?), typeof(DamageWorker.DamageResult) })]
    internal static class Patch_HediffSet_AddDirect_CrystallizationComa
    {
        private static void Postfix(HediffSet __instance, Hediff hediff)
        {
            if (hediff?.def != Cider_DefOf.Cinder_ResurrectComa || __instance?.pawn == null)
            {
                return;
            }

            if (hediff?.def != null && __instance.HasHediff(Cider_DefOf.Cinder_ResurrectComa))
            {
                CrystallizationComaTracker.Register(__instance.pawn);
            }
        }
    }

    // 移除最后一个昏迷状态
    [HarmonyPatch(typeof(Pawn_HealthTracker), nameof(Pawn_HealthTracker.RemoveHediff), new[] { typeof(Hediff) })]
    internal static class Patch_PawnHealthTracker_RemoveHediff_CrystallizationComa
    {
        private static void Postfix(Pawn ___pawn, Hediff hediff)
        {
            if (hediff?.def != Cider_DefOf.Cinder_ResurrectComa || ___pawn == null)
            {
                return;
            }

            if (hediff?.def != null && !___pawn.health.hediffSet.HasHediff(Cider_DefOf.Cinder_ResurrectComa))
            {
                CrystallizationComaTracker.Unregister(___pawn);
            }
        }
    }

    // 清除整套健康状态
    [HarmonyPatch(typeof(HediffSet), nameof(HediffSet.Clear))]
    internal static class Patch_HediffSet_Clear_CrystallizationComa
    {
        private static void Postfix(HediffSet __instance)
        {
            if (CrystallizationComaTracker.GlobalComaCarrierCount > 0 && __instance?.pawn != null)
            {
                CrystallizationComaTracker.Unregister(__instance.pawn);
            }
        }
    }

    // 注销死亡载体
    [HarmonyPatch(typeof(Pawn_HealthTracker), nameof(Pawn_HealthTracker.SetDead))]
    internal static class Patch_PawnHealthTracker_SetDead_CrystallizationComa
    {
        private static void Postfix(Pawn ___pawn)
        {
            if (CrystallizationComaTracker.GlobalComaCarrierCount > 0)
            {
                CrystallizationComaTracker.Unregister(___pawn);
            }
        }
    }

    // 复活后登记仍昏迷的载体
    [HarmonyPatch(typeof(Pawn_HealthTracker), nameof(Pawn_HealthTracker.Notify_Resurrected), new[] { typeof(bool), typeof(float) })]
    internal static class Patch_PawnHealthTracker_NotifyResurrected_CrystallizationComa
    {
        private static void Postfix(Pawn ___pawn) => CrystallizationComaTracker.RegisterIfCarrying(___pawn);
    }

    // 注销已销毁的载体
    [HarmonyPatch(typeof(Pawn), nameof(Pawn.Destroy), new[] { typeof(DestroyMode) })]
    internal static class Patch_Pawn_Destroy_CrystallizationComa
    {
        private static void Postfix(Pawn __instance)
        {
            if (CrystallizationComaTracker.GlobalComaCarrierCount > 0)
            {
                CrystallizationComaTracker.Unregister(__instance);
            }
        }
    }

    // 恢复读档载体
    [HarmonyPatch(typeof(HediffSet), nameof(HediffSet.ExposeData))]
    internal static class Patch_HediffSet_ExposeData_CrystallizationComa
    {
        private static void Postfix(HediffSet __instance)
        {
            if (Scribe.mode != LoadSaveMode.ResolvingCrossRefs || __instance?.pawn == null ||
                __instance.pawn.Dead || Cider_DefOf.Cinder_ResurrectComa == null)
            {
                return;
            }

            foreach (Hediff hediff in __instance.hediffs)
            {
                if (hediff.def == Cider_DefOf.Cinder_ResurrectComa)
                {
                    CrystallizationComaTracker.Register(__instance.pawn);
                    return;
                }
            }
        }
    }

    // 初始化完成后补登记
    [HarmonyPatch(typeof(Game), nameof(Game.FinalizeInit))]
    internal static class Patch_Game_FinalizeInit_CrystallizationComa
    {
        private static void Postfix() => CrystallizationComaTracker.ResyncLivePawns();
    }

    // 退出世界时释放载体引用
    [HarmonyPatch(typeof(MemoryUtility), nameof(MemoryUtility.ClearAllMapsAndWorld))]
    internal static class Patch_MemoryUtility_ClearAllMapsAndWorld_CrystallizationComa
    {
        private static void Postfix()
        {
            CrystallizationComaTracker.ClearAll();
            CrystallizationComaDamageContext.Clear();
        }
    }

    // 清缓存后重建载体集合
    [HarmonyPatch(typeof(Game), nameof(Game.ClearCaches))]
    internal static class Patch_Game_ClearCaches_CrystallizationComa
    {
        private static void Postfix() => CrystallizationComaTracker.ResetAndResync();
    }

    /// <summary>
    /// Tracks the synchronous application of a Thing/Pawn TakeDamage event.
    /// Injuries added during that event already had the coma logarithm applied to
    /// the DamageInfo, so they must not be reduced a second time at AddHediff.
    /// </summary>
    internal static class CrystallizationComaDamageContext
    {
        private static readonly HashSet<int> activeTokens = new HashSet<int>();
        private static readonly Dictionary<Pawn, int> activePawns = new Dictionary<Pawn, int>();
        private static int nextToken;

        internal static void Clear()
        {
            activeTokens.Clear();
            activePawns.Clear();
        }

        public static bool IsActive(Pawn pawn)
        {
            return pawn != null && activePawns.TryGetValue(pawn, out int depth) && depth > 0;
        }

        public static int Enter(Pawn pawn)
        {
            if (pawn == null)
            {
                return 0;
            }

            int token = ++nextToken;
            activeTokens.Add(token);
            activePawns.TryGetValue(pawn, out int depth);
            activePawns[pawn] = depth + 1;
            return token;
        }

        public static void Exit(Pawn pawn, int token)
        {
            if (token == 0 || !activeTokens.Remove(token))
            {
                return;
            }

            if (pawn == null || !activePawns.TryGetValue(pawn, out int depth))
            {
                return;
            }

            if (depth <= 1)
            {
                activePawns.Remove(pawn);
            }
            else
            {
                activePawns[pawn] = depth - 1;
            }
        }
    }

    internal static class CrystallizationComaUtility
    {
        internal static bool HasComa(Pawn pawn)
        {
            HediffDef coma = Cider_DefOf.Cinder_ResurrectComa;
            return coma != null && pawn?.health?.hediffSet?.HasHediff(coma) == true;
        }

        internal static bool IsComaOrCrystalCorpse(Pawn pawn)
        {
            return HasComa(pawn) || CinderCrystalCorpseUtility.IsCrystalCorpsePawn(pawn);
        }

        internal static bool IsPregnancyHediff(HediffDef def)
        {
            return def?.defName == "PregnantHuman";
        }

        internal static bool IsGeneExtractionHediff(HediffDef def)
        {
            return def == HediffDefOf.XenogermLossShock ||
                   def == HediffDefOf.XenogermReplicating;
        }

        internal static bool IsMutantHediff(Hediff hediff)
        {
            return IsMutantHediffDef(hediff?.def);
        }

        internal static bool IsMutantHediffDef(HediffDef def)
        {
            if (def == null)
            {
                return false;
            }

            foreach (MutantDef mutant in DefDatabase<MutantDef>.AllDefsListForReading)
            {
                if (mutant?.hediff == def)
                {
                    return true;
                }
            }

            // Anomaly's standard mutant hediffs can exist even when their
            // MutantDef lookup is unavailable for some reason.
            return def.defName == "Shambler" ||
                   def.defName == "Ghoul" ||
                   def.defName == "AwokenCorpse";
        }

        internal static void RemoveNegativeHediffs(Pawn pawn)
        {
            HediffSet hediffSet = pawn?.health?.hediffSet;
            if (hediffSet?.hediffs == null)
            {
                return;
            }

            for (int i = hediffSet.hediffs.Count - 1; i >= 0; i--)
            {
                Hediff hediff = hediffSet.hediffs[i];
                if (!IsGeneExtractionHediff(hediff.def) &&
                    (EquivalentDispersalUtility.IsCleansable(hediff) ||
                     IsMutantHediff(hediff)))
                {
                    pawn.health.RemoveHediff(hediff);
                }
            }
        }

        internal static HediffComp_LogarithmicArmor GetArmor(Pawn pawn)
        {
            if (pawn?.health?.hediffSet == null)
            {
                return null;
            }

            Hediff coma = pawn.health.hediffSet.GetFirstHediffOfDef(Cider_DefOf.Cinder_ResurrectComa);
            return coma?.TryGetComp<HediffComp_LogarithmicArmor>();
        }
    }

    [HarmonyPatch(typeof(Thing), "TakeDamage")]
    internal static class Patch_Thing_TakeDamage_CrystallizationComa
    {
        [HarmonyPriority(Priority.First)]
        private static void Prefix(Thing __instance, ref DamageInfo dinfo, out int __state)
        {
            __state = 0;
            if (CrystallizationComaTracker.GlobalComaCarrierCount <= 0 || !(__instance is Pawn pawn) ||
                !CrystallizationComaTracker.IsTracked(pawn))
            {
                return;
            }

            HediffComp_LogarithmicArmor armor = CrystallizationComaUtility.GetArmor(pawn);
            if (armor == null)
            {
                CrystallizationComaTracker.Unregister(pawn);
                return;
            }

            armor.TryReduce(ref dinfo);
            __state = CrystallizationComaDamageContext.Enter(pawn);
        }

        private static void Postfix(Thing __instance, int __state)
        {
            if (__state != 0 && __instance is Pawn pawn)
            {
                CrystallizationComaDamageContext.Exit(pawn, __state);
            }
        }

        private static void Finalizer(Thing __instance, Exception __exception, int __state)
        {
            if (__state != 0 && __instance is Pawn pawn)
            {
                CrystallizationComaDamageContext.Exit(pawn, __state);
            }
        }
    }

    [HarmonyPatch(typeof(Pawn_HealthTracker), nameof(Pawn_HealthTracker.AddHediff),
        new[] { typeof(Hediff), typeof(BodyPartRecord), typeof(DamageInfo?), typeof(DamageWorker.DamageResult) })]
    internal static class Patch_PawnHealthTracker_AddHediff_CrystallizationComa
    {
        [HarmonyPriority(Priority.First)]
        private static bool Prefix(Pawn ___pawn, Hediff hediff)
        {
            if (CrystallizationComaTracker.GlobalComaCarrierCount <= 0 || ___pawn == null || !(hediff is Hediff_Injury injury))
            {
                return true;
            }
            if (!CrystallizationComaTracker.IsTracked(___pawn) || CrystallizationComaDamageContext.IsActive(___pawn))
            {
                return true;
            }

            HediffComp_LogarithmicArmor armor = CrystallizationComaUtility.GetArmor(___pawn);
            if (armor == null)
            {
                CrystallizationComaTracker.Unregister(___pawn);
                return true;
            }

            armor.TryReduceInjury(injury);
            return true;
        }
    }
}
