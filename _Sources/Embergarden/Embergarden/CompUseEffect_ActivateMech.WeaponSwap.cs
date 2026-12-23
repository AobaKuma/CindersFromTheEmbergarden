using System;
using System.Collections.Generic;
using System.Linq;
using HarmonyLib;
using RimWorld;
using UnityEngine;
using Verse;

namespace Embergarden
{
    public partial class CompUseEffect_ActivateMech
    {
        private const string CeAmmoUserType = "CombatExtended.CompAmmoUser";
        private ThingDef pendingSwapWeaponDef;
        private int swapTicksRemaining;
        private List<ThingDefCountClass> paidSwapCosts;
        private List<Thing> swapDrops;

        private ThingWithComps SealedWeapon => hasSealedWeaponState && sealedWeaponContainer?.Count > 0
            ? sealedWeaponContainer[0] as ThingWithComps
            : null;

        private bool CanOrderSwap => parent.Spawned && parent.Faction == Faction.OfPlayer
            && Props.swapDurationTicks > 0 && !Props.swapWeapons.NullOrEmpty() && !Props.costList.NullOrEmpty();

        private TaggedString SwapProgress => "Cinder_WeaponSwapProgress".Translate(
            pendingSwapWeaponDef.LabelCap, swapTicksRemaining.ToStringTicksToPeriod());

        private void ExposeWeaponSwap()
        {
            Scribe_Defs.Look(ref pendingSwapWeaponDef, "pendingSwapWeaponDef");
            Scribe_Values.Look(ref swapTicksRemaining, "swapTicksRemaining");
            Scribe_Collections.Look(ref paidSwapCosts, "paidSwapCosts", LookMode.Deep);
            Scribe_Collections.Look(ref swapDrops, "swapDrops", LookMode.Deep);
        }

        public override void PostDraw()
        {
            base.PostDraw();
            ThingWithComps weapon = SealedWeapon;
            if (weapon == null) return;

            var vehicleProps = Props.pawnKindDef?.race.GetCompProperties<CompProperties_VehicleWeapon>();
            if (vehicleProps == null) return;

            Rot4 facing = parent.Rotation;
            DrawData drawData = CompVehicleWeapon.GetDrawData(vehicleProps, weapon.def);
            Vector3 location = Patch_DrawVehicleTurret.GetDrawLocation(parent.DrawPos, facing, drawData);
            Patch_DrawVehicleTurret.DrawWeapon(weapon, location, facing.AsAngle, weapon.def.graphicData.drawSize);
        }

        public override IEnumerable<Gizmo> CompGetGizmosExtra()
        {
            foreach (Gizmo gizmo in base.CompGetGizmosExtra()) yield return gizmo;
            if (!CanOrderSwap) yield break;

            bool inProgress = pendingSwapWeaponDef != null;
            var command = new Command_Action
            {
                defaultLabel = (inProgress ? "Cinder_WeaponSwapCancel" : "Cinder_WeaponSwap").Translate(),
                defaultDesc = (inProgress ? "Cinder_WeaponSwapCancelDesc" : "Cinder_WeaponSwapDesc").Translate(),
                icon = (pendingSwapWeaponDef ?? Props.swapWeapons[0]).uiIcon,
                action = inProgress ? CancelWeaponSwap : ShowWeaponSwapMenu
            };
            yield return command;
        }

        public override string CompInspectStringExtra()
        {
            if (pendingSwapWeaponDef != null) return SwapProgress;
            if (!swapDrops.NullOrEmpty()) return "Cinder_WeaponSwapDropBlocked".Translate();
            return base.CompInspectStringExtra();
        }

        private void ShowWeaponSwapMenu()
        {
            if (!CanOrderSwap || pendingSwapWeaponDef != null) return;
            ThingDef current = SealedWeapon?.def;
            var options = new List<FloatMenuOption>();
            foreach (ThingDef weapon in Props.swapWeapons)
            {
                string labelKey = "Cinder_WeaponSwapOption_" + weapon.defName;
                TaggedString label = labelKey.TryTranslate(out TaggedString translated) ? translated : weapon.LabelCap;
                options.Add(weapon == current
                    ? new FloatMenuOption("Cinder_WeaponSwapCurrent".Translate(label), null)
                    : new FloatMenuOption(label, () => StartWeaponSwap(weapon)));
            }
            Find.WindowStack.Add(new FloatMenu(options));
        }

