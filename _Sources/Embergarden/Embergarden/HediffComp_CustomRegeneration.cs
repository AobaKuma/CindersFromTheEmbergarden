using RimWorld;
using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using System.Threading.Tasks;
using UnityEngine;
using Verse;

namespace Embergarden
{
    public class HediffComp_Regen : HediffComp
    {
        static List<Hediff> hediffsToHeal = [];
        static List<BodyPartRecord> ignoreParts = [];
        HediffCompProperties_Regen Props => base.props as HediffCompProperties_Regen;

        float healPerDay => Unlocked
            ? (SerumUses > 0
                ? CinderSerumUtility.RegenerationPerDay(Props.healPerDayUnlocked, SerumUses)
                : Props.healPerDayUnlocked)
            : Props.healPerDay;

        float healPerCycle => healPerDay * Props.checkInterval / 60000;

        public bool Unlocked = false;

        public int SerumUses;

        private bool comaUnlockApplied;
        private bool preComaUnlocked;

        public override void CompExposeData()
        {
            base.CompExposeData();
            Scribe_Values.Look(ref Unlocked, "Unlocked");
            Scribe_Values.Look(ref SerumUses, "serumUses", 0);
            Scribe_Values.Look(ref comaUnlockApplied, "comaUnlockApplied");
            Scribe_Values.Look(ref preComaUnlocked, "preComaUnlocked");
        }

        public override void CompPostPostAdd(DamageInfo? dinfo)
        {
            base.CompPostPostAdd(dinfo);
            if (Pawn?.health?.hediffSet != null &&
                Pawn.health.hediffSet.HasHediff(Cider_DefOf.Cinder_ResurrectComa))
            {
                ApplyComaUnlock();
            }
            else if (comaUnlockApplied)
            {
                ReleaseComaUnlock();
            }
        }

        public void ApplyComaUnlock()
        {
            if (comaUnlockApplied)
            {
                return;
            }

            preComaUnlocked = Unlocked;
            comaUnlockApplied = true;
            Unlocked = true;
        }

        public void ReleaseComaUnlock()
        {
            if (!comaUnlockApplied)
            {
                return;
            }

            Unlocked = preComaUnlocked;
            comaUnlockApplied = false;
        }

        public override void CompPostTick(ref float severityAdjustment)
        {
            if (comaUnlockApplied && Pawn != null && Pawn.IsHashIntervalTick(60) &&
                (Pawn.health?.hediffSet == null || !Pawn.health.hediffSet.HasHediff(Cider_DefOf.Cinder_ResurrectComa)))
            {
                ReleaseComaUnlock();
            }

            if (Pawn.IsHashIntervalTick(Props.checkInterval))
            {
                hediffsToHeal.Clear();
                ignoreParts.Clear();
                bool eyeRegenInhibit = false;
                foreach (Hediff hediff in Pawn.health.hediffSet.hediffs.InRandomOrder())
                {
                    if (hediff is Hediff_AddedPart)
                    {
                        foreach (var child in hediff.Part.GetPartAndAllChildParts())
                        {
                            ignoreParts.Add(child);
                        }
                    }
                    if (hediff.def == Cider_DefOf.Cinder_EyeRegenInhibited)
                    {
                        eyeRegenInhibit = true;
                        continue;
                    }
                    if (hediff is Hediff_Injury)
                    {
                        hediffsToHeal.Add(hediff);
                        continue;
                    }
                    if (hediff is Hediff_MissingPart missingPart && Pawn.health.hediffSet.GetMissingPartFor(missingPart.Part.parent) == null && !Pawn.health.hediffSet.GetInjuredParts().Contains(missingPart.Part.parent))
                    {
                        hediffsToHeal.Add(hediff);
                    }
                }
                if (hediffsToHeal.Any())
                {
                    float heals = healPerCycle;
                    int count = hediffsToHeal.Count;
                    foreach (var hediffToHeal in hediffsToHeal)
                    {
                        if (heals <= 0) break;
                        if (hediffToHeal is Hediff_Injury)
                        {
                            float actualHeal = Math.Min(heals / count, hediffToHeal.Severity);
                            hediffToHeal.Severity -= actualHeal;
                            if (hediffToHeal.Severity <= 0)
                            {
                                Pawn.health.RemoveHediff(hediffToHeal);
                            }
                            heals -= actualHeal;
                            count--;
                            continue;
                        }
                        //Regen non-missing eyes even when inhibited
                        if (eyeRegenInhibit && hediffToHeal.Part.def.tags.Contains(BodyPartTagDefOf.SightSource)) continue;
                        if (hediffToHeal is Hediff_MissingPart missingPart)
                        {
                            if (ignoreParts.Contains(missingPart.Part)) continue;
                            if (CannotRegenPart(missingPart.Part)) continue;
                            float severity = missingPart.Part.def.GetMaxHealth(Pawn);
                            float actualHeal = heals / count;
                            if (actualHeal < severity)
                            {
                                var part = missingPart.Part;
                                Hediff replacing = HediffMaker.MakeHediff(missingPart.lastInjury ?? HediffDefOf.Cut, Pawn, part);
                                Pawn.health.RemoveHediff(hediffToHeal);
                                Pawn.health.AddHediff(replacing, part);
                                replacing.Severity = severity - actualHeal;
                                heals -= actualHeal;
                            }
                            else
                            {
                                heals -= severity;
                                Pawn.health.RemoveHediff(hediffToHeal);
                            }
                        }
                    }
                }
            }
        }

        bool CannotRegenPart(BodyPartRecord part)
        {
            if (Unlocked) return false;
            if (part.def.hitPoints <= Props.maxPartHpForLocked) return false;
            return true;
        }


        public override string CompLabelPrefix => Unlocked ? Props.unlockedString : null;
        public override string CompLabelInBracketsExtra => "Cinder_Regen_HPPerDay".Translate(healPerDay).ToString();
    }

    public class HediffCompProperties_Regen : HediffCompProperties
    {
        public int checkInterval = 600;

        public float healPerDay = 1;

        public float healPerDayUnlocked = 10;

        public int maxPartHpForLocked = 10;

        [MustTranslate]
        public string unlockedString;

        public HediffCompProperties_Regen()
        {
            compClass = typeof(HediffComp_Regen);
        }
    }

    public class IngestionOutcomeDoer_UnlockRegenLimit : IngestionOutcomeDoer
    {
        protected override void DoIngestionOutcomeSpecial(Pawn pawn, Thing ingested, int ingestedCount)
        {
            foreach (var hediff in pawn.health.hediffSet.GetHediffComps<HediffComp_Regen>())
            {
                hediff.Unlocked = true;
            }
        }
    }
}
