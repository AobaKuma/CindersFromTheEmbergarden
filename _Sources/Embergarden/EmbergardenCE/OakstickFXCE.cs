using System;
using System.Reflection;
using System.Runtime.CompilerServices;
using CombatExtended;
using HarmonyLib;
using RimWorld;
using UnityEngine;
using Verse;

namespace EmbergardenCE
{
    [StaticConstructorOnStartup]
    public static class EmbergardenCEHarmonyEntry
    {
        static EmbergardenCEHarmonyEntry()
        {
            new Harmony("AOBA.EmbergardenCE").PatchAll(typeof(EmbergardenCEHarmonyEntry).Assembly);
        }
    }

    public class CompProperties_CEImpactEffecter : CompProperties
    {
        public EffecterDef effecterDef;

        public CompProperties_CEImpactEffecter()
        {
            compClass = typeof(CompCEImpactEffecter);
        }
    }

    public class CompCEImpactEffecter : ThingComp
    {
        internal void TriggerImpact(Vector3 position, IntVec3 cell, Map map)
        {
            EffecterDef effecterDef = ((CompProperties_CEImpactEffecter)props).effecterDef;
            if (effecterDef == null)
            {
                return;
            }

            try
            {
                Vector3 offset = position - cell.ToVector3Shifted();
                offset.y = 0f;
                effecterDef.Spawn(cell, map, offset).Cleanup();
            }
            catch (Exception ex)
            {
                Log.Error($"[EmbergardenCE] 播放 {parent.def.defName} 的命中特效 {effecterDef.defName} 失败，位置 {cell}。{ex}");
            }
        }
    }

    // 匹配当前引爆签名
    [HarmonyPatch(typeof(CompExplosiveCE), nameof(CompExplosiveCE.Explode))]
    internal static class Patch_OakstickExplode
    {
        private static void Postfix(CompExplosiveCE __instance, Vector3 pos, Map map, bool __runOriginal)
        {
            if (!__runOriginal || map == null || Scribe.mode != LoadSaveMode.Inactive)
            {
                return;
            }

            CompCEImpactEffecter impact = __instance.parent?.GetComp<CompCEImpactEffecter>();
            if (impact == null || __instance.parent.def == null ||
                __instance.props is not CompProperties_ExplosiveCE { explosiveRadius: > 0f })
            {
                return;
            }

            IntVec3 cell = pos.ToIntVec3();
            if (cell.InBounds(map))
            {
                impact.TriggerImpact(pos, cell, map);
            }
        }
    }

    public class OakstickArcTrajectoryWorker : SmartRocketTrajectoryWorker
    {
        private const float MaxArcHeight = 2f;
        private const float ArcHeightPerCell = 0.07f;
        private const float ArcPeak = 0.03456f;
        private const float MinArcDistance = 0.01f;
        private const float ArcFadeStart = 8f;
        private const float ArcFadeEnd = 22f;
        private const float Epsilon = 1e-8f;
        private const float MinSpeed = 1e-5f;
        private const float GroundImpactHeight = -0.01f;
        private const float MinThingTargetHeight = 0.15f;
        private const float MaxSpeedMultiplier = 1.38f;
        private const float MaxSpeedGain = 25f;
        private const float TargetVelocityAlpha = 0.30f;
        private const float MaxTargetStep = 0.35f;
        private const float MaxLeadTicks = 16f;
        private const float MaxLeadDistance = 3.2f;
        private const float MaxLeadFraction = 0.32f;
        private const float MaxAngularAcceleration = 0.032f;
        private const float CoastAngularDeceleration = 0.028f;
        private const float MaxCaptureSpeedRatio = 1.15f;
        private const float MinCaptureAlignment = 0.45f;
        private const float MinProximityStep = 0.08f;
        private const float NearEndpointDistance = 0.25f;
        private static readonly ConditionalWeakTable<ProjectileCE, GuidanceState> Guidance = new();
        // 对应当前护盾调试字段
        private static readonly FieldInfo DebugInterceptNonHostile = AccessTools.Field(
            typeof(CompProjectileInterceptor), "debugInterceptNonHostileProjectiles");

