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
        private const int SwapSiteSearchRadius = 12;

        private ThingDef pendingSwapWeaponDef;
        private ThingDef pendingSwapInstallationDef;
        private IntVec3 pendingSwapSite = IntVec3.Invalid;

        // Only used when loading a pending replacement from a version that stored
        // the materials inside this comp. New replacements use a normal construction
        // site and never fill this list.
        private List<ThingDefCountClass> paidSwapCosts;
        private List<Thing> swapDrops;

        private ThingWithComps SealedWeapon => hasSealedWeaponState && sealedWeaponContainer?.Count > 0
            ? sealedWeaponContainer[0] as ThingWithComps
            : null;

        private bool CanOrderSwap => parent.Spawned && parent.Faction == Faction.OfPlayer
            && Props.swapDurationTicks > 0 && !Props.swapWeapons.NullOrEmpty() && !Props.costList.NullOrEmpty();

        private TaggedString SwapProgress => "Cinder_WeaponSwapInProgress".Translate(
            pendingSwapWeaponDef.LabelCap);

        private void ExposeWeaponSwap()
        {
            Scribe_Defs.Look(ref pendingSwapWeaponDef, "pendingSwapWeaponDef");
            Scribe_Defs.Look(ref pendingSwapInstallationDef, "pendingSwapInstallationDef");
            Scribe_Values.Look(ref pendingSwapSite, "pendingSwapSite", IntVec3.Invalid);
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
                FloatMenuOption option = weapon == current
                    ? new FloatMenuOption("Cinder_WeaponSwapCurrent".Translate(label), null)
                    : new FloatMenuOption(label, () => StartWeaponSwap(weapon));
                option.mouseoverGuiAction = _ => WeaponSwapMaterialTooltip.MarkHover(Props.costList);
                options.Add(option);
            }
            var menu = new FloatMenu(options);
            menu.onCloseCallback = WeaponSwapMaterialTooltip.Clear;
            Find.WindowStack.Add(menu);
        }

        private void StartWeaponSwap(ThingDef weapon)
        {
            if (!CanOrderSwap || pendingSwapWeaponDef != null || weapon == null || weapon == SealedWeapon?.def) return;

            ThingDef siteDef = weapon.GetModExtension<DefModExtension_WeaponSwapInstallation>()?.installationDef;
            if (siteDef == null)
            {
                Log.Warning($"[Embergarden] 武器 {weapon.defName} 没有配置主炮安装建筑");
                return;
            }

            Rot4 siteRotation = GetSwapSiteRotation(weapon);
            if (!TryFindSwapSite(siteDef, weapon, siteRotation, out IntVec3 site))
            {
                Messages.Message("Cinder_WeaponSwapNoSpace".Translate(), parent, MessageTypeDefOf.RejectInput, false);
                return;
            }

            if (siteDef.blueprintDef == null)
            {
                Log.Warning($"[Embergarden] 主炮安装建筑 {siteDef.defName} 没有生成蓝图定义");
                return;
            }

            Map map = parent.Map;
            GenSpawn.WipeExistingThings(site, siteRotation, siteDef.blueprintDef, map, DestroyMode.Deconstruct);
            Blueprint_Build blueprint = GenConstruct.PlaceBlueprintForBuild(
                siteDef, site, map, siteRotation, Faction.OfPlayer, null, sendBPSpawnedSignal: false);
            if (blueprint == null)
            {
                Log.Warning($"[Embergarden] 无法为主炮安装放置蓝图：{siteDef.defName}");
                return;
            }

            paidSwapCosts = null;
            pendingSwapWeaponDef = weapon;
            pendingSwapInstallationDef = siteDef;
            pendingSwapSite = site;
        }

        private IntVec3 GetWeaponSiteOrigin(ThingDef weapon)
        {
            var vehicleProps = Props.pawnKindDef?.race.GetCompProperties<CompProperties_VehicleWeapon>();
            if (vehicleProps != null)
            {
                DrawData drawData = CompVehicleWeapon.GetDrawData(vehicleProps, weapon);
                return Patch_DrawVehicleTurret.GetDrawLocation(parent.DrawPos, parent.Rotation, drawData).ToIntVec3();
            }
            return parent.Position + parent.Rotation.FacingCell * 2;
        }

        private Rot4 GetSwapSiteRotation(ThingDef weapon)
        {
            // Weapon art is authored facing east, while the dormant building draws it with
            // DrawWeapon(aimAngle = building facing) => aimAngle - 90 + equippedAngleOffset.
            // Use the same visual angle so the blueprint/frame match the mounted weapon.
            float angle = parent.Rotation.AsAngle - 90f + (weapon?.equippedAngleOffset ?? 0f);
            int steps = Mathf.RoundToInt(angle / 90f);
            return new Rot4(((steps % 4) + 4) % 4);
        }

        private bool TryFindSwapSite(ThingDef siteDef, ThingDef weapon, Rot4 siteRotation, out IntVec3 site)
        {
            site = IntVec3.Invalid;
            Map map = parent.Map;
            if (siteDef == null || map == null) return false;

            IntVec3 origin = GetWeaponSiteOrigin(weapon);
            if (CanPlaceSwapSite(siteDef, origin, siteRotation, map))
            {
                site = origin;
                return true;
            }

            for (int radius = 1; radius <= SwapSiteSearchRadius; radius++)
            {
                foreach (IntVec3 candidate in GenRadial.RadialCellsAround(origin, radius, false))
                {
                    if (!CanPlaceSwapSite(siteDef, candidate, siteRotation, map)) continue;
                    site = candidate;
                    return true;
                }
            }
            return false;
        }

        private bool CanPlaceSwapSite(ThingDef siteDef, IntVec3 cell, Rot4 siteRotation, Map map)
        {
            return map != null && cell.InBounds(map)
                && GenConstruct.CanPlaceBlueprintAt(siteDef, cell, siteRotation, map).Accepted;
        }

        public bool HasPendingWeaponSwap => pendingSwapWeaponDef != null;

        public IntVec3 PendingSwapSite => pendingSwapSite;

        public ThingDef PendingSwapInstallationDef => pendingSwapInstallationDef;

        internal Thing PendingSwapSiteThing => FindSwapSite(parent.Map);

        private Thing FindSwapSite(Map map)
        {
            if (map == null || pendingSwapInstallationDef == null || !pendingSwapSite.InBounds(map)) return null;
            foreach (Thing thing in map.thingGrid.ThingsAt(pendingSwapSite))
            {
                if (thing == null) continue;
                if (thing.def == pendingSwapInstallationDef
                    || thing.def == pendingSwapInstallationDef.blueprintDef
                    || thing.def == pendingSwapInstallationDef.frameDef)
                {
                    return thing;
                }
            }
            return null;
        }

        private bool HasPendingSwapSite(Map map) => FindSwapSite(map) != null;

        private void DestroySwapSite(Map map, DestroyMode mode)
        {
            Thing site = FindSwapSite(map);
            if (site != null && !site.Destroyed)
                site.Destroy(mode);
        }

        public override void CompTick()
        {
            base.CompTick();

            if (pendingSwapWeaponDef == null)
            {
                if (!paidSwapCosts.NullOrEmpty()) CancelWeaponSwap();
            }
            else if (!HasPendingSwapSite(parent.Map))
            {
                // The construction site was canceled/destroyed, or this is a pending
                // replacement saved by an older version that had no construction site.
                CancelWeaponSwap();
            }

            if (!swapDrops.NullOrEmpty() && parent.IsHashIntervalTick(GenTicks.TicksPerRealSecond))
                DropSwapReturns(parent.Map);
        }

        private void CancelWeaponSwap()
        {
            Map map = parent.Map;
            if (HasPendingSwapSite(map))
                DestroySwapSite(map, DestroyMode.Cancel);
            else if (!paidSwapCosts.NullOrEmpty())
                QueueMaterialReturns(paidSwapCosts, 1f);

            ClearWeaponSwap();
            DropSwapReturns(map);
        }

        private void FailWeaponSwap()
        {
            QueueMaterialReturns(Props.costList, 1f);
            Map map = parent.Map;
            DestroySwapSite(map, DestroyMode.Vanish);
            ClearWeaponSwap();
            DropSwapReturns(map);
        }

        internal void CompleteWeaponSwap()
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
                FailWeaponSwap();
                Messages.Message("Cinder_WeaponSwapFailed".Translate(), parent, MessageTypeDefOf.RejectInput, false);
                return;
            }

            if (oldWeapon != null)
            {
                oldWeapon.Destroy(DestroyMode.Vanish);
                QueueMaterialReturns(Props.costList, Props.refundRatio);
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
            pendingSwapInstallationDef = null;
            pendingSwapSite = IntVec3.Invalid;
        }

        private void QueueMaterialReturns(IEnumerable<ThingDefCountClass> costs, float ratio)
        {
            if (costs == null) return;
            List<Thing> drops = swapDrops ??= new List<Thing>();
            foreach (ThingDefCountClass cost in costs)
            {
                if (cost?.thingDef == null || cost.count <= 0) continue;
                AddSwapDrops(drops, cost.thingDef, Mathf.FloorToInt(cost.count * ratio));
            }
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
            if (pendingSwapWeaponDef != null || !paidSwapCosts.NullOrEmpty())
            {
                if (HasPendingSwapSite(map))
                    DestroySwapSite(map, DestroyMode.Cancel);
                else if (!paidSwapCosts.NullOrEmpty())
                    QueueMaterialReturns(paidSwapCosts, 1f);
            }

            ClearWeaponSwap();
            DropSwapReturns(map);
            if (!swapDrops.NullOrEmpty())
                Log.Warning("[Embergarden] 封存建筑销毁时无法放置换炮返还物品");
        }
    }
}
