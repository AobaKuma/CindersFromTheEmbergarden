using System;
using System.Collections.Generic;
using System.Linq;
using RimWorld;
using RimWorld.Planet;
using UnityEngine;
using Verse;
using Verse.AI;
using Verse.Sound;

namespace Embergarden
{
    public class GameComponent_CinderRecoveryService : GameComponent
    {
        private const int EventCheckIntervalTicks = 300;
        private const int DispatchCooldownDays = 5;
        private const int RecoverCooldownDays = 1;

        private bool contactLetterSent;
        private int lastDispatchTick = -999999;
        private int lastRecoverTick = -999999;
        private int pendingAshRecoveries;
        private int pendingAshRecovered;
        private readonly List<Sustainer> departureSustainers = new List<Sustainer>();
        private readonly List<int> departureEndTicks = new List<int>();

        public GameComponent_CinderRecoveryService(Game game)
        {
        }

        public bool ContactLetterSent => contactLetterSent;

        public override void ExposeData()
        {
            base.ExposeData();
            Scribe_Values.Look(ref contactLetterSent, "contactLetterSent", defaultValue: false);
            Scribe_Values.Look(ref lastDispatchTick, "lastDispatchTick", defaultValue: -999999);
            Scribe_Values.Look(ref lastRecoverTick, "lastRecoverTick", defaultValue: -999999);
            Scribe_Values.Look(ref pendingAshRecoveries, "pendingAshRecoveries", defaultValue: 0);
            Scribe_Values.Look(ref pendingAshRecovered, "pendingAshRecovered", defaultValue: 0);
        }

        public override void GameComponentTick()
        {
            MaintainDepartureSounds();
            if (contactLetterSent ||
                GenTicks.TicksGame % EventCheckIntervalTicks != 0 ||
                !CinderRecoveryUtility.IsLanternNonHostile() ||
                !CommsConsoleUtility.PlayerHasPoweredCommsConsole() ||
                !CinderRecoveryUtility.AnyRecoverableComaPawnOnPlayerMaps())
            {
                return;
            }

            Faction lantern = CinderRecoveryUtility.GetLanternFaction();
            contactLetterSent = true;
            CinderRecoveryUtility.SendContactLetter(lantern);
        }

        private void MaintainDepartureSounds()
        {
#if RW_1_7
            if (departureSustainers.Count == 0)
            {
                return;
            }
#endif
            for (int i = departureSustainers.Count - 1; i >= 0; i--)
            {
                Sustainer sustainer = departureSustainers[i];
                if (sustainer == null || sustainer.Ended ||
                    GenTicks.TicksGame >= departureEndTicks[i])
                {
                    sustainer?.End();
                    departureSustainers.RemoveAt(i);
                    departureEndTicks.RemoveAt(i);
                    continue;
                }

                sustainer.Maintain();
            }
        }

        internal void PlayDrillDepartureSound(IntVec3 cell, Map map)
        {
            if (map == null)
            {
                return;
            }

#if RW_1_7
            SoundDef sound = Cider_DefOf.Cinder_AssaultDrill_BoreLoop ?? SoundDef.Named("Interact_Drill");
#else
            SoundDef sound = SoundDef.Named("Interact_Drill");
#endif
            if (sound == null || !sound.sustain)
            {
                return;
            }

            Sustainer sustainer = sound.TrySpawnSustainer(
                SoundInfo.InMap(new TargetInfo(cell, map), MaintenanceType.PerTick));
            if (sustainer == null)
            {
                return;
            }

            departureSustainers.Add(sustainer);
            departureEndTicks.Add(GenTicks.TicksGame + 120);
        }

        public int GetDispatchCooldownDaysRemaining()
        {
            return GetCooldownDaysRemaining(lastDispatchTick, DispatchCooldownDays);
        }

        public int GetRecoverCooldownDaysRemaining()
        {
            return GetCooldownDaysRemaining(lastRecoverTick, RecoverCooldownDays);
        }

        private static int GetCooldownDaysRemaining(int lastTick, int days)
        {
            if (lastTick < 0)
            {
                return 0;
            }

            int remainingTicks = days * 60000 - (GenTicks.TicksGame - lastTick);
            if (remainingTicks <= 0)
            {
                return 0;
            }

            return Mathf.CeilToInt(remainingTicks / 60000f);
        }

