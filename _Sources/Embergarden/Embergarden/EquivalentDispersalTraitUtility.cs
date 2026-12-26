using System;
using System.Collections;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using RimWorld;
using UnityEngine;
using Verse;

namespace Embergarden
{
    internal enum TraitGainSource
    {
        None,
        CrystallizationComa,
        EquivalentDispersal
    }

    internal static class EquivalentDispersalTraitUtility
    {
        private static readonly Lazy<HashSet<ThoughtDef>> DrugMoodThoughts =
            new Lazy<HashSet<ThoughtDef>>(BuildDrugMoodThoughts);

        private static readonly Lazy<HashSet<HediffDef>> DrugHediffs =
            new Lazy<HashSet<HediffDef>>(BuildDrugHediffs);

        private static readonly Lazy<HediffDef> GhoulHediff =
            new Lazy<HediffDef>(() => DefDatabase<HediffDef>.GetNamedSilentFail("Ghoul"));

        internal static bool HasTrait(Pawn pawn, TraitDef trait)
        {
            return trait != null && pawn?.story?.traits != null && pawn.story.traits.HasTrait(trait);
        }

        internal static bool HasEmotionalImbalance(Pawn pawn)
        {
            return HasTrait(pawn, Cider_DefOf.Cinder_EquivalentDispersal_EmotionalImbalance);
        }

        internal static bool HasJoyDeprivation(Pawn pawn)
        {
            return HasTrait(pawn, Cider_DefOf.Cinder_EquivalentDispersal_JoyDeprivation);
        }

        internal static bool HasWeary(Pawn pawn)
        {
            return HasTrait(pawn, Cider_DefOf.Cinder_EquivalentDispersal_Weary);
        }

        internal static bool HasRealityLock(Pawn pawn)
        {
            return HasTrait(pawn, Cider_DefOf.Cinder_EquivalentDispersal_RealityLock);
        }

        internal static bool HasCubeEradication(Pawn pawn)
        {
            return HasTrait(pawn, Cider_DefOf.Cinder_EquivalentDispersal_CubeEradication);
        }

        internal static bool HasNeurotransmitterReplacement(Pawn pawn)
        {
            return HasTrait(pawn, Cider_DefOf.Cinder_EquivalentDispersal_NeurotransmitterReplacement);
        }

        internal static bool IsAddiction(Hediff hediff)
        {
            return hediff is Hediff_Addiction ||
                   hediff is Hediff_ChemicalDependency ||
                   IsAddictionDef(hediff?.def);
        }

        internal static bool IsAddictionDef(HediffDef def)
        {
            if (def == null)
            {
                return false;
            }

            if (def.IsAddiction)
            {
                return true;
            }

            return def.hediffClass != null &&
                   (typeof(Hediff_Addiction).IsAssignableFrom(def.hediffClass) ||
                    typeof(Hediff_ChemicalDependency).IsAssignableFrom(def.hediffClass));
        }

        internal static int GetDrugDurationMultiplier(Pawn pawn)
        {
            if (pawn == null)
            {
                return 1;
            }

            if (HasWeary(pawn))
            {
                return 4;
            }

            return HasJoyDeprivation(pawn) ? 2 : 1;
        }

        internal static int GetPermanentDrugDurationTicks(Pawn pawn)
        {
            if (pawn == null)
            {
                return 0;
            }

            if (HasWeary(pawn))
            {
                return 60000;
            }

            return HasJoyDeprivation(pawn) ? 120000 : 0;
        }

        internal static bool IsBrainCondition(Hediff hediff)
        {
            if (hediff?.def == null || !hediff.def.isBad || IsAddiction(hediff))
            {
                return false;
            }

            string defName = hediff.def.defName;
            if (defName == "Dementia" ||
                defName == "Alzheimers" ||
                defName == "CrumblingMind" ||
                defName == "CrumbledMind" ||
                defName == "CrumblingMindUndiagnosedDuplication" ||
                defName == "CrumblingMindUndiagnosedCreepjoiner" ||
                defName == "PsychicBreakdown" ||
                defName == "DuplicateSickness")
            {
                return true;
            }

            if (hediff.def.defaultInstallPart?.defName == "Brain")
            {
                return true;
            }

            return hediff.Part?.def?.defName == "Brain";
        }

