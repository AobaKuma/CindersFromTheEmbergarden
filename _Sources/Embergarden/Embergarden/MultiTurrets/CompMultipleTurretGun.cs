using RimWorld;
using System;
using System.Collections.Generic;
using System.Linq;
using Verse;
using Verse.AI;

namespace Embergarden
{
    public class CompMultipleTurretGun : ThingComp
    {
        public CompProperties_MultipleTurretGun Props => (CompProperties_MultipleTurretGun)this.props;
        public override void PostSpawnSetup(bool respawningAfterLoad)
        {
            base.PostSpawnSetup(respawningAfterLoad);
            if (!respawningAfterLoad)
            {
                Props.subTurrets?.ForEach(t =>
                {
                    if (t == null) return;
                    SubTurret turret = new SubTurret() { ID = t.ID, parent = this.parent };
                    turret.Init(t);
                    turrets.Add(turret);
                });
                
            }
            turrets.RemoveDuplicates((a, b) => a?.ID == b?.ID);
            currentTurret ??= turrets.Count > 0 ? turrets[0]?.ID : null;
            
        }
        public override void CompTick()
        {
            base.CompTick();
            turrets.ForEach(t => t?.Tick());
        }
        public override IEnumerable<Gizmo> CompGetGizmosExtra()
        {
            foreach (Gizmo gizmo in base.CompGetGizmosExtra())
            {
                yield return gizmo;
            }
            if (this.parent is Pawn pawn && pawn.Faction != null && pawn.Faction.IsPlayer)
            {
                SubTurret active = GetCurrentSubTurret();
                if (active != null)
                {
                    yield return active.GetGizmo(this);
                }
            }
            
            yield break;
        }
        internal SubTurret GetCurrentSubTurret()
        {
            if (cachedCurrentTurret != null && cachedCurrentTurret.ID == currentTurret)
            {
                return cachedCurrentTurret;
            }

            SubTurret first = null;
            foreach (SubTurret turret in turrets)
            {
                if (turret == null) continue;
                first ??= turret;
                if (turret.ID == currentTurret)
                {
                    cachedCurrentTurret = turret;
                    return turret;
                }
            }

            SelectTurret(first);
            return first;
        }

        internal void SelectTurret(SubTurret turret)
        {
            currentTurret = turret?.ID;
            cachedCurrentTurret = turret;
        }

        public override IEnumerable<StatDrawEntry> SpecialDisplayStats()
        {
            if (!this.Props.subTurrets.NullOrEmpty())
            {
                foreach (SubTurretProperties t in this.Props.subTurrets)
                {
                    yield return new StatDrawEntry(StatCategoryDefOf.PawnCombat, "Turret".Translate(),t.turret.LabelCap, "Stat_Thing_TurretDesc".Translate(), 5600, null, Gen.YieldSingle<Dialog_InfoCard.Hyperlink>(new Dialog_InfoCard.Hyperlink(t.turret, -1)), false, false);
                }
            }
            yield break;
        }
        public override void PostExposeData()
        {
            base.PostExposeData();
            Scribe_Collections.Look(ref turrets, "turrets", LookMode.Deep);
            Scribe_Values.Look(ref currentTurret,"currentTurrent");
            turrets ??= new List<SubTurret>();
            if (Scribe.mode == LoadSaveMode.PostLoadInit)
            {
                cachedCurrentTurret = null;
                Init();
            }
        }
        
        public override List<PawnRenderNode> CompRenderNodes()
        {
            if (this.parent is Pawn pawn)
            {
                List<PawnRenderNode> list = new List<PawnRenderNode>();

                foreach (SubTurret t in turrets)
                {
                    if (t != null) list.AddRange(t.RenderNodes(pawn));
                }
                return list;
            }
            return base.CompRenderNodes();
        }
        public void Init()
        {
            foreach (var t in turrets)
            {
                if (t == null) continue;
                if (t.parent == null)
                {
                    t.parent = parent;
                }
                t.Init(Props.subTurrets?.Find(
                     p => p != null && p.ID == t.ID));
            }
        }
        public List<SubTurret> turrets = new List<SubTurret>(); 
        public string currentTurret;
        private SubTurret cachedCurrentTurret;
    }
    [StaticConstructorOnStartup]
    public class SubTurret : IAttackTargetSearcher, IExposable
    {
        private const int TargetSearchRetryTicks = 30;
        private const float FallbackTargetSearchRange = 9999f;

