using RimWorld;
using UnityEngine;
using Verse;

namespace Embergarden
{
    public class HediffCompProperties_PolymerActivation : HediffCompProperties
    {
        public float threshold = 36f;
        public float logMultiplier = 6f;

        public HediffCompProperties_PolymerActivation()
        {
            compClass = typeof(HediffComp_PolymerActivation);
        }
    }

    public class HediffComp_PolymerActivation : HediffComp
    {
        public HediffCompProperties_PolymerActivation Props =>
            (HediffCompProperties_PolymerActivation)props;

        public void TryReduce(ref DamageInfo dinfo)
        {
            if (CinderMod.RealityStabilizer)
            {
                return;
            }

            float amount = dinfo.Amount;
            if (amount < Props.threshold)
            {
                return;
            }

            // Mathf.Log is the natural logarithm: ln(damage) * multiplier.
            dinfo.SetAmount(Mathf.Log(amount) * Props.logMultiplier);
        }
    }
}
