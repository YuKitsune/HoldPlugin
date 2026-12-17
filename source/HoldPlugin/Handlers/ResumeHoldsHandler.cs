using HoldPlugin.Contracts;
using MediatR;
using VatSysExtensions.Core;
using VatSysExtensions.Core.BackgroundWork;

namespace HoldPlugin.Handlers;

/// <summary>
///     Finds the holds and the delays in the flight plans that are already there when the extension starts (for example,
///     after a reload). The hold lists show the holds again, and the ETOs include the delays again.
/// </summary>
public class ResumeHoldsHandler(
    FdrSubscriptions fdrSubscriptions,
    HoldService holdService,
    WorkQueue workQueue,
    IErrorWindow errorWindow)
    : INotificationHandler<ResumeHoldsNotification>
{
    public Task Handle(ResumeHoldsNotification notification, CancellationToken cancellationToken)
    {
        workQueue.Enqueue(async _ =>
        {
            try
            {
                foreach (var fdr in fdrSubscriptions.SubscribeToAllFDRs())
                {
                    // Initiates the hold in the remarks. A new hold also updates the ETOs.
                    holdService.SyncHold(fdr);

                    // The patches add the delays (DLE) in the remarks to the ETOs. The ETOs were calculated without
                    // them while the extension did not run.
                    if (DelayRemarks.ParseDelays(fdr).Length > 0)
                        holdService.UpdateEstimates(fdr);
                }
            }
            catch (Exception ex)
            {
                errorWindow.Show(ex.Message);
            }
        });

        return Task.CompletedTask;
    }
}