        public bool StartDispatch(Map map, IntVec3 cell)
        {
            if (map == null || !cell.IsValid)
            {
                return false;
            }

            int cooldown = GetDispatchCooldownDaysRemaining();
            if (cooldown > 0)
            {
                Messages.Message("Cinder_Recovery_Cooldown".Translate(cooldown).ToString(),
                    MessageTypeDefOf.RejectInput, false);
                return false;
            }

            if (!CinderRecoveryUtility.CanPlaceDispatchAt(cell, map))
            {
                Messages.Message("Cinder_Recovery_InvalidDispatchCell".Translate().ToString(),
                    MessageTypeDefOf.RejectInput, false);
                return false;
            }

            ThingDef spawnerDef =
                DefDatabase<ThingDef>.GetNamedSilentFail("Cinder_RecoveryPodSpawner");
            if (spawnerDef == null)
            {
                return false;
            }

            GenSpawn.Spawn(ThingMaker.MakeThing(spawnerDef), cell, map);
            lastDispatchTick = GenTicks.TicksGame;
            Messages.Message("Cinder_Recovery_DispatchStarted".Translate().ToString(),
                MessageTypeDefOf.TaskCompletion, false);
            return true;
        }

        public void RecoverCindersNow()
        {
            int cooldown = GetRecoverCooldownDaysRemaining();
            if (cooldown > 0)
            {
                Messages.Message("Cinder_Recovery_Cooldown".Translate(cooldown).ToString(),
                    MessageTypeDefOf.RejectInput, false);
                return;
            }

            int count = CinderRecoveryUtility.BeginAshRecovery();
            if (count > 0)
            {
                pendingAshRecoveries = count;
                pendingAshRecovered = 0;
                lastRecoverTick = GenTicks.TicksGame;
            }
        }

        internal void NotifyAshRecoveryFinished(bool recovered)
        {
            if (recovered)
            {
                pendingAshRecovered++;
            }

            if (pendingAshRecoveries > 0)
            {
                pendingAshRecoveries--;
            }

            if (pendingAshRecoveries > 0)
            {
                return;
            }

            int count = pendingAshRecovered;
            pendingAshRecoveries = 0;
            pendingAshRecovered = 0;
            if (count <= 0)
            {
                return;
            }

            Faction lantern = CinderRecoveryUtility.GetLanternFaction();
            if (lantern != null)
            {
                CinderRecoveryUtility.OpenPaymentLetter(count * 100, lantern);
            }
        }
    }

    public class ChoiceLetter_CinderRecoveryPayment : ChoiceLetter
    {
        public int totalSilver;

        public override void ExposeData()
        {
            base.ExposeData();
            Scribe_Values.Look(ref totalSilver, "totalSilver", defaultValue: 0);
        }

        public override IEnumerable<DiaOption> Choices
        {
            get
            {
                int total = Mathf.Max(0, totalSilver);
                int polymerPrice = CinderRecoveryUtility.GetPolymerPrice();
                int bottlePrice = CinderRecoveryUtility.GetEmptyBottlePrice();

                string silverLabel = ThingDefOf.Silver.label;
                string polymerLabel = CinderRecoveryUtility.GetDefLabel("Cinder_AmorphousPolymer",
                    "amorphous polymer");
                string bottleLabel = CinderRecoveryUtility.GetDefLabel("Cinder_EmptyAgentBottle",
                    "empty agent bottle");

                yield return MakePaymentOption(
                    "Cinder_Recovery_PaymentOption".Translate(silverLabel, total).ToString(),
                    delegate
                    {
                        CinderRecoveryUtility.DeliverPayment(total, null, 0);
                    },
                    null);

                int polymerAmount = polymerPrice > 0 ? total / polymerPrice : 0;
                yield return MakePaymentOption(
                    "Cinder_Recovery_PaymentOption".Translate(polymerLabel, polymerAmount).ToString(),
                    delegate
                    {
                        int remainder = total - polymerAmount * polymerPrice;
                        CinderRecoveryUtility.DeliverPayment(remainder,
                            "Cinder_AmorphousPolymer", polymerAmount);
                    },
                    total >= polymerPrice
                        ? null
                        : "Cinder_Recovery_PaymentRequires".Translate(polymerPrice).ToString());

                int bottleAmount = bottlePrice > 0 ? total / bottlePrice : 0;
                yield return MakePaymentOption(
                    "Cinder_Recovery_PaymentOption".Translate(bottleLabel, bottleAmount).ToString(),
                    delegate
                    {
                        int remainder = total - bottleAmount * bottlePrice;
                        CinderRecoveryUtility.DeliverPayment(remainder,
                            "Cinder_EmptyAgentBottle", bottleAmount);
                    },
                    total >= bottlePrice
                        ? null
                        : "Cinder_Recovery_PaymentRequires".Translate(bottlePrice).ToString());
            }
        }

