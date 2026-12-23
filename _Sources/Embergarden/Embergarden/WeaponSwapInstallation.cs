using System.Collections.Generic;
using System.Linq;
using RimWorld;
using UnityEngine;
using Verse;

namespace Embergarden
{
    public class DefModExtension_WeaponSwapInstallation : DefModExtension
    {
        public ThingDef installationDef;
    }

    [StaticConstructorOnStartup]
    internal static class WeaponSwapInstallationDefSync
    {
        static WeaponSwapInstallationDefSync()
        {
            LongEventHandler.ExecuteWhenFinished(Sync);
        }

        private static void Sync()
        {
            ThingDef stilt = DefDatabase<ThingDef>.GetNamedSilentFail("Cinder_StiltCrossbowBuilding");
            CompProperties_UseEffect_ActivateMech props = stilt?.GetCompProperties<CompProperties_UseEffect_ActivateMech>();
            if (props == null || props.swapWeapons.NullOrEmpty()) return;

            foreach (ThingDef siteDef in SiteDefs(props))
            {
                siteDef.costList = props.costList == null
                    ? null
                    : props.costList.Select(cost => new ThingDefCountClass(cost.thingDef, cost.count)).ToList();
                siteDef.SetStatBaseValue(StatDefOf.WorkToBuild, props.swapDurationTicks);
                if (siteDef.frameDef != null)
                    siteDef.frameDef.thingClass = typeof(Frame_WeaponSwapInstallation);
            }
        }

        private static IEnumerable<ThingDef> SiteDefs(CompProperties_UseEffect_ActivateMech props)
        {
            foreach (ThingDef weapon in props.swapWeapons)
            {
                ThingDef siteDef = weapon?.GetModExtension<DefModExtension_WeaponSwapInstallation>()?.installationDef;
                if (siteDef != null) yield return siteDef;
            }
        }
    }

    public class Frame_WeaponSwapInstallation : Frame
    {
        protected override void DrawAt(Vector3 drawLoc, bool flip = false)
        {
            base.DrawAt(drawLoc, flip);
            Graphic ghost = BuildDef?.blueprintDef?.graphic;
            if (ghost != null) ghost.Draw(drawLoc, Rotation, this);
        }
    }

    public class Building_WeaponSwapInstallation : Building
    {
        protected override int MinTickIntervalRate => 1;

        protected override void Tick()
        {
            base.Tick();
            if (!Spawned || Map == null) return;

            CompUseEffect_ActivateMech target = null;
            foreach (Building building in Map.listerBuildings.allBuildingsColonist)
            {
                CompUseEffect_ActivateMech comp = building.TryGetComp<CompUseEffect_ActivateMech>();
                if (comp == null || !comp.HasPendingWeaponSwap) continue;
                if (comp.PendingSwapInstallationDef != def || comp.PendingSwapSite != Position) continue;
                target = comp;
                break;
            }

            if (target == null)
            {
                Destroy(DestroyMode.Vanish);
                return;
            }

            target.CompleteWeaponSwap();
            if (!Destroyed) Destroy(DestroyMode.Vanish);
        }
    }
}
