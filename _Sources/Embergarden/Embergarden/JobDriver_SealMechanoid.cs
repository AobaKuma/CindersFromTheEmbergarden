using System;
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
            var unloadedImplants = new List<Thing>();
            if (activateMech == null || !CaptureSealedState(activateMech, blueprint, unloadedImplants))
            {
                building.Destroy(DestroyMode.Vanish);
                DropUnloadedImplants(unloadedImplants, blueprint.Position, blueprint.Map, null);
                EndJobWith(JobCondition.Incompletable);
                return;
            }

            FinishSeal(blueprint, building, unloadedImplants);
        }

        private bool CaptureSealedState(CompUseEffect_ActivateMech activateMech,
            Blueprint_Build blueprint, List<Thing> unloadedImplants)
        {
            var rimTalkData = RimTalkSealBridge.CaptureFromPawn(pawn);
            bool? regenUnlocked = CompUseEffect_ActivateMech.GetRegeneration(pawn)?.Unlocked;
            if (!UnloadInstalledHediffs(rimTalkData?.hasVocalLink == true, unloadedImplants))
                return false;

            activateMech.sealedKindDef = pawn.kindDef;
            activateMech.sealedName = pawn.Name;
            activateMech.hasSealedRegenUnlocked = regenUnlocked.HasValue;
            activateMech.sealedRegenUnlocked = regenUnlocked.GetValueOrDefault();
            activateMech.sealedRimTalkData = rimTalkData;
            return activateMech.CaptureEquipmentAndInventory(pawn);
        }

        private void FinishSeal(Blueprint_Build blueprint, Building building, List<Thing> unloadedImplants)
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

            // Sealing is a removal, not a death. Do not call Kill; some implant
            // mods drop their implants on death and would duplicate the items we
            // already unloaded above.
            pawn.Destroy(DestroyMode.Vanish);
            DropUnloadedImplants(unloadedImplants, cell, map, building);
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

        private bool UnloadInstalledHediffs(bool preserveVocalLink, List<Thing> unloadedImplants)
        {
            var hediffs = pawn.health?.hediffSet?.hediffs;
            if (hediffs.NullOrEmpty()) return true;

            var inherent = CollectInherentHediffs();
            foreach (Hediff hediff in hediffs.ToArray())
            {
                HediffDef def = hediff?.def;
                if (def?.spawnThingOnRemoved == null || inherent.Contains(def) ||
                    pawn.kindDef?.techHediffsRequired?.Contains(def.spawnThingOnRemoved) == true ||
                    def.defName == StructuralDamageDef || (preserveVocalLink && def.defName == RimTalkSealBridge.VocalLinkDef))
                    continue;

                ThingDef spawnDef = def.spawnThingOnRemoved;
                ThingDef stuff = spawnDef.MadeFromStuff ? GenStuff.DefaultStuffFor(spawnDef) : null;
                Thing item = ThingMaker.MakeThing(spawnDef, stuff);
                unloadedImplants.Add(item);
                pawn.health.RemoveHediff(hediff);
            }
            return true;
        }

        private static void DropUnloadedImplants(List<Thing> items, IntVec3 cell, Map map, Building building)
        {
            if (items.NullOrEmpty() || map == null)
            {
                return;
            }

            for (int i = 0; i < items.Count; i++)
            {
                Thing item = items[i];
                if (item == null || item.Destroyed)
                {
                    continue;
                }

                IntVec3 dropCell = building != null ? building.InteractionCell : cell;
                Predicate<IntVec3> validator = building == null
                    ? (Predicate<IntVec3>)null
                    : c => !building.OccupiedRect().Contains(c);
                if (GenPlace.TryPlaceThing(item, dropCell, map, ThingPlaceMode.Near, out _, extraValidator: validator))
                {
                    continue;
                }

                Log.Warning($"[Embergarden] 封存时无法放置卸载物品 {item.def.defName}");
                item.Destroy(DestroyMode.Vanish);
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
