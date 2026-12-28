using System.Collections.Generic;
using RimWorld;
using Verse;

namespace Embergarden
{
    public class CompAddHediff : ThingComp
    {
        CompProperties_AddHediff Props => props as CompProperties_AddHediff;

        public override void PostPostMake()
        {
            base.PostPostMake();
            TryRegenHediff();
        }

        public override void PostSpawnSetup(bool respawningAfterLoad)
        {
            base.PostSpawnSetup(respawningAfterLoad);
            TryRegenHediff();
            GrantAbilities();
        }

        public override void PostExposeData()
        {
            base.PostExposeData();
            if (Scribe.mode == LoadSaveMode.PostLoadInit && Props.unlockedHediffs != null
                && parent is Pawn pawn && CanApplyTo(pawn))
                UnlockRegeneration(pawn);
        }

        protected void TryRegenHediff()
        {
            if (parent is not Pawn pawn || !CanApplyTo(pawn)) return;

            foreach (var def in Props.hediffDefs)
            {
                if (!pawn.health.hediffSet.HasHediff(def)) pawn.health.AddHediff(def);
            }

            UnlockRegeneration(pawn);
        }

        private bool CanApplyTo(Pawn pawn) => pawn.health != null && !Props.skipPawnKindDefs.Contains(pawn.kindDef);

        private void GrantAbilities()
        {
            if (parent is not Pawn pawn || !CanApplyTo(pawn) || pawn.abilities == null ||
                Props.grantedAbilities.NullOrEmpty())
            {
                return;
            }

            bool changed = false;
            for (int i = Props.grantedAbilities.Count - 1; i >= 0; i--)
            {
                AbilityDef def = Props.grantedAbilities[i];
                if (def == null) continue;

                if (pawn.abilities.GetAbility(def) == null)
                {
                    pawn.abilities.GainAbility(def);
                    changed = true;
                }

                int index = pawn.abilities.abilities.FindIndex(a => a.def == def);
                if (index > 0)
                {
                    Ability ability = pawn.abilities.abilities[index];
                    pawn.abilities.abilities.RemoveAt(index);
                    pawn.abilities.abilities.Insert(0, ability);
                    changed = true;
                }
            }

            if (changed)
            {
                pawn.abilities.Notify_TemporaryAbilitiesChanged();
            }
        }

        private void UnlockRegeneration(Pawn pawn)
        {
            if (Props.unlockedHediffs == null) return;

            foreach (var def in Props.unlockedHediffs)
            {
                var regen = pawn.health.hediffSet.GetFirstHediffOfDef(def)?.TryGetComp<HediffComp_Regen>();
                if (regen != null) regen.Unlocked = true;
            }
        }
    }

    public class CompProperties_AddHediff : CompProperties
    {
        public CompProperties_AddHediff()
        {
            compClass = typeof(CompAddHediff);
        }

        public List<HediffDef> hediffDefs = new List<HediffDef>();

        public List<HediffDef> unlockedHediffs;

        public List<AbilityDef> grantedAbilities = new List<AbilityDef>();

        public List<PawnKindDef> skipPawnKindDefs = new List<PawnKindDef>();
    }
}
