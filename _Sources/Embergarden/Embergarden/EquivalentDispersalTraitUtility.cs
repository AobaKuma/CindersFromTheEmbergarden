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

        internal static bool HasRealityLock(Pawn pawn)
        {
            return HasTrait(pawn, Cider_DefOf.Cinder_EquivalentDispersal_RealityLock);
        }

        internal static bool HasCubeEradication(Pawn pawn)
        {
            return HasTrait(pawn, Cider_DefOf.Cinder_EquivalentDispersal_CubeEradication);
        }

        internal static bool IsAddiction(Hediff hediff)
        {
            return hediff is Hediff_Addiction || hediff?.def?.IsAddiction == true;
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
                GrantRandomMissingTrait(
                    pawn,
                    Cider_DefOf.Cinder_EquivalentDispersal_EmotionalImbalance,
                    Cider_DefOf.Cinder_EquivalentDispersal_MentalAnchoring,
                    Cider_DefOf.Cinder_EquivalentDispersal_RealityLock);
            }

            if (clearedAddiction)
            {
                GrantRandomMissingTrait(
                    pawn,
                    Cider_DefOf.Cinder_EquivalentDispersal_JoyDeprivation,
                    Cider_DefOf.Cinder_EquivalentDispersal_Weary);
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

        private static HashSet<ThoughtDef> BuildDrugMoodThoughts()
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

            var thoughts = new HashSet<ThoughtDef>();
            foreach (ThoughtDef thought in DefDatabase<ThoughtDef>.AllDefsListForReading)
            {
                if (thought?.hediff != null && drugHediffs.Contains(thought.hediff))
                {
                    thoughts.Add(thought);
                }
            }

            return thoughts;
        }
    }
}
