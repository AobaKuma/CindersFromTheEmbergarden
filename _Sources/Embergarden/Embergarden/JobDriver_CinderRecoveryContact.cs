using System.Collections.Generic;
using RimWorld;
using Verse;
using Verse.AI;

namespace Embergarden
{
    public class JobDriver_CinderRecoveryContact : JobDriver
    {
        public override bool TryMakePreToilReservations(bool errorOnFailed)
        {
            return pawn.Reserve(job.targetA, job, 1, -1, null, errorOnFailed);
        }

        protected override IEnumerable<Toil> MakeNewToils()
        {
            this.FailOnDespawnedOrNull(TargetIndex.A);
            yield return Toils_Goto.GotoCell(TargetIndex.A, PathEndMode.InteractionCell)
                .FailOn(delegate(Toil to)
                {
                    Building_CommsConsole console = to.actor.jobs.curJob
                        .GetTarget(TargetIndex.A).Thing as Building_CommsConsole;
                    return console == null || !console.CanUseCommsNow;
                });

            Toil open = ToilMaker.MakeToil("MakeNewToils");
            open.initAction = delegate
            {
                Pawn actor = open.actor;
                Building_CommsConsole console = actor.jobs.curJob
                    .GetTarget(TargetIndex.A).Thing as Building_CommsConsole;
                if (console != null && console.CanUseCommsNow &&
                    CinderRecoveryUtility.IsContactOptionAvailable(console, actor))
                {
                    CinderRecoveryUtility.OpenContactDialog(console);
                }
            };
            yield return open;
        }
    }
}
