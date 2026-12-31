using System.Text.RegularExpressions;
using RimWorld;
using UnityEngine;
using Verse;

namespace Embergarden
{
    internal static class CinderCradleFactionUtility
    {
        internal const string FactionDefName = "Cinder_ESDSP";

        internal static Faction GetFaction()
        {
            FactionDef def = DefDatabase<FactionDef>.GetNamed(FactionDefName, false);
            return def == null ? null : Find.FactionManager.FirstFactionOfDef(def);
        }

        internal static string GetDisplayName()
        {
            Faction faction = GetFaction();
            return faction != null
                ? faction.Name.CapitalizeFirst()
                : "Cinder_CradleName".Translate().ToString();
        }

        internal static DiaOption MakeViewOption()
        {
            Faction faction = GetFaction();
            if (faction == null)
            {
                return null;
            }

            string name = faction.Name.CapitalizeFirst()
                .Colorize(new Color(0.90f, 0.76f, 0.42f));
            DiaOption option = new DiaOption(
                "Cinder_ViewCradleFaction".Translate(name).ToString());
            option.action = delegate
            {
                Find.WindowStack.Add(new Dialog_InfoCard(faction));
            };
            return option;
        }

        // Existing saves already contain the resolved declaration title/body.
        // Only replace names inside the quoted Cradle references; the player's
        // own faction name is not quoted in those documents.
        internal static string ReplaceQuotedCradleName(string text, string newName)
        {
            if (text.NullOrEmpty())
            {
                return text;
            }

            return Regex.Replace(text, "“[^”]*”", match =>
            {
                string value = match.Value;
                value = value.Replace("摇篮", newName)
                    .Replace("搖籃", newName)
                    .Replace("Cradle", newName);
                return value;
            });
        }
    }
}
