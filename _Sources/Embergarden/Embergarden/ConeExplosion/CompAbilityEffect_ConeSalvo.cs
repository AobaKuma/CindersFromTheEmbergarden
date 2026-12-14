using System.Collections.Generic;
using System;
using RimWorld;
using UnityEngine;
using Verse;

namespace Embergarden
{
    public class CompProperties_AbilityConeSalvo : CompProperties_AbilityEffect
    {
        public List<ExplosiveExtension> stages;
        public int ticksBetweenStages = 48;
        public int tentacleGrowTicks = 36;
        public int tentacleRetractTicks = 18;

        public CompProperties_AbilityConeSalvo()
        {
            compClass = typeof(CompAbilityEffect_ConeSalvo);
        }
    }

    public class CompAbilityEffect_ConeSalvo : CompAbilityEffect
    {
        private new CompProperties_AbilityConeSalvo Props => (CompProperties_AbilityConeSalvo)props;
        private int nextStage = -1;
        private int nextStageTick;
        private IntVec3 origin;
        private IntVec3 aim;
        private Map castMap;
        private ThingDef weaponDef;
        private float tentaclePhase;
        private int tentacleStartTick;
        private int tentacleRetractStartTick = -1;
        private bool tentacleRetracting;
        private bool tentaclesPlanted;
        private bool tentacleWarmingUp;
        private float tentacleRetractProgress = 1f;
        private float tentacleRetractDeploymentTime = -1f;

        public override bool CanCast => nextStage < 0 && !tentacleRetracting;

        public override bool Valid(LocalTargetInfo target, bool throwMessages = false)
        {
            return target.Cell != parent.pawn.Position && base.Valid(target, throwMessages);
        }

        public override void DrawEffectPreview(LocalTargetInfo target)
        {
            IntVec3 center = parent.pawn.Position;
            if (target.Cell == center) return;
            Vector3 axis = (target.Cell - center).ToVector3().normalized;
            foreach (ExplosiveExtension stage in Props.stages)
                GenDraw.DrawFieldEdges(ConeExplosionUtility.CellsInCone(
                    center, parent.pawn.Map, axis, stage.range, stage.coneWidth));
        }

        public override void Apply(LocalTargetInfo target, LocalTargetInfo dest)
        {
            base.Apply(target, dest);
            // Reuse the four arms already deploying during this verb's native aiming stance.
            if (!tentacleWarmingUp || castMap != parent.pawn.Map || origin != parent.pawn.Position)
                BeginTentacles();
            tentacleWarmingUp = false;
            aim = target.Cell;
            weaponDef = parent.pawn.equipment.Primary.def;
            nextStage = 0;
            // Fast aiming pawns and instant casts still finish planting before the first shot.
            nextStageTick = Mathf.Max(Find.TickManager.TicksGame,
                tentacleStartTick + Mathf.Max(1, Props.tentacleGrowTicks));
            HoldFacing();
        }

        private void BeginTentacles()
        {
            origin = parent.pawn.Position;
            castMap = parent.pawn.Map;
            tentaclePhase = Rand.Range(0f, 90f);
            tentacleStartTick = Find.TickManager.TicksGame;
            tentacleRetractStartTick = -1;
            tentacleRetracting = false;
            tentaclesPlanted = false;
            tentacleRetractProgress = 1f;
            tentacleRetractDeploymentTime = -1f;
        }

        private void BeginRetraction(bool cancelled = false)
        {
            int elapsed = Find.TickManager.TicksGame - tentacleStartTick;
            tentacleRetractProgress = cancelled ? DeploymentProgress(elapsed) : 1f;
            tentacleRetractDeploymentTime = cancelled
                ? (float)elapsed / Mathf.Max(1, Props.tentacleGrowTicks) : -1f;
            tentacleWarmingUp = false;
            tentacleRetracting = true;
            tentacleRetractStartTick = Find.TickManager.TicksGame;
        }

        private void UpdateDeployment()
        {
            int elapsed = Find.TickManager.TicksGame - tentacleStartTick;
            float deploymentTime = (float)elapsed / Mathf.Max(1, Props.tentacleGrowTicks);
            UpdateTentacles(DeploymentProgress(elapsed), deploymentTime);
            if (!tentaclesPlanted && elapsed >= Mathf.Max(1, Props.tentacleGrowTicks))
            {
                // A single impact burst for this cast, not one per shot or animation tick.
                tentaclesPlanted = true;
                EmitTentaclePlantDust();
            }
        }

