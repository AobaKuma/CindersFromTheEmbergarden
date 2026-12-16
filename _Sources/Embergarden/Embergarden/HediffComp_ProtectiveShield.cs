using RimWorld;
using System;
using System.Collections.Generic;
using System.Linq;
using UnityEngine;
using Verse;
using Verse.AI;

namespace Embergarden
{
    public class HediffComp_PreApplyDamage : HediffComp
    {
        public override void CompPostMake()
        {
            base.CompPostMake();
            AddPawnComp();
        }
        public override void CompExposeData()
        {
            base.CompExposeData();
            if (Scribe.mode == LoadSaveMode.PostLoadInit)
            {
                AddPawnComp();
            }
        }
        public void AddPawnComp()
        {
            if (!parent.pawn.TryGetComp<Comp_PreApplyDamage>(out var _))
            {
                parent.pawn.AllComps.Add(new Comp_PreApplyDamage() { parent = parent.pawn });
            }
        }
        public virtual int AbsorbPriority => 0;
        public virtual void PreApplyDamage(ref DamageInfo dinfo, out bool absorbed)
        {
            absorbed = false;
        }
    }
    public class HediffComp_ProtectiveShield : HediffComp_PreApplyDamage
    {
        public float DurablePercent => Hitpoints / MaxHitpoints;
        public virtual float MaxHitpoints => maxHitpoints == 0 ? maxHitpoints = (int)(Props.hitpoints * parent.pawn.BodySize) : maxHitpoints;
        public virtual string BarLabel => $"{Hitpoints:F1} / {MaxHitpoints}";
        public float Hitpoints
        {
            get { return hitpoints; }
            set
            {
                if (value > MaxHitpoints) value = MaxHitpoints;
                if (value < 0f) value = 0f;
                hitpoints = value;
                parent.Severity = DurablePercent;
            }
        }
        private int maxHitpoints;
        private float hitpoints;
        public HediffCompProperties_ProtectiveShield Props
        {
            get
            {
                return (HediffCompProperties_ProtectiveShield)props;
            }
        }
        protected virtual void OnDepleted()
        {
            parent.pawn.health.RemoveHediff(parent);
        }

        public override void PreApplyDamage(ref DamageInfo dinfo, out bool absorbed)
        {
            base.PreApplyDamage(ref dinfo, out absorbed);

            if (Hitpoints <= 0f)
            {
                absorbed = false;
                return;
            }

            if (!dinfo.Def.harmsHealth)
            {
                absorbed = true;
                return;
            }

            if (Hitpoints > 0)
            {
                var dmg = dinfo.Amount;
                var dmgReduced = dmg - Hitpoints;
                if (dmgReduced <= 0)
                {
                    absorbed = true;
                    dmgReduced = 0;
                }
                dinfo.SetAmount(dmgReduced);
                Hitpoints -= dmg;
                if (parent.pawn.Spawned)
                {
                    Props.effectOnDamaged?.SpawnMaintained(parent.pawn.Position, parent.pawn.MapHeld, 0.2f);
                    FilthMaker.TryMakeFilth(GenAdjFast.AdjacentCells8Way(parent.pawn.Position).RandomElement().ClampInsideMap(parent.pawn.MapHeld), parent.pawn.MapHeld, Props.filthOnDamaged);
                }
            }
            if (Hitpoints <= 0)
            {
                Hitpoints = 0;
                //Messages.Message("Embergarden_AddonBroken".Translate(), new LookTargets(parent.pawn.PositionHeld, parent.pawn.MapHeld), MessageTypeDefOf.NeutralEvent);
                OnDepleted();
            }

        }
        public override IEnumerable<Gizmo> CompGetGizmos()
        {
            if (base.CompGetGizmos() != null)
            {
                foreach (Gizmo item in base.CompGetGizmos())
                {
                    yield return item;
                }
            }

            foreach (Gizmo gizmo in GetGizmos())
            {
                yield return gizmo;
            }
        }
        private IEnumerable<Gizmo> GetGizmos()
        {
            if ((parent.pawn.Faction == Faction.OfPlayer || (parent.pawn.RaceProps.IsMechanoid)) && Find.Selector.SingleSelectedThing == parent.pawn)
            {
                Gizmo_AttachmentShieldStatus gizmo_Shield = new Gizmo_AttachmentShieldStatus
                {
                    shield = this
                };
                yield return gizmo_Shield;
            }
        }
        public override void CompExposeData()
        {
            base.CompExposeData();
            Scribe_Values.Look(ref hitpoints, "hitpoints");
        }
        public override void CompPostMake()
        {
            base.CompPostMake();
            hitpoints = Props.hitpoints;
        }

        public override void CompPostMerged(Hediff other)
        {
            base.CompPostMerged(other);
            Hitpoints += other.TryGetComp<HediffComp_ProtectiveShield>().Hitpoints;
        }
    }
    public class HediffCompProperties_ProtectiveShield : HediffCompProperties
    {
        public ThingDef filthOnDamaged;
        public EffecterDef effectOnDamaged;
        public int hitpoints;
        public HediffCompProperties_ProtectiveShield()
        {
            compClass = typeof(HediffComp_ProtectiveShield);
        }
    }

    public class Comp_PreApplyDamage : ThingComp
    {
        public IEnumerable<HediffComp_PreApplyDamage> HediffsPreApplyDamage => ((Pawn)parent)?.health.hediffSet.GetHediffComps<HediffComp_PreApplyDamage>();
        public override void PostPreApplyDamage(ref DamageInfo dinfo, out bool absorbed)
        {
            base.PostPreApplyDamage(ref dinfo, out absorbed);
            var comps = new List<HediffComp_PreApplyDamage>();
            foreach (var h in HediffsPreApplyDamage)
            {
                if (h != null) comps.Add(h);
            }
            comps.Sort((a, b) => b.AbsorbPriority.CompareTo(a.AbsorbPriority));
            for (int i = 0; i < comps.Count; i++)
            {
                comps[i].PreApplyDamage(ref dinfo, out bool compAbsorbed);
                if (compAbsorbed)
                {
                    absorbed = true;
                    return;
                }
            }
        }
        public override void PostExposeData()
        {
            base.PostExposeData();
            //Scribe_Collections.Look(ref hediffs, "hediffs", LookMode.Reference);

        }
        //public List<HediffComp_PreApplyDamage> hediffs;
    }
}
