using System;
using System.Collections.Generic;
using System.Reflection;
using HarmonyLib;
using Verse;
using UnityEngine;
using RimWorld;

namespace Embergarden
{
    public class CompVehicleWeapon : ThingComp
    {
        private const float DefaultMuzzleSizeFactor = 0.35f;

        public Pawn pawn;

        public float CurrentAngle => _currentAngle;
        public float TargetAngle
        {
            get
            {
                if (pawn.stances.curStance is Stance_Busy busy && busy.focusTarg.IsValid)
                {
                    Vector3 targetPos;
                    if (busy.focusTarg.HasThing)
                    {
                        targetPos = busy.focusTarg.Thing.DrawPos;
                    }
                    else
                    {
                        targetPos = busy.focusTarg.Cell.ToVector3Shifted();
                    } 
					return (targetPos - pawn.DrawPos).AngleFlat();
                }
                return _turretFollowingAngle;
            }
        }

        private float _turretFollowingAngle = 0f;

        private float _turretAnglePerFrame = 0.1f;

        private float _currentAngle = 0f;
        private float _rotationSpeed = 0f;

        private Rot4 _lastRotation;
        private bool useRightBarrel;

        public static readonly Dictionary<Pawn, CompVehicleWeapon> cachedVehicldesPawns = new Dictionary<Pawn, CompVehicleWeapon>();

        public CompProperties_VehicleWeapon Props
        {
            get
            {
                return (CompProperties_VehicleWeapon)props;
            }
        }
        public override void PostSpawnSetup(bool respawningAfterLoad)
        {
            base.PostSpawnSetup(respawningAfterLoad);
            pawn = parent as Pawn;

            if (pawn == null)
            {
                Log.Error("The CompVehicleWeapon is set on a non-pawn object.");
                return;
            }

            if (pawn.equipment.Primary == null && Props.defaultWeapon != null)
            {
                Thing weapon = ThingMaker.MakeThing(Props.defaultWeapon);
                pawn.equipment.AddEquipment((ThingWithComps)weapon);
            }
            // Pawn equality is by thingID, so a stale entry from a previous load of the same save
            // can collide; Remove first so the key reference is also replaced with the live pawn.
            cachedVehicldesPawns.Remove(pawn);
            cachedVehicldesPawns[pawn] = this;
        }

        public override void PostDeSpawn(Map map, DestroyMode destroyMode = DestroyMode.Vanish)
        {
            base.PostDeSpawn(map);
            cachedVehicldesPawns.Remove((Pawn)parent);
        }
        public override void PostDestroy(DestroyMode mode, Map previousMap)
        {
            base.PostDestroy(mode, previousMap);
            cachedVehicldesPawns.Remove((Pawn)parent);
        }
        public override void CompTick()
        {
            base.CompTick();
            if (pawn == null) return;

            if (Props.turretRotationFollowPawn)
            {
                _turretFollowingAngle = pawn.Rotation.AsAngle + Props.drawData.RotationOffsetForRot(pawn.Rotation);
            }
            else
            {
                _turretFollowingAngle += _turretAnglePerFrame;
            }

            if (_lastRotation != pawn.Rotation)
            {
                _lastRotation = pawn.Rotation;
                _currentAngle = _turretFollowingAngle;
            }

            _currentAngle = Mathf.SmoothDampAngle(_currentAngle, TargetAngle, ref _rotationSpeed, Props.rotationSmoothTime);

        }
        public override void CompTickRare()
        {
            base.CompTickRare();
            _turretAnglePerFrame = Rand.Range(-0.5f, 0.5f);
        }
        public Vector3 GetOffsetByRot()
        {
            if (Props.drawData != null)
            {
                return Props.drawData.OffsetForRot(pawn.Rotation);
            }
            return Vector3.zero;
        }

        internal bool TryGetMuzzle(Vector3 drawPos, Vector3 target, Thing equipment, out Vector3 muzzle)
        {
            Vector3 center = drawPos + GetOffsetByRot();
            Vector3 direction = (target - center).Yto0().normalized;
            float drawWidth = Props.drawSize != 0f ? Props.drawSize : equipment.Graphic.drawSize.x;
            float forward = Props.muzzleOffset > 0f ? Props.muzzleOffset : drawWidth * DefaultMuzzleSizeFactor;
            muzzle = center + direction * forward;
            if (Props.dualBarrelSpacing > 0f)
            {
                var right = new Vector3(direction.z, 0f, -direction.x);
                float side = useRightBarrel ? 0.5f : -0.5f;
                muzzle += right * (Props.dualBarrelSpacing * side);
            }

            if (!muzzle.InBounds(pawn.Map)) return false;

            if (Props.dualBarrelSpacing > 0f) useRightBarrel = !useRightBarrel;
            return true;
        }
    }
    public class CompProperties_VehicleWeapon : CompProperties
    {
        public CompProperties_VehicleWeapon()
        {
            this.compClass = typeof(CompVehicleWeapon);
        }
        public DrawData drawData;
        public bool turretRotationFollowPawn = false;
        public bool horizontalFlip = false;
        public float rotationSmoothTime = 0.12f;
        public ThingDef defaultWeapon;
        public float drawSize = 0f;
        public float muzzleOffset = 0f;
        public float dualBarrelSpacing = 0f;
    }

