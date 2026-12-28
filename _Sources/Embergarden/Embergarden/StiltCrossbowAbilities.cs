using System;
using System.Collections.Generic;
using System.Reflection;
using HarmonyLib;
using RimWorld;
using RimWorld.Utility;
using UnityEngine;
using Verse;
using Verse.Profile;
using Verse.Sound;

namespace Embergarden
{
    public class CompProperties_AbilityCastInterval : CompProperties_AbilityEffect
    {
        public int cooldownTicks = 2500;

        public CompProperties_AbilityCastInterval()
        {
            compClass = typeof(CompAbilityEffect_CastInterval);
        }
    }

    public class CompAbilityEffect_CastInterval : CompAbilityEffect
    {
        private new CompProperties_AbilityCastInterval Props => (CompProperties_AbilityCastInterval)props;
        private int nextAllowedTick;

        public override bool CanCast => Find.TickManager.TicksGame >= nextAllowedTick && base.CanCast;

        public override bool CanApplyOn(LocalTargetInfo target, LocalTargetInfo dest)
        {
            return CanCast && base.CanApplyOn(target, dest);
        }

        public override bool GizmoDisabled(out string reason)
        {
            int currentTick = Find.TickManager.TicksGame;
            if (currentTick < nextAllowedTick)
            {
                reason = "AbilityOnCooldown".Translate((nextAllowedTick - currentTick).ToStringTicksToPeriod()).Resolve();
                return true;
            }

            return base.GizmoDisabled(out reason);
        }

        public override void PostExposeData()
        {
            base.PostExposeData();
            Scribe_Values.Look(ref nextAllowedTick, "nextAllowedTick");
        }

        [HarmonyPatch(typeof(Ability), nameof(Ability.Activate), typeof(LocalTargetInfo), typeof(LocalTargetInfo))]
        private static class Patch_Activate
        {
            private static bool Prefix(Ability __instance, ref bool __result)
            {
                var interval = __instance.CompOfType<CompAbilityEffect_CastInterval>();
                if (interval == null) return true;

                if (!__instance.CanCast)
                {
                    __result = false;
                    return false;
                }

                interval.nextAllowedTick = Find.TickManager.TicksGame + Mathf.Max(0, interval.Props.cooldownTicks);
                return true;
            }
        }

        [HarmonyPatch]
        private static class Patch_DevResetCooldown
        {
            private static MethodBase TargetMethod()
            {
                // 匹配开发者按钮的实例回调
                return AccessTools.GetDeclaredMethods(typeof(Ability)).Find(method =>
                    method.Name.StartsWith("<GetGizmos>b__", StringComparison.Ordinal)
                    && !method.IsStatic && method.ReturnType == typeof(void) && method.GetParameters().Length == 0);
            }

#if !RW_1_7
            private static bool Prepare() => TargetMethod() != null;
#endif

            private static void Postfix(Ability __instance)
            {
                var interval = __instance.CompOfType<CompAbilityEffect_CastInterval>();
                if (interval != null) interval.nextAllowedTick = 0;
            }
        }
    }

    public class CompProperties_AbilityRocketBarrage : CompProperties_AbilityEffect
    {
        public ThingDef projectileDef;
        public int rocketCount = 12;
        public float scatterRadius = 15f;
        public int ticksBetweenRockets = 4;
        public SoundDef soundPerRocket;
        public List<Vector3> launchOffsetsNorth;
        public List<Vector3> launchOffsetsSouth;
        public List<Vector3> launchOffsetsEast;
        public List<Vector3> launchOffsetsWest;

        public CompProperties_AbilityRocketBarrage()
        {
            compClass = typeof(CompAbilityEffect_RocketBarrage);
        }
    }

    public class CompAbilityEffect_RocketBarrage : CompAbilityEffect
    {
        private static readonly HashSet<CompAbilityEffect_RocketBarrage> activeBarrages = new HashSet<CompAbilityEffect_RocketBarrage>();
        private new CompProperties_AbilityRocketBarrage Props => (CompProperties_AbilityRocketBarrage)props;
        private float MaxScatterOffset => Mathf.Max(0f, Props.scatterRadius - (Props.projectileDef?.projectile?.explosionRadius ?? 0f));
        private int remainingRockets;
        private int rocketIndex;
        private int nextFireTick;
        private IntVec3 targetCell;
        private Map castMap;
        private Rot4 lockedRotation = Rot4.Invalid;
        private bool hasLockedRotation;