        public override void CompTick()
        {
            if (nextStage >= 0)
            {
                HoldFacing();
                parent.pawn.pather.StopDead();
                UpdateDeployment();
                if (Find.TickManager.TicksGame >= nextStageTick)
                    FireStage();
                return;
            }

            Pawn pawn = parent.pawn;
            bool warmingUp = pawn.Spawned && pawn.stances.curStance is Stance_Warmup warmup
                && warmup.verb == parent.verb;
            if (tentacleWarmingUp && (!warmingUp || castMap != pawn.Map || origin != pawn.Position))
                BeginRetraction(cancelled: true);
            if (warmingUp && !tentacleRetracting)
            {
                if (!tentacleWarmingUp)
                {
                    BeginTentacles();
                    tentacleWarmingUp = true;
                }
                // Do not replace Stance_Warmup: the native verb owns aiming and activation.
                UpdateDeployment();
                return;
            }

            if (tentacleRetracting)
            {
                int elapsed = Find.TickManager.TicksGame - tentacleRetractStartTick;
                UpdateTentacles(tentacleRetractProgress * (1f - DampedProgress(elapsed)),
                    tentacleRetractDeploymentTime);
                if (elapsed >= Props.tentacleRetractTicks)
                    tentacleRetracting = false;
            }
        }

        private float DampedProgress(int elapsed)
        {
            // Normalized critically damped spring: starts smoothly and settles without overshoot.
            float t = Mathf.Clamp01((float)elapsed / Mathf.Max(1, Props.tentacleRetractTicks));
            const float damping = 6f;
            return (1f - (1f + damping * t) * Mathf.Exp(-damping * t))
                / (1f - (1f + damping) * Mathf.Exp(-damping));
        }

        private float DeploymentProgress(int elapsed)
        {
            // Feed new length out of the planted root, rather than throwing a full arm outward.
            float t = Mathf.Clamp01((float)elapsed / Mathf.Max(1, Props.tentacleGrowTicks) / 0.9f);
            return t * t * (3f - 2f * t);
        }

        private Vector3 TentaclePoint(int arm, float t, float deploymentTime = -1f)
        {
            float angle = (tentaclePhase + arm * 90f) * Mathf.Deg2Rad;
            Vector3 direction = new Vector3(Mathf.Sin(angle), 0f, Mathf.Cos(angle));
            Vector3 side = new Vector3(-direction.z, 0f, direction.x);
            // The root is exactly under the pawn. Existing sections retain their curve as
            // new sections emerge; a low arch makes the tip turn down into the soil.
            float arch = Mathf.Sin(t * Mathf.PI);
            Vector3 point = direction * (t * 0.894f)
                + side * (Mathf.Sin(t * Mathf.PI * 1.6f + arm * 1.7f) * 0.10f * arch)
                + Vector3.forward * (0.14f * arch);
            if (deploymentTime >= 0f && deploymentTime < 1f)
            {
                float growth = DeploymentProgress(Mathf.RoundToInt(
                    deploymentTime * Mathf.Max(1, Props.tentacleGrowTicks)));
                float front = Mathf.Clamp01((t - growth + 0.20f) / 0.20f);
                float stab = Mathf.Clamp01((deploymentTime - 0.82f) / 0.18f);
                // Only the growing end curls upward slightly before driving down. No
                // lateral whip, radial overshoot or airborne motion of the entire arm.
                point += Vector3.forward * (0.10f * front * front * t * t * (1f - stab * stab));
            }
            else if (deploymentTime >= 1f)
            {
                float sinceImpact = (deploymentTime - 1f) * Mathf.Max(1, Props.tentacleGrowTicks);
                if (sinceImpact < 8f)
                    point += Vector3.forward * (0.015f * Mathf.Sin(sinceImpact * 1.6f)
                        * Mathf.Exp(-sinceImpact * 0.65f) * t * t * t * t);
            }
            return point;
        }

        private void EmitTentaclePlantDust()
        {
            if (castMap == null || !origin.InBounds(castMap)) return;
            FleckDef dustDef = DefDatabase<FleckDef>.GetNamedSilentFail("Cinder_2A72A_TentaclePlantDust");
            if (dustDef == null) return;
            for (int arm = 0; arm < 4; arm++)
            {
                Vector3 tip = origin.ToVector3Shifted() + TentaclePoint(arm, 1f);
                float outward = tentaclePhase + arm * 90f;
                for (int puff = 0; puff < 5; puff++)
                {
                    Vector3 at = tip + new Vector3(Rand.Range(-0.09f, 0.09f), 0f, Rand.Range(-0.09f, 0.09f));
                    if (!at.ToIntVec3().InBounds(castMap) || !at.ToIntVec3().ShouldSpawnMotesAt(castMap)) continue;
                    FleckCreationData dust = FleckMaker.GetDataStatic(at, castMap, dustDef, Rand.Range(0.28f, 0.46f));
                    dust.rotation = Rand.Range(0f, 360f);
                    dust.velocityAngle = outward + Rand.Range(-65f, 65f);
                    dust.velocitySpeed = Rand.Range(1.2f, 2.6f);
                    castMap.flecks.CreateFleck(dust);
                }
            }
        }

