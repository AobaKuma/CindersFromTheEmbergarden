using System.Collections.Generic;
using RimWorld;
using UnityEngine;
using Verse;

namespace Embergarden
{
    public class CinderPenetrationExtension : DefModExtension
    {
        public int cells = 3;
        public float initialPenetrationDamageFactor = 0.5f;
        public float enemyDamageRetention = 0.67f;
        public float buildingDamageFactor = 0.01f;
        public int maxPenetrationTargets = 3;
    }

    public class Projectile_CinderPenetratingBullet : Bullet
    {
        private bool penetrating;

        private static FleckDef longDustDef;

        private static FleckDef LongDustDef
        {
            get
            {
                if (longDustDef == null)
                {
                    longDustDef = DefDatabase<FleckDef>.GetNamedSilentFail("Cinder_2A72A_RecoillessDustLong");
                }

                return longDustDef;
            }
        }

        public override void ExposeData()
        {
            base.ExposeData();
            Scribe_Values.Look(ref penetrating, "CinderPenetrating", false);
        }

        protected override void Impact(Thing hitThing, bool blockedByShield = false)
        {
            if (penetrating)
            {
                Destroy();
                return;
            }

            if (blockedByShield)
            {
                base.Impact(hitThing, blockedByShield);
                return;
            }

            Map map = Map;
            IntVec3 position = Position;

            if (hitThing == null)
            {
                ContinueWithoutDamage(map, position);
                return;
            }

            if (!(hitThing is Pawn primary) ||
                launcher == null ||
                !primary.HostileTo(launcher))
            {
                base.Impact(hitThing, blockedByShield);
                return;
            }

            CinderPenetrationExtension extension = def.GetModExtension<CinderPenetrationExtension>();
            int cells = extension?.cells ?? 3;
            float initialFactor = extension?.initialPenetrationDamageFactor ?? 0.5f;
            float enemyRetention = extension?.enemyDamageRetention ?? 0.67f;
            float buildingFactor = extension?.buildingDamageFactor ?? 0.01f;
            int maxTargets = extension?.maxPenetrationTargets ?? 3;

            ApplyBulletDamage(primary, 1f);
            NotifyBulletImpact(primary, map, position);

            Vector3 direction = new Vector3(destination.x - origin.x, 0f, destination.z - origin.z);
            if (cells > 0 && direction.sqrMagnitude > 0.0001f)
            {
                direction.Normalize();
                IntVec3 end = (position.ToVector3Shifted() + direction * cells).ToIntVec3();
                List<IntVec3> line = GenSight.BresenhamCellsBetween(position, end);
                float factor = initialFactor;
                int penetratedTargets = 0;
                IntVec3 visualEnd = end;

                for (int i = 0; i < line.Count; i++)
                {
                    IntVec3 cell = line[i];
                    if (cell == position || !cell.InBounds(map))
                    {
                        continue;
                    }

                    SpawnPenetrationDust(cell, map);
                    List<Thing> things = cell.GetThingList(map);
                    bool stop = false;
                    for (int j = 0; j < things.Count; j++)
                    {
                        Thing thing = things[j];
                        if (thing == primary)
                        {
                            continue;
                        }

                        if (thing is Pawn pawn && pawn.HostileTo(launcher))
                        {
                            if (penetratedTargets >= maxTargets)
                            {
                                stop = true;
                                visualEnd = cell;
                                break;
                            }

                            ApplyBulletDamage(pawn, factor);
                            penetratedTargets++;
                            factor *= enemyRetention;
                            if (penetratedTargets >= maxTargets)
                            {
                                stop = true;
                                visualEnd = cell;
                                break;
                            }
                        }
                        else if (thing is Building building)
                        {
                            // Subsequent building damage is always 1% of the original damage.
                            ApplyBulletDamage(building, buildingFactor);
                            if (building.def.passability == Traversability.Impassable)
                            {
                                stop = true;
                                visualEnd = cell;
                                break;
                            }
                        }
                    }

                    if (stop)
                    {
                        break;
                    }
                }

                BeginVisualPenetration(position, visualEnd);
                return;
            }

            Destroy();
        }

