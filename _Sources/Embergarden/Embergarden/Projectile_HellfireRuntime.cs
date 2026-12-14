using RimWorld;
using UnityEngine;
using Verse;

namespace Embergarden
{
    public class CompProperties_HellfireMissileRuntime : CompProperties
    {
        public FleckDef exhaustFleck;
        public FleckDef smokeFleck;
        public FleckDef backblastFleck;
        public FleckDef backblastSmokeFleck;
        public ThingDef spentLauncherDef;
        public ThingDef spentLauncherProjectileDef;
        public int spentLauncherDelayTicks = 15;

        public CompProperties_HellfireMissileRuntime() => compClass = typeof(CompHellfireMissileRuntime);
    }

    public class CompHellfireMissileRuntime : ThingComp
    {
        private CompProperties_HellfireMissileRuntime Props => (CompProperties_HellfireMissileRuntime)props;
        private bool launcherProcessed;
        private int ticks;

        public override void CompTick()
        {
            base.CompTick();
            if (!(parent is Projectile projectile) || !projectile.Spawned) return;
            ticks++;
            Vector3 direction = projectile.ExactRotation * Vector3.forward;
            Vector3 exhaust = projectile.DrawPos - direction * 0.45f;
            if (Props.exhaustFleck != null)
            {
                FleckCreationData flame = FleckMaker.GetDataStatic(exhaust, projectile.Map, Props.exhaustFleck, Rand.Range(0.9f, 1.25f));
                flame.rotation = Rand.Range(0f, 360f);
                projectile.Map.flecks.CreateFleck(flame);
            }
            if (Props.smokeFleck != null && ticks % 2 == 0)
            {
                FleckCreationData smoke = FleckMaker.GetDataStatic(exhaust, projectile.Map, Props.smokeFleck, Rand.Range(0.55f, 0.85f));
                smoke.rotation = Rand.Range(0f, 360f);
                projectile.Map.flecks.CreateFleck(smoke);
            }
            if (!launcherProcessed)
            {
                launcherProcessed = true;
                LeaveSpentLauncher(projectile);
            }
        }

        private void LeaveSpentLauncher(Projectile projectile)
        {
            if (projectile.Launcher == null || !projectile.Launcher.Spawned) return;
            Thing launcher = projectile.Launcher;
            ThingDef turretDef = DefDatabase<ThingDef>.GetNamedSilentFail("Cinder_Turret_HellfireATGM");
            // Manned turrets credit the operator as Launcher, and the turret as EquipmentDef.
            bool fromTurret = turretDef != null && (launcher.def == turretDef || projectile.EquipmentDef == turretDef);
            bool fromHellfire = fromTurret
                || projectile.EquipmentDef?.defName == "Cinder_HellfireATGM"
                || projectile.EquipmentDef?.defName == "Cinder_Gun_HellfireATGM";
            if (!fromHellfire) return;

            Map map = launcher.Map;
            Building turret = null;
            if (fromTurret)
            {
                turret = launcher as Building;
                if (turret == null)
                {
                    foreach (Thing candidate in map.listerThings.ThingsOfDef(turretDef))
                    {
                        if (candidate.TryGetComp<CompMannable>()?.ManningPawn == launcher)
                        {
                            turret = candidate as Building;
                            break;
                        }
                    }
                }
            }

            Vector3 backwards = -(projectile.ExactRotation * Vector3.forward);
            EmitBackblast(turret ?? launcher, backwards, map);
            if (Props.spentLauncherDef == null) return;
            if (fromTurret)
            {
                if (turret != null)
                {
                    IntVec3 position = turret.Position;
                    turret.Destroy(DestroyMode.Vanish);
                    GenSpawn.Spawn(ThingMaker.MakeThing(Props.spentLauncherDef), position, map);
                }
                // Deployed tubes stay at the emplacement, never thrown by their operator.
                return;
            }

            if (launcher is Pawn pawn && Props.spentLauncherProjectileDef != null)
            {
                Projectile_HellfireEmptyDrop tossed = (Projectile_HellfireEmptyDrop)ThingMaker.MakeThing(Props.spentLauncherProjectileDef);
                GenSpawn.Spawn(tossed, pawn.Position, map);
                // The independent projectile owns the delay, even if the missile hits immediately.
                tossed.ScheduleThrow(pawn, backwards, Props.spentLauncherDelayTicks);
                return;
            }
            GenPlace.TryPlaceThing(ThingMaker.MakeThing(Props.spentLauncherDef), launcher.Position, map, ThingPlaceMode.Near);
        }

