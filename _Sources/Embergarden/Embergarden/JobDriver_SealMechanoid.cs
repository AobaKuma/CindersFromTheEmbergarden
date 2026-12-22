using System.Collections.Generic;
using RimWorld;
using Verse;
using Verse.AI;

namespace Embergarden
{
    public class JobDriver_SealMechanoid : JobDriver
    {
        private const TargetIndex CellInd = TargetIndex.A;
        private const TargetIndex BlueprintInd = TargetIndex.B;

        public override bool TryMakePreToilReservations(bool errorOnFailed)
        {
            return pawn.Reserve(job.GetTarget(BlueprintInd), job, 1, -1, null, errorOnFailed);
        }

        protected override IEnumerable<Toil> MakeNewToils()
        {
            AddFinishAction(CleanupBlueprint);
            this.FailOnDestroyedOrNull(BlueprintInd);
            this.FailOnDespawnedOrNull(BlueprintInd);
            this.FailOn(() => !pawn.Spawned || pawn.Dead || pawn.Map == null || pawn.Downed ||
                !job.GetTarget(CellInd).Cell.InBounds(pawn.Map));

            yield return Toils_Goto.GotoCell(CellInd, PathEndMode.OnCell);

            Toil seal = ToilMaker.MakeToil("Cinder_SealMechanoid");
            seal.initAction = Seal;
            seal.defaultCompleteMode = ToilCompleteMode.Instant;
            yield return seal;
        }

        private void Seal()
        {
            Thing target = job.GetTarget(BlueprintInd).Thing;
            if (target == null || target.Destroyed || !target.Spawned)
            {
                EndJobWith(JobCondition.Incompletable);
                return;
            }

            Blueprint_Build blueprint = target as Blueprint_Build;
            ThingDef buildingDef = blueprint?.BuildDef;
            if (buildingDef == null)
            {
                EndJobWith(JobCondition.Incompletable);
                return;
            }

            Map map = target.Map;
            IntVec3 cell = target.Position;
            Rot4 rot = target.Rotation;
            Faction faction = pawn.Faction;
            PawnKindDef originalKindDef = pawn.kindDef;
            bool wasSelected = Find.Selector.SelectedObjectsListForReading.Contains(pawn);

            target.Destroy(DestroyMode.Vanish);
            pawn.DeSpawn(DestroyMode.Vanish);

            Building building = (Building)ThingMaker.MakeThing(buildingDef);
            if (faction != null)
            {
                building.SetFactionDirect(faction);
            }
            GenSpawn.Spawn(building, cell, map, rot);
            CompUseEffect_ActivateMech activateMech = building.TryGetComp<CompUseEffect_ActivateMech>();
            if (activateMech != null)
            {
                activateMech.sealedKindDef = originalKindDef;
            }

            pawn.Destroy(DestroyMode.Vanish);
            if (wasSelected)
            {
                Find.Selector.Select(building);
            }
        }

        private void CleanupBlueprint(JobCondition condition)
        {
            Thing blueprint = job.GetTarget(BlueprintInd).Thing;
            if (blueprint != null && blueprint.Spawned && !blueprint.Destroyed)
            {
                blueprint.Destroy(DestroyMode.Vanish);
            }
        }
    }
}
