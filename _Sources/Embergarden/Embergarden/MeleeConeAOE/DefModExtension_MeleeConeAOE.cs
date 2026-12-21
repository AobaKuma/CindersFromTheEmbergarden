using System.Collections.Generic;
using Verse;

namespace Embergarden
{
    public class DefModExtension_MeleeConeAOE : DefModExtension
    {
        public float HalfAngel = 60f;
        public float radius = 2.5f;
        public DamageDef damageDef;
        public int damageAmount = 20;
        public float armorPenetration = 0.5f;
        public float screenShakeFactor = 0f;
        public bool doSoundEffects = false;
        public int stunTicks = 0;
        public int knockbackDistance = 0;
        public int knockbackDistanceMax = 0;
        public float knockbackMaxBodySize = 0f;

        public bool IsValid => !float.IsNaN(HalfAngel) && HalfAngel > 0f && HalfAngel <= 180f
            && !float.IsNaN(radius) && !float.IsInfinity(radius) && radius > 0f
            && damageDef != null && damageAmount >= 0
            && !float.IsNaN(armorPenetration) && !float.IsInfinity(armorPenetration) && armorPenetration >= 0f
            && !float.IsNaN(screenShakeFactor) && !float.IsInfinity(screenShakeFactor) && screenShakeFactor >= 0f
            && stunTicks >= 0 && knockbackDistance >= 0
            && knockbackDistanceMax >= 0 && (knockbackDistanceMax == 0 || knockbackDistanceMax >= knockbackDistance)
            && !float.IsNaN(knockbackMaxBodySize) && !float.IsInfinity(knockbackMaxBodySize) && knockbackMaxBodySize >= 0f;

        public override IEnumerable<string> ConfigErrors()
        {
            foreach (string error in base.ConfigErrors()) yield return error;
            if (float.IsNaN(HalfAngel) || HalfAngel <= 0f || HalfAngel > 180f)
                yield return "MeleeConeAOE: HalfAngel must be in (0, 180] degrees";
            if (float.IsNaN(radius) || float.IsInfinity(radius) || radius <= 0f)
                yield return "MeleeConeAOE: radius must be finite and positive";
            if (damageDef == null) yield return "MeleeConeAOE: damageDef must be specified";
            if (damageAmount < 0) yield return "MeleeConeAOE: damageAmount must not be negative";
            if (float.IsNaN(armorPenetration) || float.IsInfinity(armorPenetration) || armorPenetration < 0f)
                yield return "MeleeConeAOE: armorPenetration must be finite and nonnegative";
            if (float.IsNaN(screenShakeFactor) || float.IsInfinity(screenShakeFactor) || screenShakeFactor < 0f)
                yield return "MeleeConeAOE: screenShakeFactor must be finite and nonnegative";
            if (stunTicks < 0) yield return "MeleeConeAOE: stunTicks 不能为负数";
            if (knockbackDistance < 0) yield return "MeleeConeAOE: knockbackDistance 不能为负数";
            if (knockbackDistanceMax < 0) yield return "MeleeConeAOE: knockbackDistanceMax 不能为负数";
            if (knockbackDistanceMax > 0 && knockbackDistanceMax < knockbackDistance)
                yield return "MeleeConeAOE: knockbackDistanceMax 大于零时不能小于 knockbackDistance";
            if (float.IsNaN(knockbackMaxBodySize) || float.IsInfinity(knockbackMaxBodySize) || knockbackMaxBodySize < 0f)
                yield return "MeleeConeAOE: knockbackMaxBodySize 必须是有限非负数";
        }
    }
}