        private void UpdateTentacles(float progress, float deploymentTime = -1f)
        {
            if (castMap == null || !origin.InBounds(castMap) || progress <= 0f) return;
            FleckDef sectionDef = DefDatabase<FleckDef>.GetNamedSilentFail("Cinder_2A72A_TentacleSection");
            if (sectionDef == null) return;

            // Overlapping, tapered sections read as a growing organic limb, not a thrown rope.
            // Reveal/retract at the tip; the root and mature sections remain anchored.
            const int segments = 12;
            float visibleLength = Mathf.Clamp01(progress) * segments;
            Vector3 center = origin.ToVector3Shifted();
            for (int arm = 0; arm < 4; arm++)
            {
                Vector3 previous = Vector3.zero;
                for (int segment = 0; segment < Mathf.CeilToInt(visibleLength); segment++)
                {
                    float linkGrowth = Mathf.Clamp01(visibleLength - segment);
                    float t = (segment + linkGrowth * 0.5f) / segments;
                    Vector3 point = TentaclePoint(arm, t, deploymentTime);
                    Vector3 at = center + point;
                    IntVec3 cell = at.ToIntVec3();
                    if (cell.InBounds(castMap) && cell.ShouldSpawnMotesAt(castMap))
                    {
                        FleckCreationData data = FleckMaker.GetDataStatic(at, castMap, sectionDef,
                            (0.40f - 0.23f * t) * Mathf.Sqrt(linkGrowth));
                        data.velocitySpeed = 0f;
                        data.rotationRate = 0f;
                        Vector3 tangent = segment == 0 ? point : point - previous;
                        data.rotation = Mathf.Atan2(tangent.x, tangent.z) * Mathf.Rad2Deg;
                        Rand.PushState(Mathf.RoundToInt(tentaclePhase * 1000f) + arm * 193 + segment * 31);
                        try { castMap.flecks.CreateFleck(data); }
                        finally { Rand.PopState(); }
                    }
                    previous = point;
                }
            }
        }

        private void HoldFacing()
        {
            Pawn pawn = parent.pawn;
            LocalTargetInfo facing = new LocalTargetInfo(pawn.Position + (aim - origin));
            // Keep the native firing stance through the last explosion's propagation tick.
            int remainingTicks = nextStageTick
                + (Props.stages.Count - nextStage - 1) * Props.ticksBetweenStages
                - Find.TickManager.TicksGame + 2;
            if (pawn.stances.curStance is Stance_Cooldown cooldown && cooldown.verb == parent.verb)
            {
                cooldown.focusTarg = facing;
                cooldown.ticksLeft = remainingTicks;
            }
            else
                pawn.stances.SetStance(new Stance_Cooldown(remainingTicks, facing, parent.verb));
            pawn.rotationTracker.FaceCell(facing.Cell);
        }

        private void FireStage()
        {
            ExplosiveExtension stage = Props.stages[nextStage];
            nextStage++;
            if (nextStage == Props.stages.Count)
            {
                nextStage = -1;
                BeginRetraction();
            }
            else
                nextStageTick = Find.TickManager.TicksGame + Props.ticksBetweenStages;

            Vector3 axis = (aim - origin).ToVector3().normalized;
            GenExplosion.DoExplosion(origin, castMap, stage.range, stage.damage, parent.pawn,
                damAmount: stage.damageAmount, armorPenetration: stage.armorPen,
                explosionSound: stage.sound, weapon: weaponDef,
                ignoredThings: new List<Thing> { parent.pawn },
                doVisualEffects: stage.doVisualEffects,
                propagationSpeed: stage.damage.expolosionPropagationSpeed,
                overrideCells: ConeExplosionUtility.CellsInCone(origin, castMap, axis, stage.range, stage.coneWidth));
            stage.effecterDef.Spawn(origin, aim, castMap, 1).Cleanup();
        }

        public override void PostExposeData()
        {
            base.PostExposeData();
            Scribe_Values.Look(ref nextStage, "coneSalvoNextStage", -1);
            Scribe_Values.Look(ref nextStageTick, "coneSalvoNextStageTick");
            Scribe_Values.Look(ref origin, "coneSalvoOrigin");
            Scribe_Values.Look(ref aim, "coneSalvoAim");
            Scribe_References.Look(ref castMap, "coneSalvoMap");
            Scribe_Defs.Look(ref weaponDef, "coneSalvoWeapon");
            Scribe_Values.Look(ref tentaclePhase, "coneSalvoTentaclePhase", 0f);
            Scribe_Values.Look(ref tentacleStartTick, "coneSalvoTentacleStartTick", 0);
            Scribe_Values.Look(ref tentacleRetractStartTick, "coneSalvoTentacleRetractStartTick", -1);
            Scribe_Values.Look(ref tentacleRetracting, "coneSalvoTentacleRetracting", false);
            Scribe_Values.Look(ref tentaclesPlanted, "coneSalvoTentaclesPlanted", false);
            Scribe_Values.Look(ref tentacleWarmingUp, "coneSalvoTentacleWarmingUp", false);
            Scribe_Values.Look(ref tentacleRetractProgress, "coneSalvoTentacleRetractProgress", 1f);
            Scribe_Values.Look(ref tentacleRetractDeploymentTime, "coneSalvoTentacleRetractDeploymentTime", -1f);
        }
    }
}