        internal static bool ClearGhoul(Pawn pawn)
        {
            HediffSet hediffSet = pawn?.health?.hediffSet;
            if (hediffSet == null || !pawn.RaceProps.Humanlike)
            {
                return false;
            }

            HediffDef ghoulDef = GhoulHediff.Value;
            bool isGhoul = pawn.mutant?.Def?.defName == "Ghoul" ||
                           (ghoulDef != null && hediffSet.HasHediff(ghoulDef, false));
            if (!isGhoul)
            {
                return false;
            }

            var prosthetics = new List<KeyValuePair<Hediff, ThingDef>>();
            for (int i = 0; i < hediffSet.hediffs.Count; i++)
            {
                Hediff hediff = hediffSet.hediffs[i];
                if (TryGetGhoulProstheticItem(hediff, out ThingDef item))
                {
                    prosthetics.Add(new KeyValuePair<Hediff, ThingDef>(hediff, item));
                }
            }

            for (int i = 0; i < prosthetics.Count; i++)
            {
                Hediff hediff = prosthetics[i].Key;
                ThingDef itemDef = prosthetics[i].Value;
                SpawnGhoulProstheticItem(pawn, itemDef);

                if (!hediffSet.hediffs.Contains(hediff))
                {
                    continue;
                }

                if (hediff is Hediff_AddedPart && hediff.Part != null)
                {
                    pawn.health.RestorePart(hediff.Part, null, checkStateChange: false);
                }
                else
                {
                    pawn.health.RemoveHediff(hediff);
                }
            }

            Pawn_MutantTracker mutant = pawn.mutant;
            if (mutant != null && mutant.Def?.defName == "Ghoul")
            {
                if (mutant.HasTurned)
                {
                    mutant.Revert();
                }
                else
                {
                    pawn.mutant = null;
                }
            }

            if (ghoulDef != null)
            {
                Hediff ghoulHediff = hediffSet.GetFirstHediffOfDef(ghoulDef);
                if (ghoulHediff != null)
                {
                    pawn.health.RemoveHediff(ghoulHediff);
                }
            }

            RestoreHumanAppearance(pawn);
            return true;
        }

        private static void RestoreHumanAppearance(Pawn pawn)
        {
            if (pawn?.story == null || !pawn.RaceProps.Humanlike)
            {
                return;
            }

            IEnumerable<HeadTypeDef> raceHeadTypes = GetAlienRaceHeadTypes(pawn);
            IEnumerable<HeadTypeDef> headTypes =
                DefDatabase<HeadTypeDef>.AllDefs.Where(head => head.randomChosen);
            if (raceHeadTypes != null)
            {
                headTypes = headTypes.Where(head => raceHeadTypes.Contains(head));
            }

            if (!pawn.story.TryGetRandomHeadFromSet(headTypes))
            {
                if (raceHeadTypes != null)
                {
                    pawn.story.TryGetRandomHeadFromSet(raceHeadTypes);
                }
                else
                {
                    pawn.story.TryGetRandomHeadFromSet(DefDatabase<HeadTypeDef>.AllDefs);
                }
            }

            HairDef hair = PawnStyleItemChooser.RandomHairFor(pawn);
            if (hair != null)
            {
                pawn.story.hairDef = hair;
            }

            RestoreSkinColor(pawn);
            pawn.Drawer?.renderer?.SetAllGraphicsDirty();
        }

        private static void RestoreSkinColor(Pawn pawn)
        {
            bool isAlienRace = GetAlienRacePartGenerator(pawn) != null;
            RestoreGeneSkinColor(pawn, isAlienRace);
            RestoreAlienSkinColor(pawn);
        }

