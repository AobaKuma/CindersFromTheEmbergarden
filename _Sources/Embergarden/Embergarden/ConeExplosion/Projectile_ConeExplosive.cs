using RimWorld;
using UnityEngine;
using System.Collections.Generic;
using Verse;

namespace Embergarden
{
    [StaticConstructorOnStartup]
    public class Projectile_ConeExplosive : Projectile_Explosive
    {
        protected float coneSway = 10f;
        protected Vector3 Angle => (destination - origin).normalized;
        protected float Sway => Angle.RotatedBy(coneSway).ToAngleFlat();
        protected override void Impact(Thing hitThing, bool blockedByShield = false)
        {
            ExplosiveExtension ext = def.GetModExtension<ExplosiveExtension>();
            if (def.HasModExtension<ExplosiveExtension>() && ext.directHitDamage
                && hitThing != null && !blockedByShield)
            {
                BattleLogEntry_RangedImpact entry = new BattleLogEntry_RangedImpact(
                    launcher, hitThing, intendedTarget.Thing, equipmentDef, def, targetCoverDef);
                Find.BattleLog.Add(entry);
                hitThing.TakeDamage(new DamageInfo(DamageDef, DamageAmount, ArmorPenetration,
                    Angle.ToAngleFlat(), launcher, weapon: equipmentDef,
                    intendedTarget: intendedTarget.Thing)).AssociateWithLog(entry);
            }
            base.Impact(hitThing, blockedByShield);
        }
        protected override void Explode()
        {
            DoExplosion();
            Destroy();
        }

        protected void DoExplosion()
        {
            if (this.def.HasModExtension<ExplosiveExtension>())
            {
                //Log.Message(Angle.ToAngleFlat());
                ExplosiveExtension ext = this.def.GetModExtension<ExplosiveExtension>();
                int dmg = ext.damageAmount != -1 ? ext.damageAmount : this.DamageAmount;
                float armorPen = ext.armorPen != -1 ? ext.armorPen : this.ArmorPenetration;
                IntVec3 offsetPos = Position - (Angle * ext.preExplosionOffset).ToIntVec3();
                GenExplosion.DoExplosion(center: offsetPos, Map, ext.range,
                ext.damage, this.launcher,
                dmg, armorPen, ext.sound, this.launcher.def, projectile: this.def,
                affectedAngle: new FloatRange(Angle.ToAngleFlat() - ext.swayAngle, Angle.ToAngleFlat() + ext.swayAngle),
                    doVisualEffects: ext.doVisualEffects, doSoundEffects: ext.sound != null,
                    ignoredThings: new List<Thing> { launcher },
                    propagationSpeed: ext.damage.expolosionPropagationSpeed,
                    overrideCells: ext.coneWidth > 0 ? ConeExplosionUtility.CellsInCone(offsetPos, Map, Angle, ext.range, ext.coneWidth) : null);
                if (ext.effecterOnConeCells)
                {
                    foreach (IntVec3 cell in ConeExplosionUtility.CellsInCone(
                        offsetPos, Map, Angle, ext.range, ext.coneWidth))
                        ext.effecterDef.Spawn(cell, cell, Map, 1).Cleanup();
                }
                else
                    ext.effecterDef?.Spawn(offsetPos, DestinationCell, this.Map, 1).Cleanup();
            }
            else //默認值
            {
                GenExplosion.DoExplosion(center: Position - (Angle * 2).ToIntVec3(), this.Map, 7,
                    DamageDefOf.Bullet, this.launcher,
                    30, 0.5f, weapon: launcher.def,
                    direction: Angle.ToAngleFlat(), affectedAngle: new FloatRange(Angle.ToAngleFlat() - Sway, Angle.ToAngleFlat() + Sway),
                    doVisualEffects: true, doSoundEffects: false
                    );
            }
        }

    }
    public class ExplosiveExtension : DefModExtension
    {
        public EffecterDef effecterDef = null;
        public DamageDef damage = null;
        public int damageAmount = -1;
        public float armorPen = -1;
        public float preExplosionOffset = 0;
        public float range = 0;
        public float coneWidth;
        public bool directHitDamage;
        public bool effecterOnConeCells;
        public float swayAngle = 0;
        public SoundDef sound = null;
        public bool doVisualEffects = false;
    }
}