        public Thing Thing => this.parent;

        public Verb CurrentEffectiveVerb
        {
            get
            {
                RefreshTurretCachesIfNeeded();
                return cachedPrimaryVerb;
            }
        }

        public CompEquippable GunCompEq
        {
            get
            {
                RefreshTurretCachesIfNeeded();
                return cachedGunCompEq;
            }
        }

        public LocalTargetInfo LastAttackedTarget => this.lastAttackedTarget;

        public int LastAttackTargetTick => this.lastAttackTargetTick;
        private bool CanShoot
        {
            get
            {
                Pawn pawn;
                if ((pawn = (this.parent as Pawn)) != null)
                {
                    if (!pawn.Spawned || pawn.Downed || pawn.Dead || !pawn.Awake())
                    {
                        return false;
                    }
                    if (pawn.stances.stunner.Stunned)
                    {
                        return false;
                    }
                    if (this.TurretDestroyed)
                    {
                        return false;
                    }
                    if (pawn.IsColonyMechPlayerControlled && !this.fireAtWill)
                    {
                        return false;
                    }
                }
                if (!ReferenceEquals(cachedParentForDormant, parent))
                {
                    cachedParentForDormant = parent;
                    cachedCanBeDormant = parent?.TryGetComp<CompCanBeDormant>();
                }
                return cachedCanBeDormant == null || cachedCanBeDormant.Awake;
            }
        }
        private bool WarmingUp
        {
            get
            {
                return this.burstWarmupTicksLeft > 0;
            }
        }
        public bool TurretDestroyed
        {
            get
            {
                Pawn pawn;
                VerbProperties verbProps = CurrentEffectiveVerb?.verbProps;
                return (pawn = (this.parent as Pawn)) != null && verbProps?.linkedBodyPartsGroup != null && verbProps.ensureLinkedBodyPartsGroupAlwaysUsable && PawnCapacityUtility.CalculateNaturalPartsAverageEfficiency(pawn.health.hediffSet, verbProps.linkedBodyPartsGroup) <= 0f;
            }
        }

        public SubTurretProperties TurretProp
        {
            get
            {
                if (turretProp == null && !initAttempted && parent != null)
                {
                    initAttempted = true;
                    parent.TryGetComp<CompMultipleTurretGun>()?.Init();
                }
                return turretProp;
            }
        }

        public void Init(SubTurretProperties prop)
        {
            if (prop == null) return;

            this.turretProp = prop;
            this.turret = this.turret ?? ThingMaker.MakeThing(prop.turret, null);
            this.UpdateGunVerbs();
        }

        private void RefreshTurretCachesIfNeeded()
        {
            if (ReferenceEquals(cachedTurretForComps, turret) && cachedGunCompEq != null) return;

            cachedTurretForComps = turret;
            cachedGunCompEq = turret?.TryGetComp<CompEquippable>();
            cachedPrimaryVerb = cachedGunCompEq?.PrimaryVerb;
        }

        private void UpdateGunVerbs()
        {
            CompEquippable gunComp = GunCompEq;
            List<Verb> allVerbs = gunComp?.AllVerbs;
            if (allVerbs == null) return;

            for (int i = 0; i < allVerbs.Count; i++)
            {
                Verb verb = allVerbs[i];
                verb.caster = this.parent;
                if (verb.verbProps != null)
                {
                    VerbProperties clonedProps = verb.verbProps.MemberwiseClone();
                    clonedProps.warmupTime = 0f;
                    verb.verbProps = clonedProps;
                }
                verb.castCompleteCallback = delegate ()
                {
                    this.burstCooldownTicksLeft = this.CurrentEffectiveVerb.verbProps.defaultCooldownTime.SecondsToTicks();
                };
            }
            cachedPrimaryVerb = gunComp.PrimaryVerb;
        }
        public void Tick()
        {
            SubTurretProperties properties = TurretProp;
            Verb effectiveVerb = CurrentEffectiveVerb;
            if (properties == null || parent == null || effectiveVerb?.verbProps == null || !CanShoot)
            {
                return;
            }

            if (CheckTarget())
            {
                this.curRotation = (this.currentTarget.Cell.ToVector3Shifted() - this.parent.DrawPos).AngleFlat() + properties.angleOffset;
            }
            else
            {
                this.curRotation = properties.angleOffset + properties.IdleAngleOffset + parent.Rotation.AsAngle;
            }

            effectiveVerb.VerbTick();
            effectiveVerb = CurrentEffectiveVerb;
            if (effectiveVerb == null || effectiveVerb.state == VerbState.Bursting) return;

            if (WarmingUp)
            {
                TickWarmup(effectiveVerb);
                return;
            }

            TickCooldown(properties);
        }