        private void EmitBackblast(Thing source, Vector3 backwards, Map map)
        {
            Vector3 origin = source.DrawPos + backwards * 0.45f;
            float angle = Mathf.Atan2(backwards.x, backwards.z) * Mathf.Rad2Deg;
            for (int i = 0; i < 8; i++)
            {
                Vector3 at = origin + backwards * (i * 0.16f);
                if (!at.ToIntVec3().InBounds(map)) continue;
                if (Props.backblastFleck != null)
                {
                    FleckCreationData flame = FleckMaker.GetDataStatic(at, map, Props.backblastFleck, 1.15f - i * 0.07f);
                    flame.rotation = angle;
                    flame.velocityAngle = angle + Rand.Range(-10f, 10f);
                    flame.velocitySpeed = Rand.Range(7f, 10f);
                    map.flecks.CreateFleck(flame);
                }
                if (Props.backblastSmokeFleck != null && i % 2 == 0)
                {
                    FleckCreationData smoke = FleckMaker.GetDataStatic(at, map, Props.backblastSmokeFleck, Rand.Range(0.8f, 1.3f));
                    smoke.rotation = Rand.Range(0f, 360f);
                    smoke.velocityAngle = angle + Rand.Range(-18f, 18f);
                    smoke.velocitySpeed = Rand.Range(3f, 5f);
                    map.flecks.CreateFleck(smoke);
                }
            }
        }

        public override void PostExposeData()
        {
            base.PostExposeData();
            Scribe_Values.Look(ref launcherProcessed, "hellfireLauncherProcessed", false);
            Scribe_Values.Look(ref ticks, "hellfireMissileTicks", 0);
        }
    }

    // Native grenade flight and item spawning, with a delayed release and an uncapped visible arc.
    public class Projectile_HellfireEmptyDrop : Projectile_SpawnsThing
    {
        private int releaseTick;
        private bool released;
        private Vector3 throwDirection;

        public void ScheduleThrow(Pawn shooter, Vector3 backwards, int delayTicks)
        {
            throwDirection = backwards;
            releaseTick = Find.TickManager.TicksGame + Mathf.Max(0, delayTicks);
            LaunchFrom(shooter);
        }

        private void LaunchFrom(Thing shooter)
        {
            IntVec3 dropCell = shooter.Position;
            for (float distance = 3.6f; distance >= 1f; distance -= 0.5f)
            {
                IntVec3 candidate = (shooter.Position.ToVector3Shifted() + throwDirection * distance).ToIntVec3();
                if (candidate.InBounds(Map) && candidate.Standable(Map)
                    && GenSight.LineOfSight(shooter.Position, candidate, Map))
                {
                    dropCell = candidate;
                    break;
                }
            }
            Position = shooter.Position;
            LocalTargetInfo landing = new LocalTargetInfo(dropCell);
            base.Launch(shooter, shooter.DrawPos, landing, landing, ProjectileHitFlags.None,
                preventFriendlyFire: true, equipment: null, targetCoverDef: null);
        }

        protected override void Tick()
        {
            if (!released)
            {
                if (Find.TickManager.TicksGame < releaseTick) return;
                released = true;
                // Follow a moving shooter during the hold, then launch from their current position.
                // If they despawn/die, retain the original valid launch rather than losing the tube.
                if (launcher != null && launcher.Spawned && launcher.Map == Map)
                    LaunchFrom(launcher);
            }
            base.Tick();
        }

        protected override void DrawAt(Vector3 drawLoc, bool flip = false)
        {
            float progress = released ? DistanceCoveredFractionArc : 0f;
            if (!released && launcher != null && launcher.Spawned && launcher.Map == Map)
            {
                float altitude = drawLoc.y;
                drawLoc = launcher.DrawPos;
                drawLoc.y = altitude;
            }
            float height = 0.65f * (1f - progress)
                + def.projectile.arcHeightFactor * GenMath.InverseParabola(progress);
            Vector3 elevated = drawLoc + Vector3.forward * height;
            float angle = Mathf.Atan2(throwDirection.x, throwDirection.z) * Mathf.Rad2Deg + progress * 360f;
            Graphics.DrawMesh(MeshPool.GridPlane(def.graphicData.drawSize), elevated,
                Quaternion.AngleAxis(angle, Vector3.up), DrawMat, 0);
        }

        public override void ExposeData()
        {
            base.ExposeData();
            Scribe_Values.Look(ref releaseTick, "hellfireTubeReleaseTick", 0);
            Scribe_Values.Look(ref released, "hellfireTubeReleased", false);
            Scribe_Values.Look(ref throwDirection, "hellfireTubeThrowDirection");
        }
    }
}