        private DiaOption MakePaymentOption(string label, Action action, string disabledReason)
        {
            DiaOption option = new DiaOption(label)
            {
                resolveTree = true,
                action = delegate
                {
                    Find.LetterStack.RemoveLetter(this);
                    action();
                }
            };

            if (!disabledReason.NullOrEmpty())
            {
                option.Disable(disabledReason);
            }

            return option;
        }
    }

    internal static class CinderRecoveryUtility
    {
        internal const string LanternFactionDefName = "Cinder_OutlanderCivil";

        internal static Faction GetLanternFaction()
        {
            FactionDef def = DefDatabase<FactionDef>.GetNamedSilentFail(LanternFactionDefName);
            return def == null ? null : Find.FactionManager.FirstFactionOfDef(def);
        }

        internal static bool IsLanternNonHostile()
        {
            Faction lantern = GetLanternFaction();
            return lantern != null &&
                   lantern.PlayerRelationKind != FactionRelationKind.Hostile &&
                   !lantern.HostileTo(Faction.OfPlayer);
        }

        internal static bool IsRecoverableComaPawn(Pawn pawn)
        {
            return IsRecoverableComaPawn(pawn, requireSpawned: true);
        }

        internal static bool IsRecoverableComaPawn(Pawn pawn, bool requireSpawned)
        {
            if (pawn == null || pawn.Dead || (requireSpawned && !pawn.Spawned) ||
                pawn.Faction == null || pawn.Faction == Faction.OfPlayer ||
                !pawn.RaceProps.Humanlike ||
                pawn.IsPrisonerOfColony || pawn.IsSlaveOfColony)
            {
                return false;
            }

            return CrystallizationComaUtility.HasComa(pawn);
        }

        internal static bool AnyRecoverableComaPawnOnPlayerMaps()
        {
            for (int i = 0; i < Find.Maps.Count; i++)
            {
                Map map = Find.Maps[i];
                if (!map.IsPlayerHome)
                {
                    continue;
                }

                IReadOnlyList<Pawn> pawns = map.mapPawns.AllPawnsSpawned;
                for (int j = 0; j < pawns.Count; j++)
                {
                    if (IsRecoverableComaPawn(pawns[j]))
                    {
                        return true;
                    }
                }
            }

            return false;
        }

        internal static bool AnyRecoverableComaPawnOnMap(Map map)
        {
            if (map == null)
            {
                return false;
            }

            IReadOnlyList<Pawn> pawns = map.mapPawns.AllPawnsSpawned;
            for (int i = 0; i < pawns.Count; i++)
            {
                if (IsRecoverableComaPawn(pawns[i]))
                {
                    return true;
                }
            }

            return false;
        }

        internal static void SendContactLetter(Faction lantern)
        {
            if (lantern == null)
            {
                return;
            }

            string factionName = lantern.Name.CapitalizeFirst();
            string factionLabel = lantern.def.LabelCap;
            string intro = "Cinder_Recovery_EventIntro".Translate(factionLabel).ToString();
            string dialogue = "Cinder_Recovery_EventText".Translate(factionName).ToString();
            Find.LetterStack.ReceiveLetter(
                "Cinder_Recovery_EventTitle".Translate().ToString(),
                intro + "\n\n" + dialogue,
                LetterDefOf.PositiveEvent,
                null,
                lantern);
        }