        private void StartWeaponSwap(ThingDef weapon)
        {
            if (!CanOrderSwap || pendingSwapWeaponDef != null || weapon == SealedWeapon?.def) return;

            var plan = new Dictionary<Thing, int>();
            foreach (ThingDefCountClass cost in Props.costList)
            {
                int missing = PlanMaterialCost(cost, plan);
                if (missing <= 0) continue;
                Messages.Message("Cinder_WeaponSwapMissing".Translate(cost.thingDef.LabelCap, missing),
                    parent, MessageTypeDefOf.RejectInput, false);
                return;
            }

            paidSwapCosts = Props.costList.Select(cost => new ThingDefCountClass(cost.thingDef, cost.count)).ToList();
            foreach (var entry in plan) entry.Key.SplitOff(entry.Value).Destroy(DestroyMode.Vanish);
            pendingSwapWeaponDef = weapon;
            swapTicksRemaining = Props.swapDurationTicks;
        }

        private int PlanMaterialCost(ThingDefCountClass cost, Dictionary<Thing, int> plan)
        {
            Map map = parent.Map;
            int remaining = cost.count;
            foreach (Thing thing in map.listerThings.ThingsOfDef(cost.thingDef))
            {
                if (!IsAvailableMaterial(thing, map)) continue;
                plan.TryGetValue(thing, out int plannedCount);
                int take = Math.Min(remaining, thing.stackCount - plannedCount);
                if (take <= 0) continue;
                plan[thing] = plannedCount + take;
                remaining -= take;
                if (remaining == 0) break;
            }
            return remaining;
        }

        private static bool IsAvailableMaterial(Thing thing, Map map)
        {
            if (!thing.Spawned || thing.Map != map || thing.IsForbidden(Faction.OfPlayer)) return false;
            IntVec3 cell = thing.Position;
            if (cell.Fogged(map) || cell.GetEdifice(map)?.Faction?.HostileTo(Faction.OfPlayer) == true) return false;

            ISlotGroupParent storage = map.haulDestinationManager.SlotGroupParentAt(cell);
            if (storage is Thing building && building.Faction != Faction.OfPlayer) return false;
            return map.areaManager.Home[cell] || storage is Zone_Stockpile || storage is Building_Storage;
        }

        public override void CompTick()
        {
            base.CompTick();
            if (pendingSwapWeaponDef != null && --swapTicksRemaining <= 0)
                CompleteWeaponSwap();
            else if (pendingSwapWeaponDef == null && !paidSwapCosts.NullOrEmpty())
                CancelWeaponSwap();

            if (!swapDrops.NullOrEmpty() && parent.IsHashIntervalTick(GenTicks.TicksPerRealSecond))
                DropSwapReturns(parent.Map);
        }

        private void CancelWeaponSwap()
        {
            QueueMaterialReturns(1f);
            ClearWeaponSwap();
            DropSwapReturns(parent.Map);
        }

        private void CompleteWeaponSwap()
        {
            ThingWithComps oldWeapon = SealedWeapon;
            ThingDef newDef = pendingSwapWeaponDef;
            Thing newWeapon = ThingMaker.MakeThing(newDef);
            if (oldWeapon != null) WeaponContainer.Remove(oldWeapon);
            bool stored = WeaponContainer.TryAdd(newWeapon, canMergeWithExistingStacks: false);
            if (!stored || !TryQueueCeAmmo(oldWeapon))
            {
                if (stored) WeaponContainer.Remove(newWeapon);
                newWeapon.Destroy(DestroyMode.Vanish);
                if (oldWeapon != null) WeaponContainer.TryAdd(oldWeapon, canMergeWithExistingStacks: false);
                CancelWeaponSwap();
                Messages.Message("Cinder_WeaponSwapFailed".Translate(), parent, MessageTypeDefOf.RejectInput, false);
                return;
            }

            if (oldWeapon != null)
            {
                oldWeapon.Destroy(DestroyMode.Vanish);
                QueueMaterialReturns(Props.refundRatio);
            }
            hasSealedWeaponState = true;
            ClearWeaponSwap();
            DropSwapReturns(parent.Map);
            Messages.Message("Cinder_WeaponSwapComplete".Translate(newDef.LabelCap), parent, MessageTypeDefOf.NeutralEvent, false);
        }

