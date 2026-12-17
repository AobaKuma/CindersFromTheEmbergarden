using System.Collections.Generic;
using HarmonyLib;
using RimWorld;
using Verse;

namespace Embergarden
{
    /// <summary>
    /// Keeps the original launch verb's full firing behavior (projectile, charge use,
    /// backblast and spent-tube ejection) while hiding it from normal verb selection.
    /// The launch ability invokes TryCastShotAt directly.
    /// </summary>
    public class Verb_HellfireATGM : Verb_LaunchProjectile
    {
        public override bool Available()
        {
            return false;
        }

        public bool ReadyForAbility => caster != null && caster.Spawned && base.Available();

        public bool TryCastShotAt(LocalTargetInfo target, LocalTargetInfo dest, bool surpriseAttack,
            bool canHitNonTargetPawns, bool preventFriendlyFire)
        {
            if (caster == null || !caster.Spawned || !base.Available())
            {
                return false;
            }
            currentTarget = target;
            currentDestination = dest;
            this.surpriseAttack = surpriseAttack;
            canHitNonTargetPawnsNow = canHitNonTargetPawns;
            this.preventFriendlyFire = preventFriendlyFire;
            if (!CanHitTarget(target))
            {
                return false;
            }
            return base.TryCastShot();
        }
    }

    public class CompProperties_AbilityHellfireATGM : CompProperties_AbilityEffect
    {
        public CompProperties_AbilityHellfireATGM()
        {
            compClass = typeof(CompAbilityEffect_HellfireATGM);
        }
    }

    public class CompAbilityEffect_HellfireATGM : CompAbilityEffect
    {
        public override bool CanCast
        {
            get
            {
                return TryFindLauncher(parent?.pawn, out var apparel, out var reloadable, out var verb)
                    && reloadable.CanBeUsed(out _);
            }
        }

        public override bool Valid(LocalTargetInfo target, bool throwMessages = false)
        {
            if (!base.Valid(target, throwMessages))
            {
                return false;
            }
            return TryFindLauncher(parent?.pawn, out var apparel, out var reloadable, out var verb)
                && reloadable.CanBeUsed(out _);
        }

        public override bool AICanTargetNow(LocalTargetInfo target)
        {
            Pawn pawn = parent?.pawn;
            if (pawn == null || IsPlayerOwned(pawn))
            {
                return false;
            }
            return TryFindLauncher(pawn, out var apparel, out var reloadable, out var verb)
                && verb.ReadyForAbility;
        }

        public override void Apply(LocalTargetInfo target, LocalTargetInfo dest)
        {
            base.Apply(target, dest);

            Pawn pawn = parent?.pawn;
            if (!TryFindLauncher(pawn, out var apparel, out var reloadable, out var verb))
            {
                return;
            }

            ThingDef weaponDef = apparel.def;
            ThingDef projectileDef = verb.Projectile;
            bool burst = verb.BurstShotCount > 1;
            bool preventFriendlyFire = parent.verb.preventFriendlyFire;
            // An apparel's verb instances should already track their wearer, but set
            // it explicitly so the ability remains safe after load or re-equipping.
            verb.caster = pawn;

            // The original Verb_LaunchProjectile.WarmupComplete logged the shot and
            // TryCastShot consumed the apparel's final charge. Keep both effects.
            if (!verb.TryCastShotAt(target, dest, surpriseAttack: false, canHitNonTargetPawns: true,
                    preventFriendlyFire: preventFriendlyFire))
            {
                return;
            }

            Find.BattleLog.Add(new BattleLogEntry_RangedFire(pawn, target.Thing, weaponDef, projectileDef, burst));
            apparel.Notify_UsedWeapon(pawn);
        }

        private static bool IsPlayerOwned(Pawn pawn)
        {
            if (pawn == null)
            {
                return false;
            }
            if (pawn.IsColonistPlayerControlled || pawn.IsColonyMechPlayerControlled ||
                pawn.IsColonySubhumanPlayerControlled)
            {
                return true;
            }
            return pawn.Faction == Faction.OfPlayer;
        }

        private static bool TryFindLauncher(Pawn pawn, out Apparel apparel,
            out CompApparelReloadable reloadable, out Verb_HellfireATGM verb)
        {
            apparel = null;
            reloadable = null;
            verb = null;
            if (pawn?.apparel == null)
            {
                return false;
            }

            List<Apparel> worn = pawn.apparel.WornApparel;
            for (int i = 0; i < worn.Count; i++)
            {
                Apparel item = worn[i];
                if (item == null || item.def.defName != "Cinder_HellfireATGM")
                {
                    continue;
                }

                CompApparelReloadable itemReloadable = item.TryGetComp<CompApparelReloadable>();
                CompApparelVerbOwner itemOwner = item.TryGetComp<CompApparelVerbOwner>();
                if (itemReloadable == null || itemOwner == null)
                {
                    continue;
                }

                Verb_HellfireATGM launchVerb = null;
                List<Verb> verbs = itemOwner.AllVerbs;
                for (int j = 0; j < verbs.Count; j++)
                {
                    if (verbs[j] is Verb_HellfireATGM candidate)
                    {
                        launchVerb = candidate;
                        break;
                    }
                }
                if (launchVerb == null)
                {
                    continue;
                }

                apparel = item;
                reloadable = itemReloadable;
                verb = launchVerb;
                return true;
            }
            return false;
        }
    }

    /// <summary>
    /// Older saves serialized an empty abilities list for the ATGM. Adding the new
    /// ability to the def lets new items initialize naturally, but the game's
    /// FillOrUpdateAbilities does not append def abilities to an existing non-null
    /// list, so migrate those existing items when they are loaded or queried.
    /// </summary>
    [HarmonyPatch(typeof(Apparel), nameof(Apparel.FillOrUpdateAbilities))]
    internal static class Apparel_FillOrUpdateAbilities_HellfireMigration
    {
        private static void Postfix(Apparel __instance)
        {
            if (__instance?.def?.defName != "Cinder_HellfireATGM")
            {
                return;
            }

            List<AbilityDef> defAbilities = __instance.def.apparel?.abilities;
            if (defAbilities == null || defAbilities.Count == 0)
            {
                return;
            }

            var field = AccessTools.Field(typeof(Apparel), "abilities");
            if (field == null)
            {
                return;
            }
            var abilities = field.GetValue(__instance) as List<Ability>;
            if (abilities == null)
            {
                return;
            }

            bool added = false;
            Pawn wearer = __instance.Wearer;
            for (int i = 0; i < defAbilities.Count; i++)
            {
                AbilityDef def = defAbilities[i];
                if (def == null)
                {
                    continue;
                }

                bool present = false;
                for (int j = 0; j < abilities.Count; j++)
                {
                    if (abilities[j]?.def == def)
                    {
                        present = true;
                        break;
                    }
                }
                if (present)
                {
                    continue;
                }

                Ability ability = AbilityUtility.MakeAbility(def, wearer);
                ability.pawn = wearer;
                ability.verb.caster = wearer;
                abilities.Add(ability);
                added = true;
            }

            if (added)
            {
                wearer?.abilities?.Notify_TemporaryAbilitiesChanged();
            }
        }
    }
}