        internal static bool IsContactOptionAvailable(Building_CommsConsole console, Pawn pawn)
        {
            if (console == null || pawn == null || !console.Spawned || pawn.Map != console.Map ||
                !console.CanUseCommsNow ||
                !pawn.health.capacities.CapableOf(PawnCapacityDefOf.Talking) ||
                !pawn.CanReach(console, PathEndMode.InteractionCell, Danger.Some) ||
                !IsLanternNonHostile())
            {
                return false;
            }

            GameComponent_CinderRecoveryService component =
                Current.Game?.GetComponent<GameComponent_CinderRecoveryService>();
            return component != null && component.ContactLetterSent;
        }

        internal static void StartContactJob(Building_CommsConsole console, Pawn pawn)
        {
            if (console == null || pawn == null || !pawn.Spawned || pawn.Downed)
            {
                return;
            }

            JobDef jobDef = DefDatabase<JobDef>.GetNamedSilentFail("Cinder_RecoveryContact");
            if (jobDef == null)
            {
                return;
            }

            pawn.jobs.TryTakeOrderedJob(JobMaker.MakeJob(jobDef, console), JobTag.Misc);
        }

        internal static void OpenContactDialog(Building_CommsConsole console)
        {
            if (console == null || console.Map == null)
            {
                return;
            }

            GameComponent_CinderRecoveryService component =
                Current.Game?.GetComponent<GameComponent_CinderRecoveryService>();
            Faction lantern = GetLanternFaction();
            if (component == null || lantern == null)
            {
                return;
            }

            Map map = console.Map;
            DiaNode node = new DiaNode("Cinder_Recovery_DialogText".Translate(
                lantern.Name.CapitalizeFirst()).ToString());
            Dialog_NodeTree dialog = null;

            DiaOption dispatch = new DiaOption(
                "Cinder_Recovery_Dispatch".Translate().ToString())
            {
                resolveTree = true,
                action = delegate
                {
                    if (dialog != null)
                    {
                        Find.WindowStack.TryRemove(dialog, true);
                    }

                    BeginDispatchTargeting(map);
                }
            };
            int dispatchCooldown = component.GetDispatchCooldownDaysRemaining();
            if (dispatchCooldown > 0)
            {
                dispatch.Disable("Cinder_Recovery_Cooldown".Translate(dispatchCooldown).ToString());
            }

            DiaOption recover = new DiaOption(
                "Cinder_Recovery_Recover".Translate().ToString())
            {
                resolveTree = true,
                action = delegate
                {
                    if (dialog != null)
                    {
                        Find.WindowStack.TryRemove(dialog, true);
                    }

                    component.RecoverCindersNow();
                }
            };
            int recoverCooldown = component.GetRecoverCooldownDaysRemaining();
            if (recoverCooldown > 0)
            {
                recover.Disable("Cinder_Recovery_Cooldown".Translate(recoverCooldown).ToString());
            }
            else if (!AnyRecoverableComaPawnOnPlayerMaps())
            {
                recover.Disable("Cinder_Recovery_NoCinders".Translate().ToString());
            }

            DiaOption close = new DiaOption("Close".Translate())
            {
                resolveTree = true
            };

            node.options.Add(dispatch);
            node.options.Add(recover);
            node.options.Add(close);

            dialog = new Dialog_NodeTree(node, radioMode: true, title:
                "Cinder_Recovery_DialogTitle".Translate().ToString());
            Find.WindowStack.Add(dialog);
        }

        internal static void BeginDispatchTargeting(Map map)
        {
            if (map == null)
            {
                return;
            }

            TargetingParameters parameters = new TargetingParameters
            {
                canTargetLocations = true,
                canTargetPawns = false,
                canTargetFires = false,
                canTargetBuildings = false,
                canTargetItems = false,
                canTargetAnimals = false,
                canTargetHumans = false,
                canTargetMechs = false,
                canTargetPlants = false,
                canTargetSubhumans = false,
                canTargetEntities = false
            };
            parameters.validator = delegate(TargetInfo target)
            {
                return CanPlaceDispatchAt(target.Cell, map);
            };

            Find.Targeter.BeginTargeting(parameters,
                delegate(LocalTargetInfo target)
                {
                    GameComponent_CinderRecoveryService component =
                        Current.Game?.GetComponent<GameComponent_CinderRecoveryService>();
                    component?.StartDispatch(map, target.Cell);
                },
                requiresCastedSelected: false);
        }

