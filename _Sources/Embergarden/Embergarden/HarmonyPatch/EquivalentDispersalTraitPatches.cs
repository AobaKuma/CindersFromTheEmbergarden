using System.Collections.Generic;
using System.Runtime.CompilerServices;
using HarmonyLib;
using RimWorld;
using UnityEngine;
using Verse;

namespace Embergarden
{
    // Emotional Imbalance: every positive thought group becomes -10..30 and
    // every negative thought group becomes -30..10. The roll stays stable until
    // that group's underlying mood offset changes, so the UI and total mood
    // show the same numbers without flickering every frame.
    [HarmonyPatch(typeof(ThoughtHandler), nameof(ThoughtHandler.MoodOffsetOfGroup))]
    internal static class Patch_ThoughtHandler_MoodOffsetOfGroup_EmotionalImbalance
    {
        private sealed class GroupRandomization
        {
            public float LastRaw;
            public float RandomOffset;
        }

        private static readonly ConditionalWeakTable<Thought, GroupRandomization> GroupStates =
            new ConditionalWeakTable<Thought, GroupRandomization>();

        private static void Postfix(ThoughtHandler __instance, Thought group, ref float __result)
        {
            Pawn pawn = __instance?.pawn;
            if (pawn == null || group == null ||
                !EquivalentDispersalTraitUtility.HasEmotionalImbalance(pawn))
            {
                return;
            }

            // Fixed trait mood penalties must stay at their configured values.
            if (group.def == Cider_DefOf.Cinder_EquivalentDispersal_CubeEradicationThought ||
                group.def == Cider_DefOf.Cinder_EquivalentDispersal_WearyDrugThought)
            {
                return;
            }

            float rawOffset = __result;
            if (rawOffset == 0f)
            {
                return;
            }

            GroupRandomization state = GroupStates.GetValue(group, g => new GroupRandomization());
            if (state.LastRaw != rawOffset)
            {
                state.LastRaw = rawOffset;
                state.RandomOffset = rawOffset > 0f
                    ? Rand.RangeInclusive(-10, 30)
                    : Rand.RangeInclusive(-30, 10);
            }

            __result = state.RandomOffset;
        }
    }

    // Joy Deprivation: remove positive drug-related mood thoughts before mood
    // is evaluated. The drug high hediff itself is left intact.
    [HarmonyPatch(typeof(ThoughtHandler), nameof(ThoughtHandler.GetAllMoodThoughts))]
    internal static class Patch_ThoughtHandler_GetAllMoodThoughts_JoyDeprivation
    {
        private static void Postfix(ThoughtHandler __instance, List<Thought> outThoughts)
        {
            Pawn pawn = __instance?.pawn;
            if (pawn == null || outThoughts == null ||
                !EquivalentDispersalTraitUtility.HasJoyDeprivation(pawn))
            {
                return;
            }

            for (int i = outThoughts.Count - 1; i >= 0; i--)
            {
                Thought thought = outThoughts[i];
                if (thought != null &&
                    thought.MoodOffset() > 0f &&
                    EquivalentDispersalTraitUtility.IsDrugMoodThought(thought.def))
                {
                    outThoughts.RemoveAt(i);
                }
            }
        }
    }

    // Joy Deprivation also covers drugs that directly push the mood need up.
    [HarmonyPatch(typeof(IngestionOutcomeDoer_OffsetNeed), "DoIngestionOutcomeSpecial")]
    internal static class Patch_IngestionOutcomeDoer_OffsetNeed_JoyDeprivation
    {
        private static bool Prefix(
            Pawn pawn,
            Thing ingested,
            IngestionOutcomeDoer_OffsetNeed __instance)
        {
            return !(ingested?.def?.IsDrug == true &&
                     __instance?.need?.defName == "Mood" &&
                     __instance.offset > 0f &&
                     EquivalentDispersalTraitUtility.HasJoyDeprivation(pawn));
        }
    }

    // Reality Lock: consciousness is hard-capped at 99%, including after cache reads.
    [HarmonyPatch(typeof(PawnCapacitiesHandler), nameof(PawnCapacitiesHandler.GetLevel))]
    internal static class Patch_PawnCapacitiesHandler_GetLevel_RealityLock
    {
        private static void Postfix(
            PawnCapacityDef capacity,
            Pawn ___pawn,
            ref float __result)
        {
            if (capacity == PawnCapacityDefOf.Consciousness &&
                EquivalentDispersalTraitUtility.HasRealityLock(___pawn))
            {
                __result = Mathf.Min(__result, 0.99f);
            }
        }
    }

    [HarmonyPatch(typeof(PawnCapacityUtility), nameof(PawnCapacityUtility.CalculateCapacityLevel))]
    internal static class Patch_PawnCapacityUtility_CalculateCapacityLevel_RealityLock
    {
        private static void Postfix(HediffSet diffSet, PawnCapacityDef capacity, ref float __result)
        {
            if (capacity == PawnCapacityDefOf.Consciousness &&
                EquivalentDispersalTraitUtility.HasRealityLock(diffSet?.pawn))
            {
                __result = Mathf.Min(__result, 0.99f);
            }
        }
    }

    // Neurotransmitter Replacement / Weary: apply their drug-clearing effects
    // as soon as the trait is gained, regardless of how it was added.
    [HarmonyPatch(typeof(TraitSet), nameof(TraitSet.GainTrait))]
    internal static class Patch_TraitSet_GainTrait_EquivalentDispersalTraits
    {
        private static void Postfix(Trait trait, Pawn ___pawn)
        {
            if (trait?.def == Cider_DefOf.Cinder_EquivalentDispersal_NeurotransmitterReplacement)
            {
                EquivalentDispersalTraitUtility.ApplyNeurotransmitterReplacementEffect(___pawn);
            }
            else if (trait?.def == Cider_DefOf.Cinder_EquivalentDispersal_Weary)
            {
                EquivalentDispersalTraitUtility.ApplyWearyTraitEffect(___pawn);
            }
            else if (trait?.def == Cider_DefOf.Cinder_EquivalentDispersal_JoyDeprivation)
            {
                EquivalentDispersalTraitUtility.ApplyJoyDeprivationTraitEffect(___pawn);
            }
        }
    }

    // Weary: using a drug after gaining the trait adds a permanent -5 mood
    // thought, once.
    [HarmonyPatch(typeof(Thing), nameof(Thing.Ingested))]
    internal static class Patch_Thing_Ingested_WearyDrug
    {
        private static void Postfix(Thing __instance, Pawn ingester)
        {
            if (__instance?.def?.IsDrug != true ||
                ingester == null ||
                !EquivalentDispersalTraitUtility.HasWeary(ingester))
            {
                return;
            }

            MemoryThoughtHandler memories = ingester.needs?.mood?.thoughts?.memories;
            ThoughtDef thoughtDef = Cider_DefOf.Cinder_EquivalentDispersal_WearyDrugThought;
            if (memories == null || thoughtDef == null)
            {
                return;
            }

            List<Thought_Memory> currentMemories = memories.Memories;
            for (int i = 0; i < currentMemories.Count; i++)
            {
                if (currentMemories[i]?.def == thoughtDef)
                {
                    return;
                }
            }

            Thought_Memory thought = ThoughtMaker.MakeThought(thoughtDef, 0);
            thought.permanent = true;
            memories.TryGainMemory(thought);
        }
    }
}
