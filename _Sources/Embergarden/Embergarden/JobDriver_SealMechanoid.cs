using System.Collections.Generic;
using System.Linq;
using RimWorld;
using Verse;
using Verse.AI;

namespace Embergarden
{
    public class JobDriver_SealMechanoid : JobDriver
    {
        private const TargetIndex CellInd = TargetIndex.A;
        private const TargetIndex BlueprintInd = TargetIndex.B;
        private const string StructuralDamageDef = "DMSAC_StructuralDamage";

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
            if (job.GetTarget(BlueprintInd).Thing is not Blueprint_Build blueprint ||
                !blueprint.Spawned || blueprint.BuildDef == null)
            {
                EndJobWith(JobCondition.Incompletable);
                return;
            }

            Building building = (Building)ThingMaker.MakeThing(blueprint.BuildDef);
            var activateMech = building.TryGetComp<CompUseEffect_ActivateMech>();
            if (activateMech == null || !CaptureSealedState(activateMech, blueprint))
            {
                building.Destroy(DestroyMode.Vanish);
                EndJobWith(JobCondition.Incompletable);
                return;
            }

            FinishSeal(blueprint, building);
        }

        private bool CaptureSealedState(CompUseEffect_ActivateMech activateMech, Blueprint_Build blueprint)
        {
            var rimTalkData = RimTalkSealBridge.CaptureFromPawn(pawn);
            bool? regenUnlocked = CompUseEffect_ActivateMech.GetRegeneration(pawn)?.Unlocked;
            if (!UnloadInstalledHediffs(blueprint.Position, blueprint.Map, rimTalkData?.hasVocalLink == true))
                return false;

            activateMech.sealedKindDef = pawn.kindDef;
            activateMech.sealedName = pawn.Name;
            activateMech.hasSealedRegenUnlocked = regenUnlocked.HasValue;
            activateMech.sealedRegenUnlocked = regenUnlocked.GetValueOrDefault();
            activateMech.sealedRimTalkData = rimTalkData;
            return activateMech.CaptureEquipmentAndInventory(pawn);
        }

        private void FinishSeal(Blueprint_Build blueprint, Building building)
        {
            Map map = blueprint.Map;
            IntVec3 cell = blueprint.Position;
            Rot4 rot = blueprint.Rotation;
            bool wasSelected = Find.Selector.SelectedObjectsListForReading.Contains(pawn);
            if (pawn.Faction != null) building.SetFactionDirect(pawn.Faction);

            blueprint.Destroy(DestroyMode.Vanish);
            pawn.DeSpawn(DestroyMode.Vanish);
            GenSpawn.Spawn(building, cell, map, rot);
            RimTalkSealBridge.ClearFromPawn(pawn);
            pawn.Destroy(DestroyMode.Vanish);
            if (wasSelected) Find.Selector.Select(building);
        }

        private HashSet<HediffDef> CollectInherentHediffs()
        {
            var inherent = new HashSet<HediffDef>();
            var addProps = pawn.def.GetCompProperties<CompProperties_AddHediff>();
            if (addProps?.hediffDefs != null && addProps.skipPawnKindDefs?.Contains(pawn.kindDef) != true)
                inherent.UnionWith(addProps.hediffDefs);

            if (pawn.kindDef?.startingHediffs != null)
            {
                foreach (var entry in pawn.kindDef.startingHediffs)
                {
                    if (entry?.def != null) inherent.Add(entry.def);
                }
            }
            if (pawn.kindDef?.techHediffsRequired != null)
            {
                foreach (ThingDef part in pawn.kindDef.techHediffsRequired)
                {
                    if (part != null) CollectRequiredImplantHediffs(part, inherent);
                }
            }
            return inherent;
        }

        private void CollectRequiredImplantHediffs(ThingDef part, HashSet<HediffDef> inherent)
        {
            var implant = part.GetCompProperties<CompProperties_UseEffectInstallImplant>();
            if (implant?.hediffDef != null) inherent.Add(implant.hediffDef);

            foreach (RecipeDef recipe in pawn.def.AllRecipes)
            {
                if (recipe.addsHediff != null && recipe.IsIngredient(part))
                    inherent.Add(recipe.addsHediff);
            }
        }

        private bool UnloadInstalledHediffs(IntVec3 cell, Map map, bool preserveVocalLink)
        {
            var hediffs = pawn.health?.hediffSet?.hediffs;
            if (hediffs.NullOrEmpty()) return true;

            var inherent = CollectInherentHediffs();
            foreach (Hediff hediff in hediffs.ToArray())
            {
                HediffDef def = hediff?.def;
                if (def?.spawnThingOnRemoved == null || def.isBad || inherent.Contains(def) ||
                    pawn.kindDef?.techHediffsRequired?.Contains(def.spawnThingOnRemoved) == true ||
                    def.defName == StructuralDamageDef || (preserveVocalLink && def.defName == RimTalkSealBridge.VocalLinkDef))
                    continue;

                ThingDef spawnDef = def.spawnThingOnRemoved;
                ThingDef stuff = spawnDef.MadeFromStuff ? GenStuff.DefaultStuffFor(spawnDef) : null;
                Thing item = ThingMaker.MakeThing(spawnDef, stuff);
                if (!GenPlace.TryPlaceThing(item, cell, map, ThingPlaceMode.Near))
                {
                    item.Destroy(DestroyMode.Vanish);
                    Log.Warning($"[Embergarden] 封存时无法放置卸载物品 {spawnDef.defName}");
                    return false;
                }
                pawn.health.RemoveHediff(hediff);
            }
            return true;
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
