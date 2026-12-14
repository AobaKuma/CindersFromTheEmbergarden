using System.Collections.Generic;
using RimWorld;
using UnityEngine;
using Verse;

namespace Embergarden
{
    public class CompProperties_ConeExplosive : CompProperties
    {
        public ExplosiveExtension explosion;

        public CompProperties_ConeExplosive()
        {
            compClass = typeof(CompConeExplosive);
        }
    }

    public class CompConeExplosive : ThingComp
    {
        public override void PostDestroy(DestroyMode mode, Map previousMap)
        {
            Bullet bullet = (Bullet)parent;
            ExplosiveExtension ext = ((CompProperties_ConeExplosive)props).explosion;
            Vector3 axis = bullet.ExactRotation * Vector3.forward;
            IntVec3 center = parent.Position - (axis * ext.preExplosionOffset).ToIntVec3();
            List<IntVec3> cells = ConeExplosionUtility.CellsInCone(
                center, previousMap, axis, ext.range, ext.coneWidth);
            GenExplosion.DoExplosion(center, previousMap, ext.range, ext.damage,
                bullet.Launcher, ext.damageAmount, ext.armorPen, ext.sound,
                weapon: bullet.EquipmentDef, projectile: parent.def,
                ignoredThings: new List<Thing> { bullet.Launcher },
                doVisualEffects: ext.doVisualEffects, doSoundEffects: true,
                propagationSpeed: ext.damage.expolosionPropagationSpeed,
                overrideCells: cells);
            foreach (IntVec3 cell in cells)
                ext.effecterDef.Spawn(cell, cell, previousMap, 1).Cleanup();
        }
    }
}