        private sealed class GuidanceState
        {
            internal Vector3 LastTargetXz;
            internal Vector3 TargetVelocity;
            internal Vector3 AngularVelocity;
            internal readonly float ArcDistance;
            internal readonly float LockedArcHeight;
            internal float ArcProgress;
            internal float ProgressPerTick;
            internal bool HasTargetSample;

            internal GuidanceState(ProjectileCE projectile)
            {
                Vector3 current = Flat(projectile.ExactPosition);
                Vector3 origin = new(projectile.origin.x, 0f, projectile.origin.y);
                LocalTargetInfo target = projectile.intendedTarget;
                LastTargetXz = IsLive(target, projectile.Map) ? Flat(TargetBounds(target).center) : current;
                ArcDistance = Mathf.Max(MinArcDistance, (LastTargetXz - origin).magnitude);
                LockedArcHeight = Mathf.Min(MaxArcHeight, ArcDistance * ArcHeightPerCell) *
                    Smooth(ArcFadeStart, ArcFadeEnd, ArcDistance);
                ArcProgress = Mathf.Clamp01((current - origin).magnitude / ArcDistance);
                ProgressPerTick = Flat(projectile.velocity).magnitude / ArcDistance;
            }

            internal void AdvanceArc(Vector3 step)
            {
                ProgressPerTick = Flat(step).magnitude / ArcDistance;
                ArcProgress = Mathf.Clamp01(ArcProgress + ProgressPerTick);
            }
        }

        protected override Vector3 BallisticMove(ProjectileCE projectile)
        {
            if (projectile.ticksToImpact < 1)
            {
                projectile.ticksToImpact = 1;
            }

            GuidanceState state = GetGuidance(projectile);
            LocalTargetInfo target = projectile.intendedTarget;
            Vector3 next = projectile.fuelTicks > 0 && IsLive(target, projectile.Map) && IsFinite(projectile.velocity) &&
                projectile.velocity.sqrMagnitude >= MinSpeed * MinSpeed
                ? Guide(projectile, state, target)
                : Fall(projectile, state);
            state.AdvanceArc(next - projectile.ExactPosition);
            return next;
        }

        private Vector3 Fall(ProjectileCE projectile, GuidanceState state)
        {
            projectile.fuelTicks = 0;
            state.AngularVelocity = Vector3.MoveTowards(state.AngularVelocity, Vector3.zero, CoastAngularDeceleration);
            projectile.velocity = IsFinite(projectile.velocity)
                ? ApplyTurn(projectile.velocity, state.AngularVelocity)
                : Vector3.zero;
            AffectedByGravity(projectile);
            return projectile.ExactPosition + projectile.velocity;
        }

        private static Vector3 Guide(ProjectileCE projectile, GuidanceState state, LocalTargetInfo target)
        {
            Bounds bounds = TargetBounds(target);
            Vector3 position = projectile.ExactPosition;
            Vector3 toCenter = bounds.center - position;
            float distance = toCenter.magnitude;
            float speed = NextSpeed(projectile.Props, projectile.velocity.magnitude);
            SampleTargetVelocity(state, target.Thing as Pawn, bounds.center);
            Vector3 aim = toCenter + Lead(state.TargetVelocity, distance, speed);
            Vector3 direction = projectile.velocity.normalized;
            float terminal = 1f - Smooth(5f, 18f, distance);
            float rate = 0.025f + Smooth(0f, 3f, projectile.FlightTicks) * (0.040f + 0.030f * terminal);
            Vector3 previousTurn = state.AngularVelocity;
            Vector3 desiredTurn = Vector3.ClampMagnitude(Correction(direction, aim) * (0.50f + 0.35f * terminal), rate);
            state.AngularVelocity = Vector3.MoveTowards(previousTurn, desiredTurn, MaxAngularAcceleration);
            projectile.velocity = ApplyTurn(direction * speed, state.AngularVelocity);
            projectile.fuelTicks--;

            Vector3 raw = position + projectile.velocity;
            Vector3 next = Capture(projectile, bounds, raw, (direction, previousTurn, rate));
            if (next == raw && Vector3.Dot(Flat(projectile.velocity), Flat(toCenter)) <= 0f)
            {
                projectile.fuelTicks = 0;
            }
            return next;
        }