        private void TickWarmup(Verb effectiveVerb)
        {
            this.burstWarmupTicksLeft--;
            if (this.burstWarmupTicksLeft != 0) return;

            effectiveVerb.TryStartCastOn(this.currentTarget, this.currentTarget, false, true, false, true);
            this.lastAttackTargetTick = Find.TickManager.TicksGame;
            this.lastAttackedTarget = this.currentTarget;
        }

        private void TickCooldown(SubTurretProperties properties)
        {
            if (this.burstCooldownTicksLeft > 0) this.burstCooldownTicksLeft--;
            if (this.burstCooldownTicksLeft > 0 || !this.parent.IsHashIntervalTick(10)) return;

            bool autoSearch = properties.autoAttack && !this.forcedTarget.IsValid;
            if ((!autoSearch || TryKeepAutoTarget()) && this.currentTarget.IsValid)
            {
                this.burstWarmupTicksLeft = properties.warmingTime.SecondsToTicks();
                return;
            }

            this.ResetCurrentTarget();
        }

        private bool TryKeepAutoTarget()
        {
            int now = Find.TickManager.TicksGame;
            bool shootable = this.HasShootableCurrentTarget();
            if (!shootable && now >= this.nextTargetSearchTick)
            {
                float maxRange = GetMaxSearchRange();
                this.currentTarget = (Thing)AttackTargetFinder.BestShootTargetFromCurrentPosition(this, TargetScanFlags.NeedThreat | TargetScanFlags.NeedAutoTargetable, null, 0f, maxRange);
                shootable = this.HasShootableCurrentTarget();
                this.nextTargetSearchTick = now + (shootable ? 0 : TargetSearchRetryTicks);
            }
            return shootable;
        }
        private float GetMaxSearchRange()
        {
            Verb effectiveVerb = CurrentEffectiveVerb;
            VerbProperties verbProps = effectiveVerb?.verbProps;
            if (verbProps == null) return FallbackTargetSearchRange;

            float maxRange = verbProps.range;
            float effectiveRange = effectiveVerb.EffectiveRange;
            if (effectiveRange > maxRange) maxRange = effectiveRange;
            return maxRange <= 0f ? FallbackTargetSearchRange : maxRange;
        }

        private bool CheckTarget()
        {
            if (!currentTarget.IsValid )
            {
                this.forcedTarget = LocalTargetInfo.Invalid;
                return false;
            }
            if (this.currentTarget.ThingDestroyed || (currentTarget.TryGetPawn(out var p) && p.DeadOrDowned))
            {
                this.currentTarget = LocalTargetInfo.Invalid;
                return false;
            }

            return true;
        }

        private bool HasShootableCurrentTarget()
        {
            if (!this.currentTarget.IsValid)
            {
                return false;
            }

            Thing target = this.currentTarget.Thing;
            Thing owner = this.parent;
            if (target == null || owner == null || target.Destroyed || !target.Spawned || target.Map != owner.Map)
            {
                return false;
            }
            if (!target.HostileTo(owner))
            {
                return false;
            }
            if (target is IAttackTarget attackTarget && !AttackTargetFinder.IsAutoTargetable(attackTarget))
            {
                return false;
            }
            if (owner.Faction == Faction.OfPlayer)
            {
                if (target.def.size.x == 1 && target.def.size.z == 1)
                {
                    if (target.Position.Fogged(target.Map))
                    {
                        return false;
                    }
                }
                else
                {
                    bool anyVisible = false;
                    foreach (IntVec3 cell in target.OccupiedRect())
                    {
                        if (!cell.Fogged(target.Map))
                        {
                            anyVisible = true;
                            break;
                        }
                    }
                    if (!anyVisible)
                    {
                        return false;
                    }
                }
            }

            Verb verb = this.CurrentEffectiveVerb;
            return verb != null && verb.CanHitTarget(this.currentTarget);
        }