        private void ClearWeaponSwap()
        {
            paidSwapCosts = null;
            pendingSwapWeaponDef = null;
            swapTicksRemaining = 0;
        }

        private void QueueMaterialReturns(float ratio)
        {
            if (paidSwapCosts == null) return;
            var drops = swapDrops ??= new List<Thing>();
            foreach (ThingDefCountClass cost in paidSwapCosts)
                AddSwapDrops(drops, cost.thingDef, Mathf.FloorToInt(cost.count * ratio));
        }

        private static void AddSwapDrops(List<Thing> drops, ThingDef def, int count)
        {
            while (count > 0)
            {
                Thing item = ThingMaker.MakeThing(def);
                item.stackCount = Math.Min(count, def.stackLimit);
                drops.Add(item);
                count -= item.stackCount;
            }
        }

        private bool TryQueueCeAmmo(ThingWithComps weapon)
        {
            if (weapon == null) return true;
            Type ammoUser = AccessTools.TypeByName(CeAmmoUserType);
            if (ammoUser == null) return true;
            ThingComp ammo = weapon.AllComps.Find(ammoUser.IsInstanceOfType);
            if (ammo == null) return true;

            try
            {
                return QueueCeMagazine(ammo, ammoUser);
            }
            catch (Exception ex)
            {
                Log.Warning($"[Embergarden] 无法卸下封存主炮 {weapon} 的 CE 弹药：{ex}");
                return false;
            }
        }

        private bool QueueCeMagazine(ThingComp comp, Type ammoUser)
        {
            // 沿用离身弹匣计数接口
            var magazine = AccessTools.Property(ammoUser, "CurMagCount");
            int rounds = (int)magazine.GetValue(comp);
            if (rounds == 0 || !(bool)AccessTools.Property(ammoUser, "UseAmmo").GetValue(comp)) return true;

            var ammoDef = (ThingDef)AccessTools.Property(ammoUser, "CurrentAmmo").GetValue(comp);
            int roundsPerItem = (int)AccessTools.Property(ammoUser, "CurAmmoCount").GetValue(comp);
            int remainder = rounds % roundsPerItem;
            Thing partial = remainder == 0 ? null : MakePartialCeAmmo(ammoDef, remainder);
            if (remainder > 0 && partial == null)
            {
                Log.Warning($"[Embergarden] CE 弹药 {ammoDef} 无法表示 {remainder} 发散余弹");
                return false;
            }

            var ammoDrops = new List<Thing>();
            AddSwapDrops(ammoDrops, ammoDef, rounds / roundsPerItem);
            if (partial != null) ammoDrops.Add(partial);
            magazine.SetValue(comp, 0);
            (swapDrops ??= new List<Thing>()).AddRange(ammoDrops);
            return true;
        }

        private static Thing MakePartialCeAmmo(ThingDef ammoDef, int rounds)
        {
            // 匹配可退部分弹药字段
            var partialDef = AccessTools.Field(ammoDef.GetType(), "partialUnloadAmmoDef")?.GetValue(ammoDef) as ThingDef;
            if (ammoDef.HasComp(typeof(CompApparelReloadable)))
            {
                Thing item = ThingMaker.MakeThing(ammoDef);
                AccessTools.Field(typeof(CompApparelReloadable), "remainingCharges")
                    .SetValue(item.TryGetComp<CompApparelReloadable>(), rounds);
                return item;
            }
            if (partialDef == null) return null;

            Thing partial = ThingMaker.MakeThing(partialDef);
            partial.stackCount = rounds;
            return partial;
        }

        private void DropSwapReturns(Map map)
        {
            if (map == null || swapDrops == null) return;
            for (int i = swapDrops.Count - 1; i >= 0; i--)
            {
                Thing item = swapDrops[i];
                if (GenPlace.TryPlaceThing(item, parent.Position, map, ThingPlaceMode.Near))
                    swapDrops.RemoveAt(i);
            }
        }

        private void ReleaseWeaponSwapOnDestroy(Map map)
        {
            if (paidSwapCosts.NullOrEmpty() && swapDrops.NullOrEmpty()) return;
            QueueMaterialReturns(1f);
            ClearWeaponSwap();
            DropSwapReturns(map);
            if (!swapDrops.NullOrEmpty())
                Log.Warning("[Embergarden] 封存建筑销毁时无法放置换炮返还物品");
        }
    }
}