        private static Vector3 Capture(ProjectileCE projectile, Bounds target, Vector3 raw,
            (Vector3 Direction, Vector3 PreviousTurn, float Rate) steering)
        {
            Vector3 from = projectile.ExactPosition;
            Vector3 toCenter = target.center - from;
            Vector3 horizontal = Flat(raw - from);
            bool past = Vector3.Dot(horizontal, Flat(target.center - raw)) <= 0f;
            float t = Mathf.Clamp01(Vector3.Dot(Flat(toCenter), horizontal) / Mathf.Max(Epsilon, horizontal.sqrMagnitude));
            Vector3 closest = Vector3.LerpUnclamped(from, raw, t);
            float lateral = Flat(closest - target.center).magnitude;
            float vertical = Mathf.Abs(closest.y - target.center.y);
            float halfWidth = Mathf.Max(target.extents.x, target.extents.z);
            Thing thing = projectile.intendedTarget.Thing;
            if ((!past && (target.center - raw).sqrMagnitude > NearEndpointDistance * NearEndpointDistance) ||
                lateral > Mathf.Max(0.75f, halfWidth + 0.45f) || vertical > 1.35f ||
                (thing != null && raw.y <= target.max.y && Intersects(target, from, raw)))
            {
                return raw;
            }

            Vector3 impact = thing == null ? AtGround(target.center) : target.center;
            if (lateral <= Mathf.Max(0.55f, halfWidth + 0.25f) && vertical <= 1.25f &&
                !PathBlocked(projectile, from, closest) &&
                TryCaptureDirect(projectile, target.center, impact, steering))
            {
                return impact;
            }
            return ProximityPoint(projectile, (from, raw, closest, t), target.center, past);
        }

        private static bool TryCaptureDirect(ProjectileCE projectile, Vector3 center, Vector3 impact,
            (Vector3 Direction, Vector3 PreviousTurn, float Rate) steering)
        {
            Vector3 toCenter = center - projectile.ExactPosition;
            Vector3 turn = Correction(steering.Direction, toCenter);
            float speed = projectile.velocity.magnitude;
            if (toCenter.magnitude > speed * MaxCaptureSpeedRatio ||
                Vector3.Dot(projectile.velocity.normalized, toCenter.normalized) < MinCaptureAlignment ||
                turn.magnitude > steering.Rate || (turn - steering.PreviousTurn).magnitude > MaxAngularAcceleration ||
                PathBlocked(projectile, projectile.ExactPosition, impact))
            {
                return false;
            }
            projectile.velocity = toCenter.normalized * speed;
            return true;
        }

        private static Vector3 ProximityPoint(ProjectileCE projectile,
            (Vector3 From, Vector3 Raw, Vector3 Closest, float T) step, Vector3 center, bool past)
        {
            var (from, raw, closest, t) = step;
            Vector3 contact = Vector3.LerpUnclamped(from, raw, Mathf.Max(t, MinProximityStep));
            Vector3 ground = AtGround(contact);
            return (t < 1f || past) && !PathBlocked(projectile, from, contact) &&
                !SceneryBlocks(projectile, closest, center, true) ? ground : raw;
        }

        private static bool PathBlocked(ProjectileCE projectile, Vector3 from, Vector3 to)
        {
            Map map = projectile.Map;
            if (map == null || SceneryBlocks(projectile, from, to, false))
            {
                return true;
            }

            foreach (Thing thing in map.listerThings.ThingsInGroup(ThingRequestGroup.ProjectileInterceptor))
            {
                CompProjectileInterceptor shield = thing.TryGetComp<CompProjectileInterceptor>();
                if (shield?.Active != true || !shield.Props.interceptGroundProjectiles ||
                    (projectile.launcher?.HostileTo(thing) != true && !shield.Props.interceptNonHostileProjectiles &&
                     DebugInterceptNonHostile?.GetValue(shield) is not true))
                {
                    continue;
                }

                Vector3 center = thing.Position.ToVector3ShiftedWithAltitude(0.5f);
                float radius = shield.Props.radius;
                if ((shield.Props.interceptOutgoingProjectiles || (center - from).sqrMagnitude > radius * radius) &&
                    ShieldIntersectsSegment(from, to, center, radius))
                {
                    return true;
                }
            }
            return false;
        }