        public override bool CanCast => remainingRockets <= 0;

        public override void DrawEffectPreview(LocalTargetInfo target)
        {
            if (target.IsValid)
                GenDraw.DrawRadiusRing(target.Cell, MaxScatterOffset);
        }

        public override void Apply(LocalTargetInfo target, LocalTargetInfo dest)
        {
            base.Apply(target, dest);
            Pawn pawn = parent.pawn;
            if (pawn == null || pawn.Dead || !pawn.Spawned || !target.IsValid
                || !target.Cell.InBounds(pawn.Map) || Props.projectileDef == null || Props.rocketCount <= 0)
                return;
            remainingRockets = Props.rocketCount;
            rocketIndex = 0;
            targetCell = target.Cell;
            castMap = pawn.Map;
            nextFireTick = Find.TickManager.TicksGame;
            LockFacing(pawn);
            RegisterActiveBarrage();
            FireRocket(pawn);
        }

        public override void CompTick()
        {
            base.CompTick();
            if (remainingRockets <= 0)
            {
                UnregisterActiveBarrage();
                return;
            }

            Pawn pawn = parent.pawn;
            if (pawn == null || pawn.Dead || !pawn.Spawned || castMap == null || pawn.Map != castMap)
            {
                ClearBarrage();
                return;
            }
            if (!hasLockedRotation) LockFacing(pawn);
            RegisterActiveBarrage();
            pawn.Rotation = lockedRotation;
            if (Find.TickManager.TicksGame >= nextFireTick) FireRocket(pawn);
        }

        private void LockFacing(Pawn pawn)
        {
            pawn.rotationTracker?.FaceCell(targetCell);
            lockedRotation = pawn.Rotation;
            hasLockedRotation = true;
        }

        private void FireRocket(Pawn pawn)
        {
            if (hasLockedRotation) pawn.Rotation = lockedRotation;
            IntVec3 destination = ScatterDestination();
            Vector3 launchOrigin = LaunchOrigin(pawn);
            var rocket = (Projectile)GenSpawn.Spawn(Props.projectileDef, pawn.Position, castMap);
            rocket.Launch(pawn, launchOrigin, destination, destination, ProjectileHitFlags.None,
                preventFriendlyFire: false, equipment: pawn.equipment?.Primary);
            rocketIndex++;
            Props.soundPerRocket?.PlayOneShot(new TargetInfo(pawn.Position, castMap));
            if (--remainingRockets == 0) ClearBarrage();
            else
                nextFireTick = Find.TickManager.TicksGame + Mathf.Max(1, Props.ticksBetweenRockets);
        }

        private Vector3 LaunchOrigin(Pawn pawn)
        {
            List<Vector3> offsets = pawn.Rotation.AsInt switch
            {
                Rot4.NorthInt => Props.launchOffsetsNorth,
                Rot4.SouthInt => Props.launchOffsetsSouth,
                Rot4.EastInt => Props.launchOffsetsEast,
                Rot4.WestInt => Props.launchOffsetsWest,
                _ => null
            };

            Vector3 origin = pawn.DrawPos;
            return offsets.NullOrEmpty() ? origin : origin + offsets[rocketIndex % offsets.Count];
        }

        private IntVec3 ScatterDestination()
        {
            float maxRadius = MaxScatterOffset;
            if (maxRadius == 0f) return targetCell;

            float distance = Mathf.Sqrt(Rand.Value) * maxRadius;
            float angle = Rand.Range(0f, 2f * Mathf.PI);
            float x = Mathf.Cos(angle) * distance;
            float z = Mathf.Sin(angle) * distance;
            var offset = new IntVec3(Mathf.RoundToInt(x), 0, Mathf.RoundToInt(z));
            float maxRadiusSquared = maxRadius * maxRadius;
            if (offset.LengthHorizontalSquared > maxRadiusSquared)
                offset = new IntVec3((int)x, 0, (int)z);
            if (offset.LengthHorizontalSquared > maxRadiusSquared) return targetCell;

            return (targetCell + offset).ClampInsideMap(castMap);
        }

