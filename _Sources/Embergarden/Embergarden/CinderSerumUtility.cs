using UnityEngine;

namespace Embergarden
{
    internal static class CinderSerumUtility
    {
        // The user-facing x in "every x uses grants another resurrection".
        // x = 1 means each use after the first grants one additional layer.
        internal const int UsesPerExtraResurrection = 1;

        internal static float RegenerationPerDay(float basePerDay, int uses)
        {
            // The first dose only unlocks regeneration to the configured
            // unlocked value (50 by default). The logarithmic formula starts
            // at the second dose, and its x is the number of uses after the
            // initial unlocking dose (second use = x1).
            if (uses <= 1)
            {
                return basePerDay;
            }

            // y = ceil(50 + 10 + 7.5 * sqrt(ln(x)))
            // basePerDay is the configured unlocked regeneration value (50).
            int formulaUses = uses - 1;
            return Mathf.Ceil(basePerDay + 10f + 7.5f * Mathf.Sqrt(Mathf.Log(formulaUses)));
        }
    }
}
