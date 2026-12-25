using System;
using System.Collections.Generic;
using RimWorld;
using Verse;

namespace Embergarden
{
    internal static class EquivalentDispersalTraitUtility
    {
        private static readonly Lazy<HashSet<ThoughtDef>> DrugMoodThoughts =
            new Lazy<HashSet<ThoughtDef>>(BuildDrugMoodThoughts);

        private static readonly Lazy<HashSet<HediffDef>> DrugHediffs =
            new Lazy<HashSet<HediffDef>>(BuildDrugHediffs);

        internal static bool HasTrait(Pawn pawn, TraitDef trait)
        {
            return trait != null && pawn?.story?.traits != null && pawn.story.traits.HasTrait(trait);
        }

        internal static bool HasEmotionalImbalance(Pawn pawn)
        {
            return HasTrait(pawn, Cider_DefOf.Cinder_EquivalentDispersal_EmotionalImbalance);
        }

        internal static bool HasJoyDeprivation(Pawn pawn)
        {
            return HasTrait(pawn, Cider_DefOf.Cinder_EquivalentDispersal_JoyDeprivation);
        }

        internal static bool HasWeary(Pawn pawn)
        {
            return HasTrait(pawn, Cider_DefOf.Cinder_EquivalentDispersal_Weary);
        }

        internal static bool HasRealityLock(Pawn pawn)
        {
            return HasTrait(pawn, Cider_DefOf.Cinder_EquivalentDispersal_RealityLock);
        }

        internal static bool HasCubeEradication(Pawn pawn)
        {
            return HasTrait(pawn, Cider_DefOf.Cinder_EquivalentDispersal_CubeEradication);
        }

        internal static bool HasNeurotransmitterReplacement(Pawn pawn)
        {
            return HasTrait(pawn, Cider_DefOf.Cinder_EquivalentDispersal_NeurotransmitterReplacement);
        }

        internal static bool IsAddiction(Hediff hediff)
        {
            return hediff is Hediff_Addiction || IsAddictionDef(hediff?.def);
        }

        internal static bool IsAddictionDef(HediffDef def)
        {
            if (def == null)
            {
                return false;
            }

            if (def.IsAddiction)
            {
                return true;
            }

            return def.hediffClass != null &&
                   typeof(Hediff_Addiction).IsAssignableFrom(def.hediffClass);
        }

        internal static int GetDrugDurationMultiplier(Pawn pawn)
        {
            if (pawn == null)
            {
                return 1;
            }

            if (HasWeary(pawn))
            {
                return 4;
            }

            return HasJoyDeprivation(pawn) ? 2 : 1;
        }

        internal static int GetPermanentDrugDurationTicks(Pawn pawn)
        {
            if (pawn == null)
            {
                return 0;
            }

            if (HasWeary(pawn))
            {
                return 60000;
            }

            return HasJoyDeprivation(pawn) ? 120000 : 0;
        }

        internal static bool IsBrainCondition(Hediff hediff)
        {
            if (hediff?.def == null || !hediff.def.isBad)
            {
                return false;
            }

            string defName = hediff.def.defName;
            if (defName == "Dementia" ||
                defName == "Alzheimers" ||
                defName == "CrumblingMind" ||
                defName == "CrumbledMind" ||
                defName == "CrumblingMindUndiagnosedDuplication" ||
                defName == "CrumblingMindUndiagnosedCreepjoiner" ||
                defName == "PsychicBreakdown" ||
                defName == "DuplicateSickness")
            {
                return true;
            }

            if (hediff.def.defaultInstallPart?.defName == "Brain")
            {
                return true;
            }

            return hediff.Part?.def?.defName == "Brain";
        }

        internal static void ApplyPermanentTraits(
            Pawn pawn,
            bool clearedBrainCondition,
            bool clearedAddiction,
            bool clearedGoldenCubeHediff)
        {
            if (pawn?.story?.traits == null || !pawn.RaceProps.Humanlike)
            {
                return;
            }

            if (clearedBrainCondition)
            {
                ApplyBrainConditionCostTrait(pawn);
            }

            if (clearedAddiction)
            {
                ApplyAddictionCostTrait(pawn);
            }

            if (clearedGoldenCubeHediff)
            {
                GrantCubeEradication(pawn);
            }
        }

        internal static bool IsDrugMoodThought(ThoughtDef thoughtDef)
        {
            if (thoughtDef == null)
            {
                return false;
            }

            if (DrugMoodThoughts.Value.Contains(thoughtDef))
            {
                return true;
            }

            Type hediffClass = thoughtDef.hediff?.hediffClass;
            return hediffClass != null &&
                   (typeof(Hediff_High).IsAssignableFrom(hediffClass) ||
                    typeof(Hediff_Alcohol).IsAssignableFrom(hediffClass));
        }

        internal static bool IsDrugHediff(HediffDef def)
        {
            if (def == null)
            {
                return false;
            }

            if (def.IsAddiction)
            {
                return true;
            }

            Type hediffClass = def.hediffClass;
            if (hediffClass != null &&
                (typeof(Hediff_Addiction).IsAssignableFrom(hediffClass) ||
                 typeof(Hediff_High).IsAssignableFrom(hediffClass) ||
                 typeof(Hediff_Alcohol).IsAssignableFrom(hediffClass)))
            {
                return true;
            }

            return DrugHediffs.Value.Contains(def);
        }