        private static void RestoreGeneSkinColor(Pawn pawn, bool isAlienRace)
        {
            if (pawn?.story == null)
            {
                return;
            }

            Color? skinColorOverride = null;
            bool skinIsHairColor = false;
            if (pawn.genes != null)
            {
                foreach (Gene gene in pawn.genes.GenesListForReading)
                {
                    if (gene == null || !gene.Active)
                    {
                        continue;
                    }

                    if (gene.def.skinIsHairColor)
                    {
                        skinIsHairColor = true;
                    }
                    else if (gene.def.skinColorOverride.HasValue)
                    {
                        skinColorOverride = gene.def.skinColorOverride.Value;
                    }
                }
            }

            if (!skinIsHairColor && !skinColorOverride.HasValue)
            {
                skinColorOverride = pawn.kindDef?.skinColorOverride;
            }

            pawn.story.skinColorOverride = skinIsHairColor
                ? pawn.story.HairColor
                : skinColorOverride;

            if (pawn.genes == null)
            {
                return;
            }

            GeneDef melaninGene = pawn.genes.GetMelaninGene();
            if (melaninGene == null &&
                (!isAlienRace || pawn.def == ThingDefOf.Human) &&
                PawnSkinColors.SkinColorGenesInOrder.Count > 0)
            {
                melaninGene = PawnSkinColors.RandomSkinColorGene(pawn);
                if (melaninGene != null)
                {
                    pawn.genes.AddGene(melaninGene, false);
                }
            }

            if (melaninGene != null && melaninGene.skinColorBase.HasValue)
            {
                pawn.story.SkinColorBase = melaninGene.skinColorBase.Value;
            }
        }

        private static void RestoreAlienSkinColor(Pawn pawn)
        {
            object partGenerator = GetAlienRacePartGenerator(pawn);
            object alienComp = GetAlienComp(pawn);
            if (partGenerator == null || alienComp == null)
            {
                return;
            }

            Color? finalColor = pawn.story.skinColorOverride;
            if (!finalColor.HasValue && pawn.genes != null)
            {
                GeneDef melaninGene = pawn.genes.GetMelaninGene();
                if (melaninGene != null && melaninGene.skinColorBase.HasValue)
                {
                    finalColor = melaninGene.skinColorBase.Value;
                }
            }

            if (finalColor.HasValue)
            {
                SetAlienChannel(alienComp, "skin", finalColor.Value, finalColor.Value);
                SetAlienChannel(alienComp, "skinBase", finalColor.Value, finalColor.Value);
                pawn.story.SkinColorBase = finalColor.Value;
                return;
            }

            object skinChannel = GetAlienColorChannel(partGenerator, "skin");
            if (skinChannel == null)
            {
                SetAlienChannel(alienComp, "skin", pawn.story.SkinColorBase,
                    pawn.story.SkinColorBase);
                SetAlienChannel(alienComp, "skinBase", pawn.story.SkinColorBase,
                    pawn.story.SkinColorBase);
                return;
            }

            object generated = GenerateAlienChannel(alienComp, skinChannel);
            if (generated == null)
            {
                return;
            }

            FieldInfo firstField = generated.GetType().GetField("first",
                BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic);
            FieldInfo secondField = generated.GetType().GetField("second",
                BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic);
            if (firstField == null)
            {
                return;
            }

            Color first = (Color)firstField.GetValue(generated);
            Color second = secondField != null ? (Color)secondField.GetValue(generated) : first;
            SetAlienChannel(alienComp, "skin", first, second);
            SetAlienChannel(alienComp, "skinBase", first, second);
            pawn.story.SkinColorBase = first;
        }

        private static object GetAlienRacePartGenerator(Pawn pawn)
        {
            object raceDef = pawn?.def;
            if (raceDef == null)
            {
                return null;
            }

            Type raceType = raceDef.GetType();
            FieldInfo alienRaceField = raceType.GetField("alienRace",
                BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic);
            if (alienRaceField == null)
            {
                return null;
            }

            object alienRace = alienRaceField.GetValue(raceDef);
            object generalSettings = alienRace?.GetType()
                .GetField("generalSettings", BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic)
                ?.GetValue(alienRace);
            return generalSettings?.GetType()
                .GetField("alienPartGenerator", BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic)
                ?.GetValue(generalSettings);
        }

        private static IEnumerable<HeadTypeDef> GetAlienRaceHeadTypes(Pawn pawn)
        {
            object partGenerator = GetAlienRacePartGenerator(pawn);
            PropertyInfo headTypesProperty = partGenerator?.GetType().GetProperty("HeadTypes",
                BindingFlags.Instance | BindingFlags.Public);
            return headTypesProperty?.GetValue(partGenerator) as IEnumerable<HeadTypeDef>;
        }

