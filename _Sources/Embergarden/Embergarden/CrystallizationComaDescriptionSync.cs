using Verse;

namespace Embergarden
{
    /// <summary>
    /// Appends the mode-dependent nervous-system explanation to the
    /// crystallization coma description after language data is loaded.
    /// </summary>
    [StaticConstructorOnStartup]
    internal static class CrystallizationComaDescriptionSync
    {
        private const string ExtraToken = "{Cinder_ResurrectComaExtra}";

        static CrystallizationComaDescriptionSync()
        {
            HediffDef def = Cider_DefOf.Cinder_ResurrectComa;
            if (def?.description == null)
            {
                return;
            }

            bool nerf = CinderMod.settings != null && CinderMod.Nerf;
            string key = nerf
                ? "Cinder_ResurrectComaExtraNerf"
                : "Cinder_ResurrectComaExtra";
            def.description = def.description.Replace(ExtraToken, key.Translate());
        }
    }
}
