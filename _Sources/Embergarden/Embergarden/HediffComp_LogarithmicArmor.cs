using UnityEngine;
using Verse;

namespace Embergarden
{
    public class HediffCompProperties_LogarithmicArmor : HediffCompProperties
    {
        public float threshold = 2f;
        public float logMultiplier = 2f;

        public HediffCompProperties_LogarithmicArmor()
        {
            compClass = typeof(HediffComp_LogarithmicArmor);
        }
    }

    public class HediffComp_LogarithmicArmor : HediffComp
    {
        public HediffCompProperties_LogarithmicArmor Props =>
            (HediffCompProperties_LogarithmicArmor)props;

        private float Reduce(float amount)
        {
            if (amount <= Props.threshold)
            {
                return amount;
            }

            // Mathf.Log is the natural logarithm: ln(damage) * multiplier.
            return Mathf.Log(amount) * Props.logMultiplier;
        }

        public void TryReduce(ref DamageInfo dinfo)
        {
            float amount = dinfo.Amount;
            float reduced = Reduce(amount);
            if (reduced != amount)
            {
                dinfo.SetAmount(reduced);
            }
        }

        public void TryReduceInjury(Hediff_Injury injury)
        {
            if (injury == null)
            {
                return;
            }

            float severity = injury.Severity;
            float reduced = Reduce(severity);
            if (reduced != severity)
            {
                injury.Severity = reduced;
            }
        }
    }
}
