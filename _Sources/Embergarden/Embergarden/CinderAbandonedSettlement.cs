using RimWorld.Planet;
using UnityEngine;
using Verse;

namespace Embergarden
{
    public class CinderAbandonedSettlement : DestroyedSettlement
    {
        private const int LifetimeTicks = 10 * 60000;

        private int remainingTicks = LifetimeTicks;

        public override string Label
        {
            get
            {
                int days = Mathf.CeilToInt(Mathf.Max(remainingTicks, 0) / 60000f);
                return base.Label + "Cinder_AbandonedDistressSettlement_LabelSuffix".Translate(days).ToString();
            }
        }

        public override void ExposeData()
        {
            base.ExposeData();
            Scribe_Values.Look(ref remainingTicks, "remainingTicks", LifetimeTicks);
        }

        public override string GetInspectString()
        {
            string text = base.GetInspectString();
            int days = Mathf.CeilToInt(Mathf.Max(remainingTicks, 0) / 60000f);
            if (!text.NullOrEmpty())
            {
                text += "\n";
            }

            return text + "Cinder_AbandonedDistressSettlement_InspectString".Translate(days).ToString();
        }

        protected override void TickInterval(int delta)
        {
            base.TickInterval(delta);
            if (Destroyed)
            {
                return;
            }

            remainingTicks -= delta;
            if (remainingTicks <= 0)
            {
                Destroy();
            }
        }
    }
}