        internal static bool CanPlaceDispatchAt(IntVec3 cell, Map map)
        {
            if (map == null || !cell.InBounds(map) || cell.Fogged(map) || !cell.Standable(map) ||
                cell.GetEdifice(map) != null)
            {
                return false;
            }

            List<Thing> things = cell.GetThingList(map);
            for (int i = 0; i < things.Count; i++)
            {
                Thing thing = things[i];
                if (thing is Pawn || thing.def.category == ThingCategory.Item)
                {
                    return false;
                }
            }

            return true;
        }

        internal static bool CanPlacePodVisualAt(IntVec3 cell, Map map)
        {
            if (map == null || !cell.InBounds(map))
            {
                return false;
            }

            List<Thing> things = cell.GetThingList(map);
            for (int i = 0; i < things.Count; i++)
            {
                Thing thing = things[i];
                if (thing is Pawn || thing is Building ||
                    thing.def.category == ThingCategory.Item)
                {
                    return false;
                }
            }

            return true;
        }

        internal static void SpawnPodRemains(IntVec3 cell, Map map)
        {
            if (map == null || !cell.InBounds(map))
            {
                return;
            }

            FleckDef groundCrack = DefDatabase<FleckDef>.GetNamedSilentFail("GroundCrack");
            if (groundCrack != null)
            {
                for (int i = 0; i < 3; i++)
                {
                    Vector3 offset = new Vector3(Rand.Range(-0.45f, 0.45f), 0f,
                        Rand.Range(-0.45f, 0.45f));
                    FleckMaker.Static(cell.ToVector3Shifted() + offset, map, groundCrack,
                        Rand.Range(1.0f, 1.7f));
                }
            }

            FleckMaker.ThrowDustPuff(cell, map, 1.8f);
            FleckMaker.ThrowDustPuff(cell, map, 1.4f);
        }

        internal static void CompletePlayerPod(Building_AssaultRecoveryPod pod,
            CompTransporter transporter)
        {
            if (pod == null || transporter == null || !pod.Spawned)
            {
                return;
            }

            Faction lantern = GetLanternFaction();
            if (lantern == null)
            {
                return;
            }

            ThingOwner contents = transporter.innerContainer;
            if (contents.Count == 0)
            {
                return;
            }

            for (int i = 0; i < contents.Count; i++)
            {
                if (contents[i] is Pawn pawn &&
                    (pawn.Faction == Faction.OfPlayer || pawn.IsColonist))
                {
                    Messages.Message("Cinder_Recovery_CannotRecoverOwn".Translate().ToString(),
                        MessageTypeDefOf.RejectInput, false);
                    return;
                }
            }

            int total = EvaluatePodContents(contents);
            List<Thing> things = new List<Thing>();
            for (int i = 0; i < contents.Count; i++)
            {
                things.Add(contents[i]);
            }

            for (int i = 0; i < things.Count; i++)
            {
                Thing thing = things[i];
                if (!contents.Contains(thing))
                {
                    continue;
                }

                contents.Remove(thing);
                if (thing is Pawn pawn)
                {
                    DeliverPawnToLantern(pawn, lantern);
                }
                else if (thing is Corpse corpse)
                {
                    CinderCrystalCorpseUtility.PushDestructionAllowed();
                    try
                    {
                        corpse.Destroy(DestroyMode.Vanish);
                    }
                    finally
                    {
                        CinderCrystalCorpseUtility.PopDestructionAllowed();
                    }
                }
                else if (!thing.Destroyed)
                {
                    thing.Destroy(DestroyMode.Vanish);
                }
            }

            transporter.groupID = -1;
            pod.SetPendingPayment(total);
            pod.BeginRetracting();
        }

        internal static int EvaluatePodContents(ThingOwner contents)
        {
            if (contents == null)
            {
                return 0;
            }

            float total = 0f;
            for (int i = 0; i < contents.Count; i++)
            {
                Thing thing = contents[i];
                if (thing == null)
                {
                    continue;
                }

                if (thing is Pawn pawn)
                {
                    total += 100f;
                    total += EvaluatePawnGear(pawn, living: true);
                }
                else if (thing is Corpse corpse)
                {
                    total += 20f;
                    if (corpse.InnerPawn != null)
                    {
                        total += EvaluatePawnGear(corpse.InnerPawn, living: false);
                    }
                }
                else
                {
                    total += GetVanillaHalfSalePrice(thing);
                }
            }

            return Mathf.RoundToInt(total);
        }

