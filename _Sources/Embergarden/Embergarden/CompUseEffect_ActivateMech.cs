using System;
using System.Collections.Generic;
using HarmonyLib;
using RimWorld;
using Verse;
using static MechanitorUtility;

namespace Embergarden
{
    public partial class CompUseEffect_ActivateMech : CompUseEffect, IThingHolder
    {
        private const string RegenDefName = "Cinder_Regen";
        private const string CeInventoryType = "CombatExtended.CompInventory";
        CompProperties_UseEffect_ActivateMech Props => props as CompProperties_UseEffect_ActivateMech;

        public PawnKindDef sealedKindDef;
        public Name sealedName;
        public bool hasSealedWeaponState;
        public bool hasSealedInventoryState;
        public bool hasSealedRegenUnlocked;
        public bool sealedRegenUnlocked;
        private ThingOwner<Thing> sealedWeaponContainer;
        private ThingOwner<Thing> sealedInventoryContainer;
        public RimTalkSealedData sealedRimTalkData;

        private InventoryHolder inventoryHolder;
        private InventoryHolder SealedInventoryHolder => inventoryHolder ??= new InventoryHolder(this);
        private ThingOwner<Thing> WeaponContainer => sealedWeaponContainer ??= new ThingOwner<Thing>(this, true);
        private ThingOwner<Thing> InventoryContainer =>
            sealedInventoryContainer ??= new ThingOwner<Thing>(SealedInventoryHolder);

        IThingHolder IThingHolder.ParentHolder => parent as IThingHolder ?? parent.ParentHolder ?? parent.MapHeld;

        public ThingOwner GetDirectlyHeldThings() => WeaponContainer;

        public void GetChildHolders(List<IThingHolder> outChildren)
        {
            outChildren.Add(SealedInventoryHolder);
            ThingOwnerUtility.AppendThingHoldersFromThings(outChildren, WeaponContainer);
        }

        private PawnKindDef EffectivePawnKindDef => sealedKindDef ?? Props.pawnKindDef;

        public override void PostExposeData()
        {
            base.PostExposeData();
            Scribe_Defs.Look(ref sealedKindDef, "sealedKindDef");
            Scribe_Deep.Look(ref sealedName, "sealedName");
            Scribe_Values.Look(ref hasSealedWeaponState, "hasSealedWeaponState");
            Scribe_Values.Look(ref hasSealedInventoryState, "hasSealedInventoryState");
            Scribe_Values.Look(ref hasSealedRegenUnlocked, "hasSealedRegenUnlocked");
            Scribe_Values.Look(ref sealedRegenUnlocked, "sealedRegenUnlocked");
            Scribe_Deep.Look(ref sealedWeaponContainer, "sealedWeaponContainer", this);
            Scribe_Deep.Look(ref sealedInventoryContainer, "sealedInventoryContainer", SealedInventoryHolder);
            Scribe_Deep.Look(ref sealedRimTalkData, "sealedRimTalkData");
            ExposeWeaponSwap();
        }

        public override void PostDestroy(DestroyMode mode, Map previousMap)
        {
            base.PostDestroy(mode, previousMap);
            ReleaseWeaponSwapOnDestroy(previousMap);
            ReleaseDestroyedContainer(sealedWeaponContainer, mode, previousMap);
            ReleaseDestroyedContainer(sealedInventoryContainer, mode, previousMap);
        }

        private void ReleaseDestroyedContainer(ThingOwner container, DestroyMode mode, Map previousMap)
        {
            if (container == null) return;
            if (mode == DestroyMode.Vanish || previousMap == null)
            {
                container.ClearAndDestroyContents(DestroyMode.Vanish);
                return;
            }

            for (int i = container.Count - 1; i >= 0; i--)
            {
                Thing item = container[i];
                if (!item.def.destroyOnDrop)
                {
                    if (container.TryDrop(item, parent.Position, previousMap, ThingPlaceMode.Near, out _))
                        continue;
                    Log.Warning($"[Embergarden] 封存建筑销毁时无法放置物品 {item}");
                }
                container.Remove(item);
                item.Destroy(DestroyMode.Vanish);
            }
        }

