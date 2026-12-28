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
        private static readonly IntVec3[] AdjacentOffsets8Way =
        {
            new IntVec3(0, 0, 1),
            new IntVec3(1, 0, 0),
            new IntVec3(0, 0, -1),
            new IntVec3(-1, 0, 0),
            new IntVec3(1, 0, -1),
            new IntVec3(1, 0, 1),
            new IntVec3(-1, 0, 1),
            new IntVec3(-1, 0, -1)
        };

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
                if (parent.pawn.Spawned) PlayDamageEffects();
            }
            if (Hitpoints <= 0)
            {
                Hitpoints = 0;
                //Messages.Message("Embergarden_AddonBroken".Translate(), new LookTargets(parent.pawn.PositionHeld, parent.pawn.MapHeld), MessageTypeDefOf.NeutralEvent);
                OnDepleted();
            }

        }
        private void PlayDamageEffects()
        {
            Map mapHeld = parent.pawn.MapHeld;
            if (mapHeld == null) return;

            Props.effectOnDamaged?.SpawnMaintained(parent.pawn.Position, mapHeld, 0.2f);
            if (Props.filthOnDamaged != null)
            {
                IntVec3 offset = AdjacentOffsets8Way[Rand.Range(0, AdjacentOffsets8Way.Length)];
                FilthMaker.TryMakeFilth((parent.pawn.Position + offset).ClampInsideMap(mapHeld), mapHeld, Props.filthOnDamaged);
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
        private const int InsertionSortLimit = 16;
        [ThreadStatic]
        private static List<HediffComp_PreApplyDamage> availableDamageSnapshot;

        public IEnumerable<HediffComp_PreApplyDamage> HediffsPreApplyDamage => ((Pawn)parent)?.health.hediffSet.GetHediffComps<HediffComp_PreApplyDamage>();
        public override void PostPreApplyDamage(ref DamageInfo dinfo, out bool absorbed)
        {
            base.PostPreApplyDamage(ref dinfo, out absorbed);
            List<Hediff> hediffs = (parent as Pawn)?.health?.hediffSet?.hediffs;
            if (hediffs == null) return;

            DamageBand band = FindDamageBand(hediffs);
            if (band.Count == 0) return;

            if (band.Total > 2)
            {
                absorbed |= ApplyDamageSnapshot(hediffs, band, ref dinfo);
                return;
            }

            band.First.PreApplyDamage(ref dinfo, out bool compAbsorbed);
            if (!compAbsorbed && band.Second != null)
            {
                band.Second.PreApplyDamage(ref dinfo, out compAbsorbed);
            }
            absorbed |= compAbsorbed;
        }

        private static DamageBand FindDamageBand(List<Hediff> hediffs)
        {
            DamageBand band = default;
            for (int i = 0; i < hediffs.Count; i++)
            {
                List<HediffComp> comps = (hediffs[i] as HediffWithComps)?.comps;
                if (comps == null) continue;

                for (int j = 0; j < comps.Count; j++)
                {
                    if (comps[j] is HediffComp_PreApplyDamage comp)
                    {
                        band.Add(comp, comp.AbsorbPriority);
                    }
                }
            }
            return band;
        }

        // 保留受击前的组件快照
        private static bool ApplyDamageSnapshot(List<Hediff> hediffs, DamageBand band, ref DamageInfo dinfo)
        {
            var comps = availableDamageSnapshot ?? new List<HediffComp_PreApplyDamage>(band.Total);
            availableDamageSnapshot = null;
            try
            {
                for (int i = 0; i < hediffs.Count; i++)
                {
                    List<HediffComp> hediffComps = (hediffs[i] as HediffWithComps)?.comps;
                    if (hediffComps == null) continue;

                    for (int j = 0; j < hediffComps.Count; j++)
                    {
                        if (hediffComps[j] is HediffComp_PreApplyDamage comp) comps.Add(comp);
                    }
                }
                if (band.HasLower || band.Total > InsertionSortLimit)
                {
                    comps.Sort((a, b) => b.AbsorbPriority.CompareTo(a.AbsorbPriority));
                }
                return ApplyDamage(comps, ref dinfo);
            }
            finally
            {
                comps.Clear();
                availableDamageSnapshot = comps;
            }
        }

        private static bool ApplyDamage(List<HediffComp_PreApplyDamage> comps, ref DamageInfo dinfo)
        {
            for (int i = 0; i < comps.Count; i++)
            {
                comps[i].PreApplyDamage(ref dinfo, out bool absorbed);
                if (absorbed) return true;
            }
            return false;
        }

        private struct DamageBand
        {
            public HediffComp_PreApplyDamage First;
            public HediffComp_PreApplyDamage Second;
            public int Count;
            public int Total;
            public int Priority;
            public bool HasLower;

            public void Add(HediffComp_PreApplyDamage comp, int priority)
            {
                Total++;
                if (Count == 0 || priority > Priority)
                {
                    HasLower |= Count > 0;
                    Priority = priority;
                    Second = First;
                    First = comp;
                    Count = 1;
                }
                else if (priority == Priority)
                {
                    if (Count == 1) Second = comp;
                    Count++;
                }
                else
                {
                    if (Total == 2) Second = comp;
                    HasLower = true;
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