        private static float EvaluatePawnGear(Pawn pawn, bool living)
        {
            if (pawn == null)
            {
                return 0f;
            }

            float total = 0f;
            if (pawn.apparel != null)
            {
                List<Apparel> worn = pawn.apparel.WornApparel;
                for (int i = 0; i < worn.Count; i++)
                {
                    float price = GetVanillaHalfSalePrice(worn[i]);
                    if (living)
                    {
                        price *= 0.8f;
                    }

                    total += price;
                }
            }

            if (pawn.equipment?.Primary != null)
            {
                total += GetVanillaHalfSalePrice(pawn.equipment.Primary);
            }

            return total;
        }

        private static float GetVanillaHalfSalePrice(Thing thing)
        {
            if (thing == null)
            {
                return 0f;
            }

            return thing.MarketValue * 0.6f *
                   thing.GetStatValue(StatDefOf.SellPriceFactor) * 0.5f;
        }

        internal static void DeliverPawnToLantern(Pawn pawn, Faction lantern)
        {
            if (pawn == null || lantern == null)
            {
                return;
            }

            if (pawn.guest != null)
            {
                pawn.guest.SetGuestStatus(null, GuestStatus.Guest);
            }

            pawn.SetFaction(lantern);
            pawn.DeSpawnOrDeselect();
            Find.WorldPawns.PassToWorld(pawn, PawnDiscardDecideMode.KeepForever);
        }

        internal static int BeginAshRecovery()
        {
            Faction lantern = GetLanternFaction();
            ThingDef spawnerDef =
                DefDatabase<ThingDef>.GetNamedSilentFail("Cinder_AshPodSpawner");
            if (lantern == null || spawnerDef == null)
            {
                return 0;
            }

            List<Pawn> targets = new List<Pawn>();
            for (int i = 0; i < Find.Maps.Count; i++)
            {
                Map map = Find.Maps[i];
                if (!map.IsPlayerHome)
                {
                    continue;
                }

                IReadOnlyList<Pawn> pawns = map.mapPawns.AllPawnsSpawned;
                for (int j = 0; j < pawns.Count; j++)
                {
                    if (IsRecoverableComaPawn(pawns[j]))
                    {
                        targets.Add(pawns[j]);
                    }
                }
            }

            int spawned = 0;
            for (int i = 0; i < targets.Count; i++)
            {
                Pawn pawn = targets[i];
                if (pawn == null || pawn.Map == null)
                {
                    continue;
                }

                CinderAshPodSpawner spawner =
                    ThingMaker.MakeThing(spawnerDef) as CinderAshPodSpawner;
                if (spawner == null)
                {
                    continue;
                }

                spawner.targetPawn = pawn;
                GenSpawn.Spawn(spawner, pawn.Position, pawn.Map);
                spawned++;
            }

            return spawned;
        }

        internal static void SpawnAshPodWithTarget(Pawn targetPawn, IntVec3 loc, Map map)
        {
            Faction lantern = GetLanternFaction();
            if (targetPawn == null || map == null || !targetPawn.Spawned ||
                targetPawn.Map != map || !IsRecoverableComaPawn(targetPawn) ||
                lantern == null)
            {
                Current.Game?.GetComponent<GameComponent_CinderRecoveryService>()
                    ?.NotifyAshRecoveryFinished(false);
                return;
            }

            ThingDef ashPodDef =
                DefDatabase<ThingDef>.GetNamedSilentFail("Cinder_CinderAshRecoveryPod");
            Building_CinderAshRecoveryPod pod = ashPodDef == null
                ? null
                : ThingMaker.MakeThing(ashPodDef) as Building_CinderAshRecoveryPod;
            if (pod == null)
            {
                Current.Game?.GetComponent<GameComponent_CinderRecoveryService>()
                    ?.NotifyAshRecoveryFinished(false);
                return;
            }

            IntVec3 targetPosition = targetPawn.Position;
            targetPawn.DeSpawnOrDeselect();
            pod.AddContent(targetPawn);

            IntVec3 podCell = FindFreePodCell(targetPosition, map);
            GenSpawn.Spawn(pod, podCell, map, Rot4.North, WipeMode.Vanish);
            pod.BeginEmergingFromGround();
        }