        private static bool ShieldIntersectsSegment(Vector3 from, Vector3 to, Vector3 center, float radius)
        {
#if RW_1_7
            // Combat Extended 1.7 replaced the old bool/out-array signature with
            // a nullable intersection point. Keep the 1.6 and 1.7 call sites
            // compiled against their respective CE assemblies.
            return CE_Utility.IntersectionPoint(from, to, center, radius) != null;
#else
            return CE_Utility.IntersectionPoint(from, to, center, radius, out _);
#endif
        }

        private static bool SceneryBlocks(ProjectileCE projectile, Vector3 from, Vector3 to, bool wallsOnly)
        {
            IntVec3 first = from.ToIntVec3();
            IntVec3 last = to.ToIntVec3();
            if (CellBlocks(projectile, first, (from, to), wallsOnly) || CellBlocks(projectile, last, (from, to), wallsOnly))
            {
                return true;
            }
            foreach (IntVec3 cell in GenSight.PointsOnLineOfSight(first, last))
            {
                if (CellBlocks(projectile, cell, (from, to), wallsOnly))
                {
                    return true;
                }
            }

            // 补查贴格角的实际线段
            for (int x = Math.Min(first.x, last.x); x <= Math.Max(first.x, last.x); x++)
            {
                for (int z = Math.Min(first.z, last.z); z <= Math.Max(first.z, last.z); z++)
                {
                    IntVec3 cell = new(x, 0, z);
                    Bounds footprint = new(Flat(cell.ToVector3Shifted()), Vector3.one);
                    if (Intersects(footprint, Flat(from), Flat(to)) && CellBlocks(projectile, cell, (from, to), wallsOnly))
                    {
                        return true;
                    }
                }
            }
            return false;
        }

        private static bool CellBlocks(ProjectileCE projectile, IntVec3 cell, (Vector3 From, Vector3 To) segment, bool wallsOnly)
        {
            if (!cell.InBounds(projectile.Map))
            {
                return true;
            }
            foreach (Thing thing in projectile.Map.thingGrid.ThingsListAtFast(cell))
            {
                if (thing == projectile.launcher || thing == projectile.intendedTarget.Thing || thing is Plant)
                {
                    continue;
                }
                FillCategory fill = thing.def.Fillage;
                if (fill == FillCategory.Full || (!wallsOnly && fill != FillCategory.None &&
                    Intersects(CE_Utility.GetBoundsFor(thing), segment.From, segment.To)))
                {
                    return true;
                }
            }
            return false;
        }

        private static bool Intersects(Bounds bounds, Vector3 from, Vector3 to)
        {
            Vector3 step = to - from;
            return bounds.Contains(from) || bounds.Contains(to) ||
                (step.sqrMagnitude > Epsilon && bounds.IntersectRay(new Ray(from, step.normalized), out float distance) &&
                 distance * distance <= step.sqrMagnitude);
        }

        private static void SampleTargetVelocity(GuidanceState state, Pawn pawn, Vector3 center)
        {
            Vector3 sample = Flat(center);
            Vector3 observed = Vector3.zero;
            if (pawn?.pather?.Moving == true && pawn.stances?.stunner?.Stunned != true)
            {
                observed = state.HasTargetSample ? Vector3.ClampMagnitude(sample - state.LastTargetXz, MaxTargetStep)
                    : Flat(pawn.pather.nextCell.ToVector3Shifted() - pawn.DrawPos).normalized *
                      Mathf.Min(MaxTargetStep, CE_Utility.GetMoveSpeed(pawn) / GenTicks.TicksPerRealSecond);
            }
            state.TargetVelocity = Vector3.Lerp(state.TargetVelocity, observed,
                state.HasTargetSample ? TargetVelocityAlpha : 1f);
            state.LastTargetXz = sample;
            state.HasTargetSample = true;
        }

        private static Vector3 Lead(Vector3 velocity, float distance, float speed)
        {
            Vector3 offset = velocity * Mathf.Min(MaxLeadTicks, distance / speed);
            return Vector3.ClampMagnitude(offset, Mathf.Min(MaxLeadDistance, distance * MaxLeadFraction)) *
                Smooth(3f, 12f, distance);
        }

