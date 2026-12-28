using UnityEngine;
using Verse;

namespace Embergarden
{
    /// <summary>
    /// CE-side guidance for the Hellfire missile. Hellfire is launched by several
    /// vanilla/custom verbs and turrets, so this keeps the existing
    /// Projectile_ConeExplosion launch path while adding Oakstick-style target chasing.
    /// </summary>
    public class Projectile_HellfireGuided : Projectile_ConeExplosion
    {
        private const int GuidanceTicks = 120;
        private int guidanceTicks = GuidanceTicks;

        public override void ExposeData()
        {
            base.ExposeData();
            Scribe_Values.Look(ref guidanceTicks, "hellfireGuidanceTicks", GuidanceTicks);
        }

        protected override void TickInterval(int delta)
        {
            if (!landed && Map != null && intendedTarget.IsValid && guidanceTicks > 0)
            {
                Vector3 current = ExactPosition;
                current.y = 0f;
                Vector3 target = TargetPosition();
                Vector3 deltaToTarget = target - current;
                float distance = deltaToTarget.magnitude;
                if (distance > 0.01f)
                {
                    float speed = Mathf.Max(0.01f, def.projectile.SpeedTilesPerTick);
                    int step = Mathf.Max(1, delta);
                    origin = current;
                    if (distance <= speed * step)
                    {
                        // Land on the target this tick. This is what makes the final
                        // approach home in instead of stopping at the original cell.
                        destination = target;
                        ticksToImpact = 1;
                    }
                    else
                    {
                        // Advance this tick's worth while keeping the original
                        // projectile collision/impact path. The next tick re-aims.
                        Vector3 direction = deltaToTarget / distance;
                        int ticks = Mathf.Max(step + 1, Mathf.CeilToInt(distance / speed));
                        destination = current + direction * (speed * ticks);
                        ticksToImpact = ticks;
                    }
                    guidanceTicks -= delta;
                }
            }
            base.TickInterval(delta);
        }

        private Vector3 TargetPosition()
        {
            Thing targetThing = intendedTarget.Thing;
            Vector3 target = targetThing != null
                ? targetThing.DrawPos
                : intendedTarget.Cell.ToVector3Shifted();
            target.y = 0f;
            return target;
        }
    }
}
