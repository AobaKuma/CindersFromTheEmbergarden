using System.Globalization;
using System.Linq;
using RimWorld;
using Verse;

namespace Embergarden
{
    /// <summary>
    /// Keeps the Scorched Veil descriptions' displayed threshold in sync with
    /// CompProperties_ActiveDefenseDevice.threshold in the XML definitions.
    /// </summary>
    [StaticConstructorOnStartup]
    internal static class ScorchedVeilDescriptionSync
    {
        private const string ThresholdToken = "{Cinder_ScorchedVeilThreshold}";

        static ScorchedVeilDescriptionSync()
        {
            ThingDef device = DefDatabase<ThingDef>.GetNamedSilentFail("Cinder_ScorchedVeilDevice");
            CompProperties_ActiveDefenseDevice props = device?.comps?
                .OfType<CompProperties_ActiveDefenseDevice>()
                .FirstOrDefault();
            if (props == null)
            {
                return;
            }

            string threshold = props.threshold.ToString("0.##", CultureInfo.InvariantCulture);
            ReplaceToken(device, threshold);

            AbilityDef ability = DefDatabase<AbilityDef>.GetNamedSilentFail("Cinder_ScorchedVeil");
            ReplaceToken(ability, threshold);
        }

        private static void ReplaceToken(Def def, string threshold)
        {
            if (def?.description == null)
            {
                return;
            }

            def.description = def.description.Replace(ThresholdToken, threshold);
        }
    }
}
