using Verse;

namespace Embergarden
{
    public class HediffCompProperties_GeneExtractionCount : HediffCompProperties
    {
        public HediffCompProperties_GeneExtractionCount()
        {
            compClass = typeof(HediffComp_GeneExtractionCount);
        }
    }

    public class HediffComp_GeneExtractionCount : HediffComp
    {
        public int GeneExtractions;

        public override void CompExposeData()
        {
            base.CompExposeData();
            Scribe_Values.Look(ref GeneExtractions, "geneExtractions", 0);
        }
    }
}