        internal bool CaptureEquipmentAndInventory(Pawn pawn)
        {
            if (!StorePrimaryWeapon(pawn)) return false;
            hasSealedWeaponState = pawn.equipment != null;

            ThingOwner inventory = pawn.inventory?.innerContainer;
            if (inventory == null) return true;

            hasSealedInventoryState = true;
            inventory.TryTransferAllToContainer(InventoryContainer, canMergeWithExistingStacks: false);
            if (!inventory.Any) return true;

            GivePrimaryWeapon(pawn);
            InventoryContainer.TryTransferAllToContainer(inventory, canMergeWithExistingStacks: false);
            Log.Warning($"[Embergarden] 无法封存机兵 {pawn} 的全部背包物品");
            return false;
        }

        private bool StorePrimaryWeapon(Pawn pawn)
        {
            ThingWithComps primary = pawn.equipment?.Primary;
            if (primary == null) return true;

            pawn.equipment.Remove(primary);
            if (WeaponContainer.TryAdd(primary, canMergeWithExistingStacks: false)) return true;

            pawn.equipment.AddEquipment(primary);
            Log.Warning($"[Embergarden] 无法封存机兵 {pawn} 的主武器");
            return false;
        }

        private void GivePrimaryWeapon(Pawn pawn)
        {
            if (WeaponContainer.Count == 0) return;
            var primary = (ThingWithComps)WeaponContainer[0];
            WeaponContainer.Remove(primary);
            pawn.equipment.AddEquipment(primary);
        }

        internal static HediffComp_Regen GetRegeneration(Pawn pawn)
        {
            var def = DefDatabase<HediffDef>.GetNamedSilentFail(RegenDefName);
            return def == null ? null : pawn.health?.hediffSet?.GetFirstHediffOfDef(def)?.TryGetComp<HediffComp_Regen>();
        }

        public override AcceptanceReport CanBeUsedBy(Pawn p)
        {
            if (pendingSwapWeaponDef != null) return SwapProgress;
            if (!swapDrops.NullOrEmpty()) return "Cinder_WeaponSwapDropBlocked".Translate();
            if (Props.requireMechanitor)
            {
                if (IsMechanitor(p))
                {
                    int num = p.mechanitor.TotalBandwidth - p.mechanitor.UsedBandwidth;
                    float statValue = EffectivePawnKindDef.race.GetStatValueAbstract(StatDefOf.BandwidthCost);
                    if (num < statValue)
                    {
                        return "CannotControlMechNotEnoughBandwidth".Translate();
                    }
                }
                else return "RequiresMechanitor".Translate();
            }
            return true;
        }

        public override void DoEffect(Pawn usedBy)
        {
            base.DoEffect(usedBy);
            var mech = PawnGenerator.GeneratePawn(EffectivePawnKindDef, usedBy.Faction);
            if (sealedName != null) mech.Name = sealedName;
            bool sealedUnarmed = hasSealedWeaponState && !WeaponContainer.Any;
            if (!RestoreEquipmentAndInventory(mech))
            {
                mech.Destroy(DestroyMode.Vanish);
                return;
            }

            bool bindOverseer = EverControllable(mech) && IsMechanitor(usedBy);
            if (bindOverseer) BindOverseer(usedBy, mech);
            if (!GenPlace.TryPlaceThing(mech, parent.PositionHeld, parent.MapHeld, ThingPlaceMode.Near))
            {
                if (bindOverseer) usedBy.relations.RemoveDirectRelation(PawnRelationDefOf.Overseer, mech);
                ReclaimCarriedThings(mech);
                mech.Destroy(DestroyMode.Vanish);
                Log.Warning($"[Embergarden] 无法在封存建筑附近放置机兵 {mech}");
                return;
            }

            mech.Rotation = parent.Rotation;
            if (sealedUnarmed) mech.equipment?.DestroyAllEquipment(DestroyMode.Vanish);
            RestoreAfterSpawn(mech);
            parent.DeSpawn();
            parent.Destroy();
        }