        // 剪枝时由集合移除条目
        private bool ClearBarrage(bool unregister = true)
        {
            remainingRockets = 0;
            rocketIndex = 0;
            nextFireTick = 0;
            targetCell = IntVec3.Invalid;
            castMap = null;
            hasLockedRotation = false;
            lockedRotation = Rot4.Invalid;
            if (unregister) UnregisterActiveBarrage();
            return true;
        }

        private void RegisterActiveBarrage() => activeBarrages.Add(this);
        private void UnregisterActiveBarrage() => activeBarrages.Remove(this);
        private void SyncActiveBarrageState()
        {
            if (remainingRockets > 0 && castMap != null && parent?.pawn is Pawn pawn && !pawn.Dead) RegisterActiveBarrage();
            else UnregisterActiveBarrage();
        }

        public override void PostExposeData()
        {
            base.PostExposeData();
            Scribe_Values.Look(ref remainingRockets, "remainingRockets");
            Scribe_Values.Look(ref rocketIndex, "rocketIndex");
            Scribe_Values.Look(ref nextFireTick, "nextFireTick");
            Scribe_Values.Look(ref targetCell, "targetCell", IntVec3.Invalid);
            Scribe_References.Look(ref castMap, "castMap");
            Scribe_Values.Look(ref lockedRotation, "lockedRotation", Rot4.Invalid);
            Scribe_Values.Look(ref hasLockedRotation, "hasLockedRotation");
            if (Scribe.mode == LoadSaveMode.PostLoadInit) SyncActiveBarrageState();
        }

        // 双版施法任务入口
        [HarmonyPatch(typeof(Ability), nameof(Ability.GetJob), typeof(LocalTargetInfo), typeof(LocalTargetInfo))]
        private static class Patch_RocketBarrageJobTarget
        {
            private static void Prefix(Ability __instance, ref LocalTargetInfo target, ref LocalTargetInfo destination)
            {
                if (!target.HasThing || __instance.CompOfType<CompAbilityEffect_RocketBarrage>() == null) return;

                if (destination == target) destination = target.Cell;
                target = target.Cell;
            }
        }

        [HarmonyPatch(typeof(Pawn_RotationTracker), nameof(Pawn_RotationTracker.UpdateRotation))]
        private static class Patch_RocketBarrageRotation
        {
            // 两版注入转向追踪器的角色
            private static bool Prefix(Pawn ___pawn)
            {
                if (activeBarrages.Count == 0 || ___pawn == null || !___pawn.Spawned || ___pawn.Dead) return true;

                foreach (var barrage in activeBarrages)
                {
                    if (barrage.parent?.pawn != ___pawn || !barrage.hasLockedRotation || barrage.remainingRockets <= 0
                        || barrage.castMap != ___pawn.Map) continue;

                    ___pawn.Rotation = barrage.lockedRotation;
                    return false;
                }
                return true;
            }
        }

        private static void ClearPawnBarrages(Pawn pawn)
        {
            if (activeBarrages.Count > 0)
                activeBarrages.RemoveWhere(barrage => ReferenceEquals(barrage.parent?.pawn, pawn) && barrage.ClearBarrage(unregister: false));
        }

        [HarmonyPatch]
        private static class Patch_RocketBarrageLifecycle
        {
            [HarmonyPostfix, HarmonyPatch(typeof(MemoryUtility), nameof(MemoryUtility.ClearAllMapsAndWorld))]
            private static void ClearWorld() => activeBarrages.Clear();

            [HarmonyPostfix, HarmonyPatch(typeof(Game), nameof(Game.ClearCaches))]
            private static void ClearCaches()
            {
                if (activeBarrages.Count == 0) return;
                var maps = Current.Game?.Maps;
                if (maps == null || maps.Count == 0) activeBarrages.Clear();
                else activeBarrages.RemoveWhere(barrage => (barrage.remainingRockets <= 0 || barrage.castMap == null
                    || !maps.Contains(barrage.castMap) || barrage.parent?.pawn == null
                    || barrage.parent.pawn.Dead || barrage.parent.pawn.Destroyed) && barrage.ClearBarrage(unregister: false));
            }