        private void ContinueWithoutDamage(Map map, IntVec3 position)
        {
            CinderPenetrationExtension extension = def.GetModExtension<CinderPenetrationExtension>();
            int cells = extension?.cells ?? 3;
            Vector3 direction = new Vector3(destination.x - origin.x, 0f, destination.z - origin.z);
            if (cells <= 0 || direction.sqrMagnitude <= 0.0001f)
            {
                base.Impact(null);
                return;
            }

            direction.Normalize();
            IntVec3 end = (position.ToVector3Shifted() + direction * cells).ToIntVec3();
            List<IntVec3> line = GenSight.BresenhamCellsBetween(position, end);
            IntVec3 visualEnd = end;

            SpawnPenetrationDust(position, map);
            for (int i = 0; i < line.Count; i++)
            {
                IntVec3 cell = line[i];
                if (cell == position || !cell.InBounds(map))
                {
                    continue;
                }

                SpawnPenetrationDust(cell, map);
                List<Thing> things = cell.GetThingList(map);
                bool stop = false;
                for (int j = 0; j < things.Count; j++)
                {
                    if (things[j] is Building building &&
                        building.def.passability == Traversability.Impassable)
                    {
                        visualEnd = cell;
                        stop = true;
                        break;
                    }
                }

                if (stop)
                {
                    break;
                }
            }

            BeginVisualPenetration(position, visualEnd);
        }

        private void BeginVisualPenetration(IntVec3 start, IntVec3 end)
        {
            if (start == end)
            {
                Destroy();
                return;
            }

            penetrating = true;
            HitFlags = ProjectileHitFlags.None;
            origin = start.ToVector3Shifted();
            destination = end.ToVector3Shifted();
            ticksToImpact = Mathf.Max(1, Mathf.CeilToInt(StartingTicksToImpact));
            lifetime = ticksToImpact;
        }

        private static void SpawnPenetrationDust(IntVec3 cell, Map map)
        {
            if (!cell.InBounds(map))
            {
                return;
            }

            // Match the heavier dust/smoke read of the canister burst while
            // keeping the cost to two flecks per traversed cell.
            FleckMaker.ThrowDustPuff(cell, map, Rand.Range(1.6f, 2.2f));
            FleckDef longDust = LongDustDef;
            if (longDust == null)
            {
                return;
            }

            FleckCreationData data = FleckMaker.GetDataStatic(
                cell.ToVector3() + new Vector3(Rand.Value, 0f, Rand.Value),
                map,
                longDust,
                Rand.Range(4f, 6f));
            data.rotationRate = Rand.Range(-60f, 60f);
            data.velocityAngle = Rand.Range(0f, 360f);
            data.velocitySpeed = Rand.Range(0.6f, 0.75f);
            map.flecks.CreateFleck(data);
        }

        private void ApplyBulletDamage(Thing target, float factor)
        {
            if (target == null || target.Destroyed || factor <= 0f)
            {
                return;
            }

            BattleLogEntry_RangedImpact log = new BattleLogEntry_RangedImpact(
                launcher,
                target,
                intendedTarget.Thing,
                equipmentDef,
                def,
                targetCoverDef);
            Find.BattleLog.Add(log);

            bool instigatorGuilty = !(launcher is Pawn pawn) || !pawn.Drafted;
            DamageInfo dinfo = new DamageInfo(
                DamageDef,
                DamageAmount * factor,
                ArmorPenetration,
                ExactRotation.eulerAngles.y,
                launcher,
                null,
                equipmentDef,
                DamageInfo.SourceCategory.ThingOrUnknown,
                intendedTarget.Thing,
                instigatorGuilty);
            dinfo.SetWeaponQuality(equipmentQuality);
            target.TakeDamage(dinfo).AssociateWithLog(log);
            (target as Pawn)?.stances?.stagger.Notify_BulletImpact(this);

            foreach (ExtraDamage extraDamage in ExtraDamages)
            {
                if (!Rand.Chance(extraDamage.chance))
                {
                    continue;
                }

                DamageInfo extraInfo = new DamageInfo(
                    extraDamage.def,
                    extraDamage.amount * factor,
                    extraDamage.AdjustedArmorPenetration(),
                    ExactRotation.eulerAngles.y,
                    launcher,
                    null,
                    equipmentDef,
                    DamageInfo.SourceCategory.ThingOrUnknown,
                    intendedTarget.Thing,
                    instigatorGuilty);
                extraInfo.SetWeaponQuality(equipmentQuality);
                target.TakeDamage(extraInfo).AssociateWithLog(log);
            }
        }

        private void NotifyBulletImpact(Thing hitThing, Map map, IntVec3 position)
        {
            BulletImpactData impactData = new BulletImpactData
            {
                bullet = this,
                hitThing = hitThing,
                impactPosition = position
            };
            hitThing?.Notify_BulletImpactNearby(impactData);
            for (int i = 0; i < 9; i++)
            {
                IntVec3 c = position + GenRadial.RadialPattern[i];
                if (!c.InBounds(map))
                {
                    continue;
                }

                List<Thing> thingList = c.GetThingList(map);
                for (int j = 0; j < thingList.Count; j++)
                {
                    if (thingList[j] != hitThing)
                    {
                        thingList[j].Notify_BulletImpactNearby(impactData);
                    }
                }
            }
        }
    }
}