        private static Vector3 Correction(Vector3 direction, Vector3 aim)
        {
            Vector3 target = aim.normalized;
            Vector3 cross = Vector3.Cross(direction, target);
            float alignment = Vector3.Dot(direction, target);
            float sine = cross.magnitude;
            return sine > Epsilon ? cross * (Mathf.Atan2(sine, alignment) / sine) : Vector3.zero;
        }

        private static Vector3 ApplyTurn(Vector3 velocity, Vector3 turn)
        {
            float angle = turn.magnitude;
            return angle > Epsilon ? Quaternion.AngleAxis(angle * Mathf.Rad2Deg, turn / angle) * velocity : velocity;
        }

        private static Bounds TargetBounds(LocalTargetInfo target)
        {
            if (!target.HasThing)
            {
                return new Bounds(Flat(target.Cell.ToVector3Shifted()), Vector3.zero);
            }

            Bounds bounds = CE_Utility.GetBoundsFor(target.Thing);
            if (bounds.center.y < MinThingTargetHeight)
            {
                bounds.center = new Vector3(bounds.center.x, MinThingTargetHeight, bounds.center.z);
            }
            return bounds;
        }

        private static float NextSpeed(ProjectilePropertiesCE props, float speed)
        {
            const float ticks = GenTicks.TicksPerRealSecond;
            float baseSpeed = Mathf.Max(1f, props.speed) / ticks;
            float maxSpeed = Mathf.Max(baseSpeed * MaxSpeedMultiplier, (props.speed + MaxSpeedGain) / ticks);
            return Mathf.Clamp(speed + Mathf.Max(0f, props.speedGain) / (ticks * ticks), baseSpeed, maxSpeed);
        }

        private static bool IsLive(LocalTargetInfo target, Map map) => target.IsValid &&
            (!target.HasThing || (!target.ThingDestroyed && target.Thing.Spawned && target.Thing.Map == map &&
             target.Thing is not Pawn { Dead: true }));

        private static bool IsFinite(Vector3 value) => IsFinite(value.x) && IsFinite(value.y) && IsFinite(value.z);
        private static bool IsFinite(float value) => !float.IsNaN(value) && !float.IsInfinity(value);
        private static Vector3 Flat(Vector3 value) => new(value.x, 0f, value.z);
        private static Vector3 AtGround(Vector3 value) => new(value.x, GroundImpactHeight, value.z);
        private static GuidanceState GetGuidance(ProjectileCE projectile) =>
            Guidance.GetValue(projectile, static shot => new GuidanceState(shot));

        private static float Smooth(float start, float end, float value)
        {
            float t = Mathf.Clamp01((value - start) / (end - start));
            return t * t * (3f - 2f * t);
        }

        internal static float DrawOffset(ProjectileCE projectile)
        {
            if (projectile.FlightTicks <= 0)
            {
                return 0f;
            }

            GuidanceState state = GetGuidance(projectile);
            float u = state.ArcProgress;
            float remaining = 1f - u;
            return state.LockedArcHeight * u * u * remaining * remaining * remaining / ArcPeak;
        }

        internal static Vector3 DrawDirection(ProjectileCE projectile)
        {
            Vector3 direction = Flat(projectile.velocity);
            if (projectile.FlightTicks <= 0)
            {
                return direction;
            }

            GuidanceState state = GetGuidance(projectile);
            float u = state.ArcProgress;
            float remaining = 1f - u;
            float slope = u * remaining * remaining * (2f - 5f * u) / ArcPeak;
            direction.z += state.LockedArcHeight * slope * state.ProgressPerTick;
            return direction;
        }

        internal static bool HasDrawDirection(Vector3 direction) => direction.sqrMagnitude >= Epsilon;
    }

    [HarmonyPatch(typeof(ProjectileCE))]
    internal static class Patch_OakstickDraw
    {
        [HarmonyPostfix]
        [HarmonyPatch(nameof(ProjectileCE.DrawPos), MethodType.Getter)]
        private static void PostfixDrawPos(ProjectileCE __instance, ref Vector3 __result)
        {
            if (__instance.TrajectoryWorker is OakstickArcTrajectoryWorker)
            {
                __result.z += OakstickArcTrajectoryWorker.DrawOffset(__instance);
            }
        }

