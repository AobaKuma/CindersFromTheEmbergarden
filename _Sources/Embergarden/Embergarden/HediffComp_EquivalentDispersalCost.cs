using RimWorld;
using Verse;

namespace Embergarden
{
    public class CompProperties_EquivalentDispersalCost : HediffCompProperties
    {
        public int clearIntervalTicks = 2500;
        public ThoughtDef moodThought;
        public int moodOffset1;
        public int moodOffset2;
        public int moodOffset3;

        public CompProperties_EquivalentDispersalCost()
        {
            compClass = typeof(HediffComp_EquivalentDispersalCost);
        }
    }

    public class HediffComp_EquivalentDispersalCost : HediffComp
    {
        private CompProperties_EquivalentDispersalCost Props =>
            (CompProperties_EquivalentDispersalCost)props;

        private int lastMoodStage = -1;

        public override string CompTipStringExtra =>
            "Mood".Translate() + ": " + MoodOffsetForStage().ToStringWithSign();

        public override void CompPostPostAdd(DamageInfo? dinfo)
        {
            base.CompPostPostAdd(dinfo);
            UpdateMoodThought();
        }

        public override void Notify_Spawned()
        {
            base.Notify_Spawned();
            UpdateMoodThought();
        }

        public override void CompPostPostRemoved()
        {
            base.CompPostPostRemoved();
            RemoveMoodThought();
        }

        public override void CompPostMerged(Hediff other)
        {
            base.CompPostMerged(other);
            UpdateMoodThought();
        }

        public override void CompPostTick(ref float severityAdjustment)
        {
            base.CompPostTick(ref severityAdjustment);
            if (Pawn == null)
            {
                return;
            }

            int stageIndex = parent.CurStageIndex;
            if (stageIndex != lastMoodStage)
            {
                lastMoodStage = stageIndex;
                UpdateMoodThought();
            }

            if (Pawn.Dead || Props.clearIntervalTicks <= 0 ||
                !Pawn.IsHashIntervalTick(Props.clearIntervalTicks))
            {
                return;
            }

            UpdateMoodThought();
            EquivalentDispersalClearResult cleared = EquivalentDispersalUtility.ClearNegativeHediffs(Pawn);
            EquivalentDispersalTraitUtility.ApplyPermanentTraits(
                Pawn,
                cleared.ClearedBrainCondition,
                cleared.ClearedAddictionCount,
                cleared.ClearedGoldenCubeHediff,
                cleared.ClearedGhoul,
                TraitGainSource.EquivalentDispersal);
        }

        private void UpdateMoodThought()
        {
            if (Props.moodThought == null || Pawn?.needs?.mood?.thoughts?.memories == null)
            {
                return;
            }

            int offset = MoodOffsetForStage();
            Thought_Memory memory = Pawn.needs.mood.thoughts.memories.GetFirstMemoryOfDef(Props.moodThought);
            if (memory == null)
            {
                memory = (Thought_Memory)ThoughtMaker.MakeThought(Props.moodThought);
                memory.permanent = true;
                memory.moodOffset = offset;
                Pawn.needs.mood.thoughts.memories.TryGainMemory(memory);
            }
            else
            {
                memory.moodOffset = offset;
            }
        }

        private void RemoveMoodThought()
        {
            if (Props.moodThought == null)
            {
                return;
            }

            Pawn?.needs?.mood?.thoughts?.memories?.RemoveMemoriesOfDef(Props.moodThought);
        }

        private int MoodOffsetForStage()
        {
            if (parent.CurStageIndex <= 0)
            {
                return Props.moodOffset1;
            }

            if (parent.CurStageIndex == 1)
            {
                return Props.moodOffset2;
            }

            return Props.moodOffset3;
        }
    }
}
