using HarmonyLib;
using RimWorld;
using UnityEngine;
using Verse;

namespace Embergarden
{
    public class CompProperties_HellfireLauncher : CompProperties
    {
        public FleckDef backblastFleck;
        public FleckDef backblastSmokeFleck;
        public ThingDef emptyDropDef;
        public int ejectionDelayTicks = 15;

        public CompProperties_HellfireLauncher() => compClass = typeof(CompHellfireLauncher);
    }

    public class CompHellfireLauncher : ThingComp
    {
        private CompProperties_HellfireLauncher Props => (CompProperties_HellfireLauncher)props;

        public void Notify_Fired(Pawn shooter, Vector3 backwards)
        {
            if (!shooter.Spawned) return;
            Map map = shooter.Map;
            HellfireLaunchEffects.EmitBackblast(shooter, backwards, map, Props.backblastFleck, Props.backblastSmokeFleck);
            if (Props.emptyDropDef == null) return;

            var tube = (Projectile_HellfireEmptyDrop)GenSpawn.Spawn(Props.emptyDropDef, shooter.Position, map);
            // The apparel is consumed by the shot. The tube owns the delay once it has been spawned.
            tube.ScheduleThrow(shooter, backwards, Props.ejectionDelayTicks);
        }
    }

    [StaticConstructorOnStartup]
    internal static class HellfireLauncherDefSetup
    {
        static HellfireLauncherDefSetup()
        {
            ThingDef launcher = DefDatabase<ThingDef>.GetNamedSilentFail("Cinder_HellfireATGM");
            if (launcher == null || launcher.GetCompProperties<CompProperties_HellfireLauncher>() != null) return;

            launcher.comps.Add(new CompProperties_HellfireLauncher
            {
                backblastFleck = DefDatabase<FleckDef>.GetNamed("Cinder_HellfireBackblastFlame"),
                backblastSmokeFleck = DefDatabase<FleckDef>.GetNamed("Cinder_HellfireBackblastSmoke"),
                emptyDropDef = DefDatabase<ThingDef>.GetNamed("Cinder_HellfireATGM_EmptyDrop")
            });
        }
    }

    [HarmonyPatch(typeof(Verb_LaunchProjectile), "TryCastShot")]
    internal static class HellfireLauncherShotPatch
    {
        public static void Prefix(Verb_LaunchProjectile __instance,
            out (CompHellfireLauncher Launcher, Pawn Shooter, Vector3 Backwards) __state)
        {
            __state = default;
            LocalTargetInfo target = __instance.CurrentTarget;
            if (!target.IsValid || __instance.verbProps.defaultProjectile?.defName != "CinderBullet_Hellfire"
                || __instance.EquipmentSource?.TryGetComp<CompHellfireLauncher>() is not CompHellfireLauncher launcher
                || __instance.CasterPawn is not Pawn shooter || !shooter.Spawned) return;

            // Capture the launcher before vanilla can consume the last charge and destroy it.
            Vector3 backwards = shooter.DrawPos - target.CenterVector3;
            backwards.y = 0f;
            __state = (launcher, shooter, backwards.normalized);
        }

        public static void Postfix(bool __result,
            (CompHellfireLauncher Launcher, Pawn Shooter, Vector3 Backwards) __state)
        {
            if (__result)
                __state.Launcher?.Notify_Fired(__state.Shooter, __state.Backwards);
        }
    }
}