        private static object GetAlienComp(Pawn pawn)
        {
            if (pawn?.AllComps == null)
            {
                return null;
            }

            for (int i = 0; i < pawn.AllComps.Count; i++)
            {
                object comp = pawn.AllComps[i];
                if (comp != null &&
                    comp.GetType().Name == "AlienComp" &&
                    comp.GetType().FullName.StartsWith("AlienRace"))
                {
                    return comp;
                }
            }

            return null;
        }

        private static object GetAlienColorChannel(object partGenerator, string channelName)
        {
            FieldInfo channelsField = partGenerator.GetType().GetField("colorChannels",
                BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic);
            object channelsValue = channelsField?.GetValue(partGenerator);
            if (!(channelsValue is IEnumerable channels))
            {
                return null;
            }

            foreach (object channel in channels)
            {
                if (channel == null)
                {
                    continue;
                }

                FieldInfo nameField = channel.GetType().GetField("name",
                    BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic);
                PropertyInfo nameProperty = channel.GetType().GetProperty("name",
                    BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic);
                object name = nameField?.GetValue(channel) ?? nameProperty?.GetValue(channel);
                if (name as string == channelName)
                {
                    return channel;
                }
            }

            return null;
        }

        private static object GenerateAlienChannel(object alienComp, object channel)
        {
            MethodInfo generateChannel = alienComp.GetType()
                .GetMethods(BindingFlags.Instance | BindingFlags.Public)
                .FirstOrDefault(method => method.Name == "GenerateChannel" &&
                                         method.GetParameters().Length == 2);
            return generateChannel?.Invoke(alienComp, new object[] { channel, null });
        }

        private static void SetAlienChannel(object alienComp, string channelName, Color first, Color second)
        {
            MethodInfo getChannel = alienComp.GetType().GetMethod("GetChannel", new[] { typeof(string) });
            object tuple = getChannel?.Invoke(alienComp, new object[] { channelName });
            if (tuple == null)
            {
                return;
            }

            FieldInfo firstField = tuple.GetType().GetField("first",
                BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic);
            FieldInfo secondField = tuple.GetType().GetField("second",
                BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic);
            firstField?.SetValue(tuple, first);
            secondField?.SetValue(tuple, second);
        }

        private static bool TryGetGhoulProstheticItem(Hediff hediff, out ThingDef item)
        {
            item = null;
            if (hediff?.def == null ||
                !(hediff is Hediff_Implant || hediff is Hediff_AddedPart))
            {
                return false;
            }

            ThingDef thing = DefDatabase<ThingDef>.GetNamedSilentFail(hediff.def.defName);
            if (thing?.techHediffsTags == null || !thing.techHediffsTags.Contains("Ghoul"))
            {
                return false;
            }

            item = thing;
            return true;
        }

        private static void SpawnGhoulProstheticItem(Pawn pawn, ThingDef itemDef)
        {
            if (itemDef == null || pawn?.MapHeld == null || !pawn.PositionHeld.IsValid)
            {
                return;
            }

            Thing item = ThingMaker.MakeThing(itemDef);
            GenPlace.TryPlaceThing(item, pawn.PositionHeld, pawn.MapHeld, ThingPlaceMode.Near);
        }

        internal static void ApplyPermanentTraits(
            Pawn pawn,
            bool clearedBrainCondition,
            int clearedAddictionCount,
            bool clearedGoldenCubeHediff,
            bool clearedGhoul,
            TraitGainSource source)
        {
            if (pawn?.story?.traits == null || !pawn.RaceProps.Humanlike)
            {
                return;
            }

            if (source == TraitGainSource.CrystallizationComa && clearedGhoul)
            {
                ApplyGhoulCostTrait(pawn, source);
                return;
            }

            ApplyDependencyCostTraits(pawn, clearedAddictionCount, source);

            if (clearedBrainCondition || clearedGhoul)
            {
                ApplyBrainConditionCostTrait(pawn, source);
            }

            if (clearedGoldenCubeHediff)
            {
                GrantCubeEradication(pawn, source);
            }
        }

