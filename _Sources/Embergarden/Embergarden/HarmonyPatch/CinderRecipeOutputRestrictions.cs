using System.Collections.Generic;
using System.Linq;
using HarmonyLib;
using Verse;

namespace Embergarden
{
    // Standard recipe product generation is centralized in this method. If
    // any ingredient (or the dominant ingredient) is a crystal corpse, replace
    // the whole product sequence with an empty one. This covers recipes added
    // by other mods that use the standard bill system, including recipes with
    // ordinary products and special products.
    [HarmonyPatch(typeof(GenRecipe), nameof(GenRecipe.MakeRecipeProducts))]
    internal static class Patch_GenRecipe_MakeRecipeProducts_CinderCrystalCorpse
    {
        private static void Postfix(
            List<Thing> ingredients,
            Thing dominantIngredient,
            ref IEnumerable<Thing> __result)
        {
            if (!ContainsCrystalCorpse(ingredients) &&
                !IsCrystalCorpse(dominantIngredient))
            {
                return;
            }

            __result = Enumerable.Empty<Thing>();
        }

        private static bool ContainsCrystalCorpse(List<Thing> ingredients)
        {
            if (ingredients == null)
            {
                return false;
            }

            for (int i = 0; i < ingredients.Count; i++)
            {
                if (IsCrystalCorpse(ingredients[i]))
                {
                    return true;
                }
            }

            return false;
        }

        private static bool IsCrystalCorpse(Thing thing)
        {
            if (thing is Corpse corpse)
            {
                return CinderCrystalCorpseUtility.IsCrystalCorpse(corpse);
            }

            if (thing is Pawn pawn)
            {
                return CinderCrystalCorpseUtility.IsCrystalCorpsePawn(pawn);
            }

            return false;
        }
    }
}
