using System.Collections.Generic;
using RimWorld;
using UnityEngine;
using Verse;

namespace Embergarden
{
    internal struct EquivalentDispersalClearResult
    {
        public float TotalSeverity;
        public bool ClearedBrainCondition;
        public int ClearedAddictionCount;
        public bool ClearedGoldenCubeHediff;
        public bool ClearedGhoul;

        public bool ClearedAddiction => ClearedAddictionCount > 0;
    }

    internal static class EquivalentDispersalUtility
    {
        internal static bool IsCostHediff(HediffDef def)
        {
            return def != null &&
                   (def == Cider_DefOf.Cinder_EquivalentDispersal_Deposed ||
                    def == Cider_DefOf.Cinder_EquivalentDispersal_Grief ||
                    def == Cider_DefOf.Cinder_EquivalentDispersal_Gluttony ||
                    def == Cider_DefOf.Cinder_EquivalentDispersal_Illusion);
        }

        internal static bool HasCost(Pawn pawn)
        {
            HediffSet hediffSet = pawn?.health?.hediffSet;
            if (hediffSet == null)
            {
                return false;
            }

            return (Cider_DefOf.Cinder_EquivalentDispersal_Deposed != null &&
                    hediffSet.HasHediff(Cider_DefOf.Cinder_EquivalentDispersal_Deposed, false)) ||
                   (Cider_DefOf.Cinder_EquivalentDispersal_Grief != null &&
                    hediffSet.HasHediff(Cider_DefOf.Cinder_EquivalentDispersal_Grief, false)) ||
                   (Cider_DefOf.Cinder_EquivalentDispersal_Gluttony != null &&
                    hediffSet.HasHediff(Cider_DefOf.Cinder_EquivalentDispersal_Gluttony, false)) ||
                   (Cider_DefOf.Cinder_EquivalentDispersal_Illusion != null &&
                    hediffSet.HasHediff(Cider_DefOf.Cinder_EquivalentDispersal_Illusion, false));
        }

        internal static bool HasGrief(Pawn pawn)
        {
            HediffSet hediffSet = pawn?.health?.hediffSet;
            return hediffSet != null && Cider_DefOf.Cinder_EquivalentDispersal_Grief != null &&
                   hediffSet.HasHediff(Cider_DefOf.Cinder_EquivalentDispersal_Grief, false);
        }

        internal static bool HasGluttony(Pawn pawn)
        {
            HediffSet hediffSet = pawn?.health?.hediffSet;
            return hediffSet != null && Cider_DefOf.Cinder_EquivalentDispersal_Gluttony != null &&
                   hediffSet.HasHediff(Cider_DefOf.Cinder_EquivalentDispersal_Gluttony, false);
        }

        internal static bool IsDamageRelated(Hediff hediff)
        {
            return hediff is Hediff_Injury || hediff is Hediff_MissingPart ||
                   hediff.def == HediffDefOf.BloodLoss;
        }

        internal static bool IsCleansable(Hediff hediff)
        {
            if (hediff?.def == null)
            {
                return false;
            }

            if (IsDamageRelated(hediff) || hediff is Hediff_Implant ||
                hediff.def.countsAsAddedPartOrImplant || IsCostHediff(hediff.def))
            {
                return false;
            }

            // Golden Cube conditions are always removed by Equivalent Dispersal,
            // even when they are neutral/good (CubeInterest is not marked as bad).
            return hediff.def.isBad || IsGoldenCubeHediff(hediff.def);
        }

        internal static bool IsGoldenCubeHediff(HediffDef def)
        {
            if (def == null)
            {
                return false;
            }

            string defName = def.defName;
            return defName == "CubeInterest" ||
                   defName == "CubeWithdrawal" ||
                   defName == "CubeComa" ||
                   defName == "CubeRage";
        }

        internal static EquivalentDispersalClearResult ClearNegativeHediffs(Pawn pawn)
        {
            var result = new EquivalentDispersalClearResult();
            HediffSet hediffSet = pawn?.health?.hediffSet;
            if (hediffSet == null)
            {
                return result;
            }

            result.ClearedGhoul = EquivalentDispersalTraitUtility.ClearGhoul(pawn);

            var toRemove = new List<Hediff>();
            for (int i = 0; i < hediffSet.hediffs.Count; i++)
            {
                Hediff hediff = hediffSet.hediffs[i];
                if (!IsCleansable(hediff))
                {
                    continue;
                }

                toRemove.Add(hediff);
                result.TotalSeverity += SeverityContribution(hediff);
                if (EquivalentDispersalTraitUtility.IsBrainCondition(hediff))
                {
                    result.ClearedBrainCondition = true;
                }

                if (EquivalentDispersalTraitUtility.IsAddiction(hediff))
                {
                    result.ClearedAddictionCount++;
                }

                if (IsGoldenCubeHediff(hediff.def))
                {
                    result.ClearedGoldenCubeHediff = true;
                }
            }

            for (int i = 0; i < toRemove.Count; i++)
            {
                Hediff hediff = toRemove[i];
                if (hediffSet.hediffs.Contains(hediff))
                {
                    pawn.health.RemoveHediff(hediff);
                }
            }

            return result;
        }

        internal static void ApplyCost(Pawn pawn, float clearedSeverity)
        {
            if (pawn == null || pawn.Dead || clearedSeverity <= 0f)
            {
                return;
            }

            int level = Mathf.Clamp(Mathf.CeilToInt(clearedSeverity / 0.5f), 1, 3);
            HediffDef costDef;
            switch (Rand.Range(0, 4))
            {
                case 0:
                    costDef = Cider_DefOf.Cinder_EquivalentDispersal_Deposed;
                    break;
                case 1:
                    costDef = Cider_DefOf.Cinder_EquivalentDispersal_Grief;
                    break;
                case 2:
                    costDef = Cider_DefOf.Cinder_EquivalentDispersal_Gluttony;
                    break;
                default:
                    costDef = Cider_DefOf.Cinder_EquivalentDispersal_Illusion;
                    break;
            }

            if (costDef == null)
            {
                return;
            }

            Hediff cost = HediffMaker.MakeHediff(costDef, pawn);
            cost.Severity = level;

            HediffComp_Disappears disappears = cost.TryGetComp<HediffComp_Disappears>();
            if (disappears != null)
            {
                disappears.SetDuration(DurationTicksForCost(costDef, level));
            }

            pawn.health.AddHediff(cost);
        }

        private static float SeverityContribution(Hediff hediff)
        {
            float severity = hediff.Severity;
            return float.IsNaN(severity) || severity <= 0f ? 0.5f : Mathf.Clamp01(severity);
        }

        private static int DurationTicksForCost(HediffDef costDef, int level)
        {
            if (costDef == Cider_DefOf.Cinder_EquivalentDispersal_Illusion)
            {
                return level <= 1 ? 120000 : 210000;
            }

            if (level <= 1)
            {
                return 120000;
            }

            if (level == 2)
            {
                return 210000;
            }

            return 300000;
        }
    }
}
