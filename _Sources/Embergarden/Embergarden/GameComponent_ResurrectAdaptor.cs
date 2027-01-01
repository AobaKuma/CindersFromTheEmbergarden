using System;
using RimWorld;
using RimWorld.Planet;
using System.Collections.Generic;
using Verse;

namespace Embergarden
{
    public class GameComponent_ResurrectAdaptor : GameComponent
    {
        public GameComponent_ResurrectAdaptor(Game game)
        {
            // Runs when a Game is constructed (new game or load), before any map spawns things.
            CompVehicleWeapon.cachedVehicldesPawns.Clear();
        }

        public List<HediffComp_LimitedResurrect> hediffs = [];

        public override void GameComponentTick()
        {
            if (hediffs.Count == 0)
            {
                return;
            }

            var ro = hediffs.ToArray();
            for (int i = 0; i < ro.Length; i++)
            {
                var resurrect = ro[i];
                if (resurrect == null)
                {
                    hediffs.Remove(resurrect);
                    continue;
                }

                hediffs.Remove(resurrect);
                try
                {
                    resurrect.Resurrect();
                }
                catch (Exception ex)
                {
                    Log.ErrorOnce(
                        "[Embergarden] A queued Cinder resurrection failed and was removed " +
                        "from the queue to prevent a repeated-error loop.\n" + ex, 0x25011B);
                }
            }
        }

        public override void LoadedGame()
        {
            var def = DefDatabase<FactionDef>.GetNamed("Cinder_ESDSP", false);
            if (def != null && Find.FactionManager.FirstFactionOfDef(def) == null)
            {
                Log.Warning("[Cinder from the Embergarden] Cradle faction missing. Recreating");
                FactionGenerator.GenerateFactionsIntoWorldLayer(Find.World.grid.Surface, [def]);
            }
        }
    }
}