        private bool RestoreEquipmentAndInventory(Pawn mech)
        {
            ThingOwner inventory = mech.inventory?.innerContainer;
            if ((hasSealedWeaponState && WeaponContainer.Any && mech.equipment == null) ||
                (hasSealedInventoryState && InventoryContainer.Any && inventory == null))
            {
                Log.Warning($"[Embergarden] 机兵 {mech} 缺少还原封存物品所需的容器");
                return false;
            }

            if (hasSealedWeaponState && mech.equipment != null)
            {
                mech.equipment.DestroyAllEquipment(DestroyMode.Vanish);
                GivePrimaryWeapon(mech);
            }
            if (hasSealedInventoryState && inventory != null)
            {
                inventory.ClearAndDestroyContents(DestroyMode.Vanish);
                InventoryContainer.TryTransferAllToContainer(inventory, canMergeWithExistingStacks: false);
                if (InventoryContainer.Any)
                {
                    ReclaimCarriedThings(mech);
                    Log.Warning($"[Embergarden] 无法还原机兵 {mech} 的全部背包物品");
                    return false;
                }
            }
            return true;
        }

        private void ReclaimCarriedThings(Pawn mech)
        {
            if (hasSealedWeaponState) StorePrimaryWeapon(mech);
            if (hasSealedInventoryState)
                mech.inventory?.innerContainer?.TryTransferAllToContainer(InventoryContainer, canMergeWithExistingStacks: false);
        }

        private static void BindOverseer(Pawn usedBy, Pawn mech)
        {
            mech.GetOverseer()?.relations.RemoveDirectRelation(PawnRelationDefOf.Overseer, mech);
            usedBy.relations.AddDirectRelation(PawnRelationDefOf.Overseer, mech);
        }

        private void RestoreAfterSpawn(Pawn mech)
        {
            if (hasSealedRegenUnlocked && GetRegeneration(mech) is HediffComp_Regen regen)
                regen.Unlocked = sealedRegenUnlocked;
            if (sealedRimTalkData != null)
                RimTalkSealBridge.RestoreToPawn(mech, sealedRimTalkData);
            RefreshCeInventory(mech);
        }

        private static void RefreshCeInventory(Pawn mech)
        {
            try
            {
                // 匹配无参背包刷新接口
                Type compType = AccessTools.TypeByName(CeInventoryType);
                if (compType == null) return;

                foreach (ThingComp comp in mech.AllComps)
                {
                    if (!compType.IsInstanceOfType(comp)) continue;
                    AccessTools.Method(compType, "UpdateInventory", Type.EmptyTypes)?.Invoke(comp, null);
                    return;
                }
            }
            catch (Exception ex)
            {
                Log.Warning($"[Embergarden] 刷新 CE 背包缓存异常：{ex}");
            }
        }

        private sealed class InventoryHolder(CompUseEffect_ActivateMech owner) : IThingHolder
        {
            public IThingHolder ParentHolder => owner;

            public ThingOwner GetDirectlyHeldThings() => owner.InventoryContainer;

            public void GetChildHolders(List<IThingHolder> outChildren)
            {
                ThingOwnerUtility.AppendThingHoldersFromThings(outChildren, owner.InventoryContainer);
            }
        }
    }

    public class CompProperties_UseEffect_ActivateMech : CompProperties_UseEffect
    {
        public CompProperties_UseEffect_ActivateMech()
        {
            compClass = typeof(CompUseEffect_ActivateMech);
        }

        public PawnKindDef pawnKindDef;

        public bool requireMechanitor = true;

        public List<ThingDef> swapWeapons;
        public List<ThingDefCountClass> costList;
        public float refundRatio;
        public int swapDurationTicks;
    }
}