    [HarmonyPatch(typeof(Projectile), nameof(Projectile.Launch), new[]
    {
        typeof(Thing), typeof(Vector3), typeof(LocalTargetInfo), typeof(LocalTargetInfo),
        typeof(ProjectileHitFlags), typeof(bool), typeof(Thing), typeof(ThingDef)
    })]
    internal static class Patch_VehicleMuzzleLaunch
    {
        private const float DefaultOriginTolerance = 0.08f;
        private const float SubTurretMuzzleSizeFactor = 0.40f;

        private static void Prefix(Thing launcher, ref Vector3 origin, LocalTargetInfo usedTarget, Thing equipment)
        {
            if (launcher is Pawn pawn && equipment != null && usedTarget.IsValid)
                TryOffsetOrigin(pawn, equipment, usedTarget.CenterVector3, ref origin);
        }

        internal static bool TryOffsetOrigin(Pawn pawn, Thing equipment, Vector3 target, ref Vector3 origin)
        {
            if (!pawn.Spawned) return false;

            Vector3 drawPos = pawn.DrawPos;
            if ((origin - drawPos).MagnitudeHorizontal() >= DefaultOriginTolerance) return false;

            Vector3 muzzle;
            if (equipment == pawn.equipment?.Primary && pawn.TryGetComp<CompVehicleWeapon>() is CompVehicleWeapon primary)
            {
                if (!primary.TryGetMuzzle(drawPos, target, equipment, out muzzle)) return false;
            }
            else
            {
                PawnRenderNodeProperties node = FindSubTurretNode(pawn, equipment);
                if (node == null) return false;

                Vector3 center = drawPos + (node.drawData?.OffsetForRot(pawn.Rotation) ?? Vector3.zero);
                Vector3 direction = (target - center).Yto0().normalized;
                muzzle = center + direction * (node.drawSize.x * SubTurretMuzzleSizeFactor);
                if (!muzzle.InBounds(pawn.Map)) return false;
            }

            origin = muzzle;
            return true;
        }

        private static PawnRenderNodeProperties FindSubTurretNode(Pawn pawn, Thing equipment)
        {
            List<SubTurret> turrets = pawn.TryGetComp<CompMultipleTurretGun>()?.turrets;
            if (turrets == null) return null;

            foreach (SubTurret turret in turrets)
            {
                if (turret?.turret == equipment)
                    return turret.TurretProp?.renderNodeProperties?.Find(node =>
                        node?.nodeClass != null && typeof(PawnRenderNode_SubTurretGun).IsAssignableFrom(node.nodeClass));
            }
            return null;
        }
    }

    [HarmonyPatch]
    internal static class Patch_VehicleMuzzleLaunchCE
    {
        private const string RayCastName = "RayCast";
        private static readonly List<MethodBase> LaunchMethods = FindLaunchMethods();

        private static bool Prepare() => LaunchMethods.Count > 0;

        private static IEnumerable<MethodBase> TargetMethods() => LaunchMethods;

        private static List<MethodBase> FindLaunchMethods()
        {
            var methods = new List<MethodBase>();
            Type projectile = AccessTools.TypeByName("CombatExtended.ProjectileCE");
            if (projectile == null) return methods;

            // 两版兼容包的发射与射线签名
            MethodInfo launch = AccessTools.DeclaredMethod(projectile, "Launch", new[]
            {
                typeof(Thing), typeof(Vector2), typeof(float), typeof(float), typeof(float), typeof(float),
                typeof(Thing), typeof(float)
            });
            if (launch != null) methods.Add(launch);

            MethodInfo rayCast = AccessTools.DeclaredMethod(projectile, RayCastName, new[]
            {
                typeof(Thing), typeof(VerbProperties), typeof(Vector2), typeof(float), typeof(float),
                typeof(float), typeof(float), typeof(float), typeof(float), typeof(Thing), typeof(bool)
            }) ?? AccessTools.DeclaredMethod(projectile, RayCastName, new[]
            {
                typeof(Thing), typeof(VerbProperties), typeof(Vector2), typeof(float), typeof(float),
                typeof(float), typeof(float), typeof(float), typeof(float), typeof(Thing)
            });
            if (rayCast != null) methods.Add(rayCast);
            return methods;
        }

        // 核对两版弹体的目标字段
        private static void Prefix(Thing launcher, LocalTargetInfo ___intendedTarget, MethodBase __originalMethod,
            object[] __args)
        {
            if (launcher is not Pawn pawn || !___intendedTarget.IsValid) return;

            bool isRayCast = __originalMethod.Name == RayCastName;
            int equipmentIndex = isRayCast ? 9 : 6;
            if (__args[equipmentIndex] is not Thing equipment) return;

            int originIndex = isRayCast ? 2 : 1;
            Vector2 horizontalOrigin = (Vector2)__args[originIndex];
            var origin = new Vector3(horizontalOrigin.x, 0f, horizontalOrigin.y);
            Vector3 target = ___intendedTarget.CenterVector3;
            Vector3 muzzle = origin;
            if (!Patch_VehicleMuzzleLaunch.TryOffsetOrigin(pawn, equipment, target, ref muzzle)) return;

            int rotationIndex = originIndex + 2;
            float correction = Mathf.DeltaAngle((target - muzzle).AngleFlat(), (target - origin).AngleFlat());
            __args[rotationIndex] = (float)__args[rotationIndex] + correction;
            __args[originIndex] = new Vector2(muzzle.x, muzzle.z);
        }
    }
}