        internal static IntVec3 FindFreePodCell(IntVec3 preferred, Map map)
        {
            if (map == null || !preferred.IsValid)
            {
                return preferred;
            }

            if (CanPlacePodVisualAt(preferred, map))
            {
                return preferred;
            }

            if (CellFinder.TryFindRandomCellNear(preferred, map, 3,
                    cell => CanPlacePodVisualAt(cell, map), out IntVec3 cell))
            {
                return cell;
            }

            return preferred;
        }

        internal static int GetPolymerPrice()
        {
            // The recovery service values amorphous polymer at 7 silver per unit.
            return 7;
        }

        internal static int GetEmptyBottlePrice()
        {
            ThingDef def = DefDatabase<ThingDef>.GetNamedSilentFail("Cinder_EmptyAgentBottle");
            return def == null ? 1800 : Mathf.Max(1, Mathf.RoundToInt(def.BaseMarketValue * 2f));
        }

        internal static string GetDefLabel(string defName, string fallback)
        {
            return DefDatabase<ThingDef>.GetNamedSilentFail(defName)?.label ?? fallback;
        }

        internal static void DeliverPayment(int silver, string payloadDefName, int payloadAmount)
        {
            List<Thing> contents = new List<Thing>();
            AddStacked(contents, ThingDefOf.Silver, silver);
            ThingDef payloadDef = payloadDefName.NullOrEmpty()
                ? null
                : DefDatabase<ThingDef>.GetNamedSilentFail(payloadDefName);
            if (payloadDef != null)
            {
                AddStacked(contents, payloadDef, payloadAmount);
            }

            SpawnOneTimePod(contents);
        }

        private static void AddStacked(List<Thing> contents, ThingDef def, int amount)
        {
            if (def == null || amount <= 0)
            {
                return;
            }

            int remaining = amount;
            int stackLimit = Mathf.Max(1, def.stackLimit);
            while (remaining > 0)
            {
                int count = Mathf.Min(stackLimit, remaining);
                Thing thing = ThingMaker.MakeThing(def);
                thing.stackCount = count;
                contents.Add(thing);
                remaining -= count;
            }
        }

        internal static bool SpawnOneTimePod(List<Thing> contents)
        {
            Map map = Find.AnyPlayerHomeMap ?? Find.CurrentMap;
            if (map == null)
            {
                Messages.Message("Cinder_Recovery_NoHomeMap".Translate().ToString(),
                    MessageTypeDefOf.RejectInput, false);
                return false;
            }

            ThingDef spawnerDef =
                DefDatabase<ThingDef>.GetNamedSilentFail("Cinder_OneTimePodSpawner");
            if (spawnerDef == null)
            {
                return false;
            }

            CinderOneTimePodSpawner spawner =
                ThingMaker.MakeThing(spawnerDef) as CinderOneTimePodSpawner;
            if (spawner == null)
            {
                return false;
            }

            if (contents != null)
            {
                for (int i = 0; i < contents.Count; i++)
                {
                    spawner.AddContent(contents[i]);
                }
            }

            IntVec3 cell = DropCellFinder.TradeDropSpot(map);
            if (!cell.IsValid)
            {
                return false;
            }

            GenSpawn.Spawn(spawner, cell, map);
            return true;
        }

        internal static void OpenPaymentLetter(int totalSilver, Faction lantern)
        {
            LetterDef letterDef = DefDatabase<LetterDef>.GetNamedSilentFail("Cinder_RecoveryPayment");
            if (letterDef == null)
            {
                Messages.Message("Cinder_Recovery_PaymentLetterMissing".Translate().ToString(),
                    MessageTypeDefOf.NegativeEvent, false);
                return;
            }

            ChoiceLetter letter = LetterMaker.MakeLetter(
                "Cinder_Recovery_PaymentLabel".Translate().ToString(),
                "Cinder_Recovery_PaymentText".Translate(totalSilver).ToString(),
                letterDef,
                relatedFaction: lantern);
            if (letter == null)
            {
                return;
            }

            letter.title = "Cinder_Recovery_PaymentTitle".Translate().ToString();
            if (letter is ChoiceLetter_CinderRecoveryPayment payment)
            {
                payment.totalSilver = totalSilver;
            }

            Find.LetterStack.ReceiveLetter(letter);
        }
    }
}