        private void ResetCurrentTarget()
        {
            this.currentTarget = LocalTargetInfo.Invalid;
            this.burstWarmupTicksLeft = 0;
        }
        public List<PawnRenderNode> RenderNodes(Pawn pawn)
        {
            List<PawnRenderNode> result = new List<PawnRenderNode>();
            TurretProp?.renderNodeProperties?.ForEach(p =>
            {
                PawnRenderNode_SubTurretGun pawnRenderNode_TurretGun = (PawnRenderNode_SubTurretGun)Activator.CreateInstance(p.nodeClass, new object[]
                {
                        pawn,
                        p,
                        pawn.Drawer.renderer.renderTree
                });
                pawnRenderNode_TurretGun.subturret = this;
                result.Add(pawnRenderNode_TurretGun);
            });
            return result;
        }
        public void SwitchAutoFire()
        {
            this.fireAtWill = !this.fireAtWill;
        }

        public void Targetting()
        {
            Verb verb = CurrentEffectiveVerb;
            if (verb?.verbProps == null) return;

            var tar = Find.Targeter;
            
            tar.BeginTargeting(verb.targetParams,(t) => { this.forcedTarget = t; this.currentTarget = t; });
        }

        public void ClearTarget()
        {
            this.forcedTarget = LocalTargetInfo.Invalid;
            this.currentTarget = LocalTargetInfo.Invalid;
        }
        //

        internal SubturretGizmo GetGizmo(CompMultipleTurretGun comp)
        {
            if (cachedGizmo == null || !ReferenceEquals(cachedGizmo.Comp, comp))
            {
                cachedGizmo = new SubturretGizmo(comp, this);
            }
            return cachedGizmo;
        }

        public void ExposeData()
        {
            Scribe_Values.Look(ref this.ID, "ID");

            Scribe_References.Look(ref this.parent, "parent");
            Scribe_Deep.Look(ref this.turret, "turret");

            Scribe_Values.Look<int>(ref this.burstCooldownTicksLeft, "burstCooldownTicksLeft", 0, false);
            Scribe_Values.Look<int>(ref this.burstWarmupTicksLeft, "burstWarmupTicksLeft", 0, false);
            Scribe_TargetInfo.Look(ref this.forcedTarget, "forcedTarget");
            Scribe_TargetInfo.Look(ref this.currentTarget, "currentTarget");

            Scribe_Values.Look<bool>(ref this.fireAtWill, "fireAtWill", true, false);
            if (Scribe.mode == LoadSaveMode.PostLoadInit)
            {
                cachedTurretForComps = null;
                cachedGunCompEq = null;
                cachedPrimaryVerb = null;
                cachedParentForDormant = null;
                cachedCanBeDormant = null;
                cachedGizmo = null;
                initAttempted = false;
            }

        }
        [NoTranslate]
        public string ID = "null";

        public Thing parent;
        public Thing turret;

        protected int burstCooldownTicksLeft;
        protected int burstWarmupTicksLeft;
        public LocalTargetInfo forcedTarget = LocalTargetInfo.Invalid;
        protected LocalTargetInfo currentTarget = LocalTargetInfo.Invalid;

        public bool fireAtWill = true;
        private LocalTargetInfo lastAttackedTarget = LocalTargetInfo.Invalid;
        private int lastAttackTargetTick;
        private int nextTargetSearchTick;
        private SubTurretProperties turretProp;
        private bool initAttempted;
        private Thing cachedTurretForComps;
        private CompEquippable cachedGunCompEq;
        private Verb cachedPrimaryVerb;
        private Thing cachedParentForDormant;
        private CompCanBeDormant cachedCanBeDormant;
        private SubturretGizmo cachedGizmo;

        public float curRotation;
    }
}