        [HarmonyPostfix]
        [HarmonyPatch(nameof(ProjectileCE.DrawRotation), MethodType.Getter)]
        private static void PostfixDrawRotation(ProjectileCE __instance, ref Quaternion __result)
        {
            if (__instance.TrajectoryWorker is not OakstickArcTrajectoryWorker)
            {
                return;
            }

            Vector3 direction = OakstickArcTrajectoryWorker.DrawDirection(__instance);
            if (OakstickArcTrajectoryWorker.HasDrawDirection(direction))
            {
                __result = Quaternion.LookRotation(direction);
            }
        }
    }

    // 匹配当前预热签名
    [HarmonyPatch(typeof(Stance_Warmup), nameof(Stance_Warmup.InitEffects), typeof(bool))]
    internal static class Patch_OakstickWarmup
    {
        private const string WeaponDefName = "Cinder_MechGun_M81A";
        private const string MissileDefName = "Bullet_Cinder152mmM81A_ATGM";

        private static bool Prefix(Stance_Warmup __instance)
        {
            return __instance.verb is not Verb_ShootCE verb ||
                verb.EquipmentSource?.def?.defName != WeaponDefName ||
                verb.Projectile?.defName == MissileDefName;
        }
    }

    // 匹配当前发射签名
    [HarmonyPatch(typeof(ProjectileCE), nameof(ProjectileCE.Launch), new[]
    {
        typeof(Thing), typeof(Vector2), typeof(float), typeof(float), typeof(float), typeof(float),
        typeof(Thing), typeof(float)
    })]
    internal static class Patch_M81AMuzzlePitch
    {
        private const string WeaponDefName = "Cinder_MechGun_M81A";
        private const float MinOffsetSquared = 0.01f;
        private const float MinDistanceSquared = 0.25f;
        private const float MaxPitch = 1.48f;

        [HarmonyPriority(Priority.Last)]
        private static void Prefix(ProjectileCE __instance, Thing launcher, Vector2 origin, ref float shotAngle,
            float shotHeight, float shotSpeed, Thing equipment)
        {
            if (launcher is not Pawn { Spawned: true } pawn || equipment?.def?.defName != WeaponDefName ||
                !__instance.intendedTarget.IsValid ||
                __instance.def?.projectile is not ProjectilePropertiesCE { flyOverhead: false } props)
            {
                return;
            }

            Vector3 center = pawn.DrawPos;
            var casterOrigin = new Vector2(center.x, center.z);
            if ((origin - casterOrigin).sqrMagnitude < MinOffsetSquared)
            {
                return;
            }

            Vector3 target = __instance.intendedTarget.CenterVector3;
            target.y = __instance.intendedTargetHeight;
            var geometry = (casterOrigin, origin, target, shotHeight);
            float speed = Mathf.Max(shotSpeed, props.speed);
            float deltaAngle = PitchCorrection(__instance, props, geometry, speed);
            if (!float.IsNaN(deltaAngle) && !float.IsInfinity(deltaAngle))
            {
                shotAngle = Mathf.Clamp(shotAngle + deltaAngle, -MaxPitch, MaxPitch);
            }
        }

        private static float PitchCorrection(ProjectileCE projectile, ProjectilePropertiesCE props,
            (Vector2 Origin, Vector2 Muzzle, Vector3 Target, float Height) geometry, float speed)
        {
            var target = new Vector2(geometry.Target.x, geometry.Target.z);
            Vector2 oldDelta = target - geometry.Origin;
            Vector2 newDelta = target - geometry.Muzzle;
            if (oldDelta.sqrMagnitude < MinDistanceSquared || newDelta.sqrMagnitude < MinDistanceSquared ||
                Vector2.Dot(oldDelta, newDelta) <= 0f)
            {
                return float.NaN;
            }

            var oldSource = new Vector3(geometry.Origin.x, geometry.Height, geometry.Origin.y);
            var newSource = new Vector3(geometry.Muzzle.x, geometry.Height, geometry.Muzzle.y);
            var worker = projectile.TrajectoryWorker;
            return worker.ShotAngle(props, newSource, geometry.Target, speed) -
                worker.ShotAngle(props, oldSource, geometry.Target, speed);
        }
    }
}