            [HarmonyPostfix, HarmonyPatch(typeof(Game), nameof(Game.DeinitAndRemoveMap))]
            private static void RemoveMap(Game __instance, Map map)
            {
                if (activeBarrages.Count > 0 && map != null && !__instance.Maps.Contains(map))
                    activeBarrages.RemoveWhere(barrage => ReferenceEquals(barrage.castMap, map) && barrage.ClearBarrage(unregister: false));
            }
            [HarmonyPostfix, HarmonyPatch(typeof(Pawn), nameof(Pawn.DeSpawn))]
            private static void DeSpawn(Pawn __instance) => ClearPawnBarrages(__instance);
            [HarmonyPostfix, HarmonyPatch(typeof(Pawn), nameof(Pawn.Destroy))]
            private static void Destroy(Pawn __instance) => ClearPawnBarrages(__instance);
            // 双版注入健康追踪器角色
            [HarmonyPostfix, HarmonyPatch(typeof(Pawn_HealthTracker), nameof(Pawn_HealthTracker.SetDead))]
            private static void SetDead(Pawn ___pawn) => ClearPawnBarrages(___pawn);
        }
    }

    public class DefModExtension_RollingBomb : DefModExtension
    {
        internal const float DefaultSpinDegreesPerCell = 87.7f;

        public float spinDegreesPerCell = DefaultSpinDegreesPerCell;
        public float secondaryExplosionRadius = 8f;
        public DamageDef secondaryDamageDef;
        public int secondaryDamageAmount = 400;
        public float secondaryArmorPenetration = 1.5f;
        public bool stopOnImpassableEdifice = true;
    }

    [HarmonyPatch(typeof(CompProjectileInterceptor), nameof(CompProjectileInterceptor.CheckIntercept))]
    internal static class Patch_RollingBombInterceptor
    {
        private static bool Prefix(Projectile projectile, ref bool __result)
        {
            if (!(projectile is Projectile_RollingBomb)) return true;

            __result = false;
            return false;
        }
    }

    public class Projectile_RollingBomb : Projectile_Explosive
    {
        private const float SecondaryScreenShake = 1.5f;

        private float rollAngle;
        private Vector3 lastDrawPos;
        private bool hasLastDrawPos;

        private DefModExtension_RollingBomb Settings => def.GetModExtension<DefModExtension_RollingBomb>();

        public override Vector3 ExactPosition => landed && hasLastDrawPos ? lastDrawPos : base.ExactPosition;

        protected override void TickInterval(int delta)
        {
            if (!landed && TryStopAtEdifice(delta)) return;
            base.TickInterval(delta);
        }

        private bool TryStopAtEdifice(int delta)
        {
            if (Settings?.stopOnImpassableEdifice == false) return false;

            Map map = Map;
            IntVec3 from = ExactPosition.ToIntVec3();
            ticksToImpact -= delta;
            Vector3 nextPosition = ExactPosition;
            ticksToImpact += delta;
            IntVec3 to = nextPosition.ToIntVec3();
            IntVec3 start = origin.ToIntVec3();

            foreach (IntVec3 cell in GenSight.PointsOnLineOfSight(from, to))
            {
                if (cell == start || !cell.InBounds(map)) continue;
                Building edifice = cell.GetEdifice(map);
                if (edifice?.def.Fillage != FillCategory.Full) continue;

                Position = cell;
                RecordLandingPosition(cell == to ? nextPosition : cell.ToVector3ShiftedWithAltitude(nextPosition.y));
                base.Impact(edifice, blockedByShield: false);
                return true;
            }
            return false;
        }

        protected override void Impact(Thing hitThing, bool blockedByShield = false)
        {
            if (!landed)
            {
                Vector3 impactPosition = ExactPosition;
                if (impactPosition.ToIntVec3() != Position)
                    impactPosition = Position.ToVector3ShiftedWithAltitude(impactPosition.y);
                RecordLandingPosition(impactPosition);
            }
            base.Impact(hitThing, blockedByShield);
        }