        internal static bool IsPermanentDrugHediff(Hediff hediff)
        {
            if (hediff?.def == null || !IsDrugHediff(hediff.def))
            {
                return false;
            }

            if (!(hediff is HediffWithComps withComps))
            {
                return true;
            }

            if (withComps.GetComp<HediffComp_Disappears>() != null)
            {
                return false;
            }

            if (withComps.comps != null)
            {
                for (int i = 0; i < withComps.comps.Count; i++)
                {
                    if (withComps.comps[i] is HediffComp_SeverityModifierBase severity &&
                        severity.SeverityChangePerDay() < 0f)
                    {
                        return false;
                    }
                }
            }

            return true;
        }

        internal static void ApplyAddictionCostTrait(Pawn pawn)
        {
            if (pawn?.story?.traits == null || !pawn.RaceProps.Humanlike)
            {
                return;
            }

            GrantRandomMissingTrait(
                pawn,
                Cider_DefOf.Cinder_EquivalentDispersal_JoyDeprivation,
                Cider_DefOf.Cinder_EquivalentDispersal_Weary,
                Cider_DefOf.Cinder_EquivalentDispersal_NeurotransmitterReplacement);

            if (HasJoyDeprivation(pawn))
            {
                ApplyJoyDeprivationTraitEffect(pawn);
            }

            if (HasWeary(pawn))
            {
                ApplyWearyTraitEffect(pawn);
            }

            if (HasNeurotransmitterReplacement(pawn))
            {
                ApplyNeurotransmitterReplacementEffect(pawn);
            }
        }

        internal static void ApplyBrainConditionCostTrait(Pawn pawn)
        {
            if (pawn?.story?.traits == null || !pawn.RaceProps.Humanlike)
            {
                return;
            }

            GrantRandomMissingTrait(
                pawn,
                Cider_DefOf.Cinder_EquivalentDispersal_EmotionalImbalance,
                Cider_DefOf.Cinder_EquivalentDispersal_MentalAnchoring,
                Cider_DefOf.Cinder_EquivalentDispersal_RealityLock);
        }

        internal static void ApplyJoyDeprivationTraitEffect(Pawn pawn)
        {
            HediffSet hediffSet = pawn?.health?.hediffSet;
            if (hediffSet == null || !HasJoyDeprivation(pawn))
            {
                return;
            }

            for (int i = 0; i < hediffSet.hediffs.Count; i++)
            {
                Hediff hediff = hediffSet.hediffs[i];
                if (IsPermanentDrugHediff(hediff))
                {
                    hediff.ageTicks = 0;
                }
            }
        }

        internal static void ApplyWearyTraitEffect(Pawn pawn)
        {
            if (HasWeary(pawn))
            {
                ClearDrugHediffs(pawn);
            }
        }

        internal static void ApplyNeurotransmitterReplacementEffect(Pawn pawn)
        {
            if (HasNeurotransmitterReplacement(pawn))
            {
                ClearDrugHediffs(pawn);
            }
        }

        internal static void ClearDrugHediffs(Pawn pawn)
        {
            HediffSet hediffSet = pawn?.health?.hediffSet;
            if (hediffSet == null)
            {
                return;
            }

            var toRemove = new List<Hediff>();
            for (int i = 0; i < hediffSet.hediffs.Count; i++)
            {
                Hediff hediff = hediffSet.hediffs[i];
                if (IsDrugHediff(hediff?.def))
                {
                    toRemove.Add(hediff);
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
        }

        private static void GrantCubeEradication(Pawn pawn)
        {
            TraitDef trait = Cider_DefOf.Cinder_EquivalentDispersal_CubeEradication;
            if (trait != null && !pawn.story.traits.HasTrait(trait))
            {
                pawn.story.traits.GainTrait(new Trait(trait, 0));
            }
        }

        private static void GrantRandomMissingTrait(Pawn pawn, params TraitDef[] traits)
        {
            var candidates = new List<TraitDef>();
            for (int i = 0; i < traits.Length; i++)
            {
                TraitDef trait = traits[i];
                if (trait != null && !pawn.story.traits.HasTrait(trait))
                {
                    candidates.Add(trait);
                }
            }

            if (candidates.Count == 0)
            {
                return;
            }

            TraitDef selected = candidates[Rand.Range(0, candidates.Count)];
            pawn.story.traits.GainTrait(new Trait(selected, 0));
        }

        private static HashSet<HediffDef> BuildDrugHediffs()
        {
            var drugHediffs = new HashSet<HediffDef>();
            foreach (ThingDef thing in DefDatabase<ThingDef>.AllDefsListForReading)
            {
                if (thing == null || !thing.IsDrug || thing.ingestible?.outcomeDoers == null)
                {
                    continue;
                }

                for (int i = 0; i < thing.ingestible.outcomeDoers.Count; i++)
                {
                    if (thing.ingestible.outcomeDoers[i] is IngestionOutcomeDoer_GiveHediff give &&
                        give.hediffDef != null)
                    {
                        drugHediffs.Add(give.hediffDef);
                    }
                }
            }

            return drugHediffs;
        }

        private static HashSet<ThoughtDef> BuildDrugMoodThoughts()
        {
            var thoughts = new HashSet<ThoughtDef>();
            foreach (ThoughtDef thought in DefDatabase<ThoughtDef>.AllDefsListForReading)
            {
                if (thought?.hediff != null && DrugHediffs.Value.Contains(thought.hediff))
                {
                    thoughts.Add(thought);
                }
            }

            return thoughts;
        }
    }
}