        internal static void ApplyDependencyCostTraits(Pawn pawn, int clearedAddictionCount, TraitGainSource source)
        {
            if (pawn?.story?.traits == null || !pawn.RaceProps.Humanlike || clearedAddictionCount <= 0)
            {
                return;
            }

            int addictionSlots = Math.Min(clearedAddictionCount, 3);
            for (int i = 0; i < addictionSlots; i++)
            {
                ApplyAddictionCostTrait(pawn, source);
            }

            for (int i = 3; i < clearedAddictionCount; i++)
            {
                ApplyBrainConditionCostTrait(pawn, source);
            }
        }

        internal static bool IsDrugMoodThought(ThoughtDef thoughtDef)
        {
            if (thoughtDef == null)
            {
                return false;
            }

            if (DrugMoodThoughts.Value.Contains(thoughtDef))
            {
                return true;
            }

            Type hediffClass = thoughtDef.hediff?.hediffClass;
            return hediffClass != null &&
                   (typeof(Hediff_High).IsAssignableFrom(hediffClass) ||
                    typeof(Hediff_Alcohol).IsAssignableFrom(hediffClass));
        }

        internal static bool IsDrugHediff(HediffDef def)
        {
            if (def == null)
            {
                return false;
            }

            if (def.IsAddiction)
            {
                return true;
            }

            Type hediffClass = def.hediffClass;
            if (hediffClass != null &&
                (typeof(Hediff_Addiction).IsAssignableFrom(hediffClass) ||
                 typeof(Hediff_High).IsAssignableFrom(hediffClass) ||
                 typeof(Hediff_Alcohol).IsAssignableFrom(hediffClass)))
            {
                return true;
            }

            return DrugHediffs.Value.Contains(def);
        }

        internal static bool IsPermanentDrugHediff(Hediff hediff)
        {
            if (hediff?.def == null || !IsDrugHediff(hediff.def))
            {
                return false;
            }

            if (!(hediff is HediffWithComps withComps))
            {
                return true;
            }

            if (withComps.GetComp<HediffComp_Disappears>() != null)
            {
                return false;
            }

            if (withComps.comps != null)
            {
                for (int i = 0; i < withComps.comps.Count; i++)
                {
                    if (withComps.comps[i] is HediffComp_SeverityModifierBase severity &&
                        severity.SeverityChangePerDay() < 0f)
                    {
                        return false;
                    }
                }
            }

            return true;
        }

        internal static void ApplyAddictionCostTrait(Pawn pawn, TraitGainSource source = TraitGainSource.None)
        {
            if (pawn?.story?.traits == null || !pawn.RaceProps.Humanlike)
            {
                return;
            }

            GrantRandomMissingTrait(
                pawn,
                source,
                Cider_DefOf.Cinder_EquivalentDispersal_JoyDeprivation,
                Cider_DefOf.Cinder_EquivalentDispersal_Weary,
                Cider_DefOf.Cinder_EquivalentDispersal_NeurotransmitterReplacement);

            if (HasJoyDeprivation(pawn))
            {
                ApplyJoyDeprivationTraitEffect(pawn);
            }

            if (HasWeary(pawn))
            {
                ApplyWearyTraitEffect(pawn);
            }

            if (HasNeurotransmitterReplacement(pawn))
            {
                ApplyNeurotransmitterReplacementEffect(pawn);
            }
        }

        internal static void ApplyBrainConditionCostTrait(Pawn pawn, TraitGainSource source = TraitGainSource.None)
        {
            if (pawn?.story?.traits == null || !pawn.RaceProps.Humanlike)
            {
                return;
            }

            GrantRandomMissingTrait(
                pawn,
                source,
                Cider_DefOf.Cinder_EquivalentDispersal_EmotionalImbalance,
                Cider_DefOf.Cinder_EquivalentDispersal_MentalAnchoring,
                Cider_DefOf.Cinder_EquivalentDispersal_RealityLock);
        }

        internal static void ApplyJoyDeprivationTraitEffect(Pawn pawn)
        {
            HediffSet hediffSet = pawn?.health?.hediffSet;
            if (hediffSet == null || !HasJoyDeprivation(pawn))
            {
                return;
            }

            for (int i = 0; i < hediffSet.hediffs.Count; i++)
            {
                Hediff hediff = hediffSet.hediffs[i];
                if (IsPermanentDrugHediff(hediff))
                {
                    hediff.ageTicks = 0;
                }
            }
        }