        private void RecordLandingPosition(Vector3 drawPosition)
        {
            rollAngle = RollAngleAt(drawPosition);
            lastDrawPos = drawPosition;
            hasLastDrawPos = true;
        }

        private float RollAngleAt(Vector3 drawPosition)
        {
            float degreesPerCell = Settings?.spinDegreesPerCell ?? DefModExtension_RollingBomb.DefaultSpinDegreesPerCell;
            float rollSign = destination.x >= origin.x ? 1f : -1f;
            return (drawPosition - origin).MagnitudeHorizontal() * degreesPerCell * rollSign;
        }

        protected override void DrawAt(Vector3 drawLoc, bool flip = false)
        {
            if (!landed) rollAngle = RollAngleAt(drawLoc);
            Graphics.DrawMesh(MeshPool.GridPlane(def.graphicData.drawSize), drawLoc,
                Quaternion.AngleAxis(rollAngle, Vector3.up), DrawMat, 0);
        }

        protected override void Explode()
        {
            try
            {
                Map map = Map;
                IntVec3 center = Position;
                if (map == null || !center.InBounds(map)) return;

                ProjectileProperties properties = def.projectile;
                float primaryRadius = properties.explosionRadius;
                List<IntVec3> primaryCells = CollectExplosionCells(center, map, primaryRadius);
                ExplodePrimary(center, map, properties, primaryCells);

                DefModExtension_RollingBomb settings = Settings;
                if (settings?.secondaryDamageDef == null || settings.secondaryExplosionRadius <= 0f) return;

                float secondaryRadius = settings.secondaryExplosionRadius;
                List<IntVec3> secondaryCells = secondaryRadius == primaryRadius ? primaryCells
                    : CollectExplosionCells(center, map, secondaryRadius);
                GenExplosion.DoExplosion(center, map, secondaryRadius, settings.secondaryDamageDef,
                    launcher, damAmount: settings.secondaryDamageAmount, armorPenetration: settings.secondaryArmorPenetration,
                    weapon: equipmentDef, projectile: def, doSoundEffects: false,
                    screenShakeFactor: SecondaryScreenShake, overrideCells: secondaryCells);
            }
            finally
            {
                if (!Destroyed) Destroy();
            }
        }

        private void ExplodePrimary(IntVec3 center, Map map, ProjectileProperties properties, List<IntVec3> cells)
        {
            SoundDef sound = properties.soundExplode;
            GenExplosion.DoExplosion(center, map, properties.explosionRadius, properties.damageDef,
                launcher, damAmount: DamageAmount, armorPenetration: ArmorPenetration, explosionSound: sound,
                weapon: equipmentDef, projectile: def, intendedTarget: intendedTarget.Thing,
                damageFalloff: properties.explosionDamageFalloff, doVisualEffects: properties.doExplosionVFX,
                propagationSpeed: properties.damageDef.expolosionPropagationSpeed,
                doSoundEffects: !sound.NullOrUndefined(), screenShakeFactor: properties.screenShakeFactor,
                overrideCells: cells);
        }

        private static List<IntVec3> CollectExplosionCells(IntVec3 center, Map map, float radius)
        {
            var cells = new List<IntVec3>();
            foreach (IntVec3 cell in GenRadial.RadialCellsAround(center, radius, true))
            {
                if (cell.InBounds(map)) cells.Add(cell);
            }
            return cells;
        }

        public override void ExposeData()
        {
            base.ExposeData();
            Scribe_Values.Look(ref rollAngle, "rollAngle");
            Scribe_Values.Look(ref lastDrawPos, "lastDrawPos");
            Scribe_Values.Look(ref hasLastDrawPos, "hasLastDrawPos");
        }
    }

    public class DefModExtension_SuperHeavyJump : DefModExtension
    {
        internal const float DefaultImpactRadius = 6f;

        public ThingDef flyerDef;
        public float impactRadius = DefaultImpactRadius;
        public DamageDef impactDamageDef;
        public int impactDamageAmount = 20;
        public float impactArmorPenetration = 0.5f;
        public int stunTicks = 180;
        public int knockbackDistance = 3;
        public float knockbackMaxBodySize = 0f;
    }

