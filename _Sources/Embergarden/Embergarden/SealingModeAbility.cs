using RimWorld;
using UnityEngine;
using Verse;
using Verse.AI;
using Verse.Sound;

namespace Embergarden
{
    public class DefModExtension_SealingMode : DefModExtension
    {
        public ThingDef buildingDef;
    }

    public class Command_SealingMode : Command_Ability
    {
        public Command_SealingMode(Ability ability, Pawn pawn) : base(ability, pawn)
        {
        }

        public override void ProcessInput(Event ev)
        {
            if (ability == null || ability.GizmoDisabled(out _) || !Pawn.Spawned || Pawn.Map == null)
            {
                return;
            }

            ThingDef buildingDef = Pawn.kindDef?.GetModExtension<DefModExtension_SealingMode>()?.buildingDef;
            if (buildingDef == null)
            {
                return;
            }

            SoundDefOf.Tick_Tiny.PlayOneShotOnCamera();
            Find.DesignatorManager.Select(new Designator_SealingMode(ability, Pawn, buildingDef));
        }
    }

    public class Designator_SealingMode : Designator_Build
    {
        private readonly Ability ability;
        private readonly Pawn pawn;
        private readonly ThingDef buildingDef;

        public Designator_SealingMode(Ability ability, Pawn pawn, ThingDef buildingDef) : base(buildingDef)
        {
            this.ability = ability;
            this.pawn = pawn;
            this.buildingDef = buildingDef;
        }

        public override bool Visible => true;

        public override AcceptanceReport CanDesignateCell(IntVec3 c)
        {
            if (ability == null || pawn == null || !pawn.Spawned || pawn.Map == null ||
                pawn.Map != Find.CurrentMap || !ability.CanCast.Accepted)
            {
                return false;
            }

            AcceptanceReport baseReport = base.CanDesignateCell(c);
            if (!baseReport.Accepted)
            {
                return baseReport;
            }

            if (!pawn.CanReach(c, PathEndMode.OnCell, pawn.NormalMaxDanger()))
            {
                return new AcceptanceReport("NoPath".Translate());
            }

            return true;
        }

        public override void DesignateSingleCell(IntVec3 c)
        {
            if (!CanDesignateCell(c).Accepted)
            {
                return;
            }

            Map map = pawn.Map;
            if (map == null || buildingDef == null)
            {
                return;
            }

            GenSpawn.WipeExistingThings(c, placingRot, buildingDef.blueprintDef, map, DestroyMode.Deconstruct);
            Blueprint_Build blueprint = GenConstruct.PlaceBlueprintForBuild(buildingDef, c, map, placingRot,
                Faction.OfPlayer, StuffDef, sendBPSpawnedSignal: false);

            Job job = JobMaker.MakeJob(Cider_DefOf.Cinder_SealMechanoid,
                new LocalTargetInfo(blueprint.Position), new LocalTargetInfo(blueprint));
            if (!pawn.jobs.TryTakeOrderedJob(job, JobTag.Misc))
            {
                blueprint.Destroy(DestroyMode.Vanish);
                return;
            }

            ability.StartCooldown(ability.def.cooldownTicksRange.RandomInRange);
            Find.DesignatorManager.Deselect();
        }
    }
}