        internal static void ApplyWearyTraitEffect(Pawn pawn)
        {
            if (HasWeary(pawn))
            {
                ClearDrugHediffs(pawn);
            }
        }

        internal static void ApplyNeurotransmitterReplacementEffect(Pawn pawn)
        {
            if (HasNeurotransmitterReplacement(pawn))
            {
                ClearDrugHediffs(pawn);
            }
        }

        internal static void ClearDrugHediffs(Pawn pawn)
        {
            HediffSet hediffSet = pawn?.health?.hediffSet;
            if (hediffSet == null)
            {
                return;
            }

            var toRemove = new List<Hediff>();
            for (int i = 0; i < hediffSet.hediffs.Count; i++)
            {
                Hediff hediff = hediffSet.hediffs[i];
                if (IsDrugHediff(hediff?.def))
                {
                    toRemove.Add(hediff);
                }
            }

            for (int i = 0; i < toRemove.Count; i++)
            {
                Hediff hediff = toRemove[i];
                if (hediffSet.hediffs.Contains(hediff))
                {
                    pawn.health.RemoveHediff(hediff);
                }
            }
        }

        private static void GrantCubeEradication(Pawn pawn, TraitGainSource source)
        {
            TraitDef trait = Cider_DefOf.Cinder_EquivalentDispersal_CubeEradication;
            if (trait != null && !pawn.story.traits.HasTrait(trait))
            {
                pawn.story.traits.GainTrait(new Trait(trait, 0));
                NotifyTraitGained(pawn, trait, source);
            }
        }

        internal static void ApplyGhoulCostTrait(Pawn pawn, TraitGainSource source)
        {
            GrantRandomMissingTrait(
                pawn,
                source,
                Cider_DefOf.Cinder_DeathStillness,
                Cider_DefOf.Cinder_Rage,
                Cider_DefOf.Cinder_HollowShell);
        }

        private static void GrantRandomMissingTrait(Pawn pawn, TraitGainSource source, params TraitDef[] traits)
        {
            var candidates = new List<TraitDef>();
            for (int i = 0; i < traits.Length; i++)
            {
                TraitDef trait = traits[i];
                if (trait != null && !pawn.story.traits.HasTrait(trait))
                {
                    candidates.Add(trait);
                }
            }

            if (candidates.Count == 0)
            {
                return;
            }

            TraitDef selected = candidates[Rand.Range(0, candidates.Count)];
            pawn.story.traits.GainTrait(new Trait(selected, 0));
            NotifyTraitGained(pawn, selected, source);
        }

        private static void NotifyTraitGained(Pawn pawn, TraitDef trait, TraitGainSource source)
        {
            if (source == TraitGainSource.None || pawn == null || trait == null)
            {
                return;
            }

            string key = source == TraitGainSource.CrystallizationComa
                ? "Cinder_TraitGainedByCrystallizationComa"
                : "Cinder_TraitGainedByEquivalentDispersal";
            Messages.Message(
                key.Translate(pawn.Named("PAWN"), trait.LabelCap.Named("TRAIT")),
                pawn,
                MessageTypeDefOf.NeutralEvent,
                false);
        }

        private static HashSet<HediffDef> BuildDrugHediffs()
        {
            var drugHediffs = new HashSet<HediffDef>();
            foreach (ThingDef thing in DefDatabase<ThingDef>.AllDefsListForReading)
            {
                if (thing == null || !thing.IsDrug || thing.ingestible?.outcomeDoers == null)
                {
                    continue;
                }

                for (int i = 0; i < thing.ingestible.outcomeDoers.Count; i++)
                {
                    if (thing.ingestible.outcomeDoers[i] is IngestionOutcomeDoer_GiveHediff give &&
                        give.hediffDef != null)
                    {
                        drugHediffs.Add(give.hediffDef);
                    }
                }
            }

            return drugHediffs;
        }

        private static HashSet<ThoughtDef> BuildDrugMoodThoughts()
        {
            var thoughts = new HashSet<ThoughtDef>();
            foreach (ThoughtDef thought in DefDatabase<ThoughtDef>.AllDefsListForReading)
            {
                if (thought?.hediff != null && DrugHediffs.Value.Contains(thought.hediff))
                {
                    thoughts.Add(thought);
                }
            }

            return thoughts;
        }
    }
}