    public class Verb_CastAbilitySuperHeavyJump : Verb_CastAbilityJump
    {
        private DefModExtension_SuperHeavyJump Settings => Ability?.def?.GetModExtension<DefModExtension_SuperHeavyJump>();

        public override ThingDef JumpFlyerDef => Settings?.flyerDef ?? base.JumpFlyerDef;

        public override void DrawHighlight(LocalTargetInfo target)
        {
            Pawn pawn = CasterPawn;
            Map map = pawn?.Map;
            if (map == null) return;

            bool validJumpTarget = target.IsValid && JumpUtility.ValidJumpTarget(pawn, map, target.Cell);
            if (validJumpTarget)
                GenDraw.DrawTargetHighlightWithLayer(target.CenterVector3, AltitudeLayer.MetaOverlays);

            IntVec3 origin = pawn.Position;
            GenDraw.DrawRadiusRing(origin, EffectiveRange, Color.white,
                cell => GenSight.LineOfSight(origin, cell, map) && JumpUtility.ValidJumpTarget(pawn, map, cell));

            if (validJumpTarget && CanHitTarget(target))
                GenDraw.DrawRadiusRing(target.Cell, Settings?.impactRadius ?? DefModExtension_SuperHeavyJump.DefaultImpactRadius);
        }
    }

    public class PawnFlyer_SuperHeavyJump : PawnFlyer
    {
        private const float ImpactScreenShake = 1.5f;
        private const string FallbackImpactSound = "Explosion_Bomb";
        private static readonly DefModExtension_SuperHeavyJump DefaultSettings = new DefModExtension_SuperHeavyJump();

        // 两版均读取实际落点
        private static readonly AccessTools.FieldRef<PawnFlyer, IntVec3> DestinationCell =
            AccessTools.FieldRefAccess<PawnFlyer, IntVec3>("destCell");

        protected override void RespawnPawn()
        {
            Pawn jumper = FlyingPawn;
            Map map = Map;
            IntVec3 landingCell = DestinationCell(this);
            base.RespawnPawn();
            if (map == null || !landingCell.InBounds(map)) return;

            DefModExtension_SuperHeavyJump settings = def.GetModExtension<DefModExtension_SuperHeavyJump>() ?? DefaultSettings;
            float radius = settings.impactRadius;
            DamageDef damageDef = settings.impactDamageDef ?? DamageDefOf.Crush;
            SoundDef impactSound = damageDef.soundExplosion;
            if (impactSound.NullOrUndefined())
                impactSound = DefDatabase<SoundDef>.GetNamedSilentFail(FallbackImpactSound);

            GenExplosion.DoExplosion(landingCell, map, radius, damageDef,
                jumper, damAmount: settings.impactDamageAmount, armorPenetration: settings.impactArmorPenetration,
                explosionSound: impactSound, ignoredThings: jumper != null ? new List<Thing> { jumper } : null,
                doSoundEffects: !impactSound.NullOrUndefined(), screenShakeFactor: ImpactScreenShake);

            List<Pawn> victims = CinderKnockbackUtility.CollectPawns(map,
                GenRadial.RadialCellsAround(landingCell, radius, true), jumper);
            foreach (Pawn victim in victims)
                CinderKnockbackUtility.ApplyKnockbackAndStun(victim, landingCell, jumper, settings.stunTicks,
                    settings.knockbackDistance, settings.knockbackMaxBodySize);
        }
    }

    public class DamageWorker_VaporizeFullRadius : DamageWorker_AddInjury
    {
        public override void ExplosionStart(Explosion explosion, List<IntVec3> cellsToAffect)
        {
            Map map = explosion?.Map;
            if (map == null || cellsToAffect == null) return;

            base.ExplosionStart(explosion, cellsToAffect);
            Effecter heatwave = EffecterDefOf.Vaporize_Heatwave?.Spawn();
            if (heatwave == null) return;

            try
            {
                heatwave.Trigger(new TargetInfo(explosion.Position, map), TargetInfo.Invalid);
            }
            finally
            {
                heatwave.Cleanup();
            }
        }
    }
}
