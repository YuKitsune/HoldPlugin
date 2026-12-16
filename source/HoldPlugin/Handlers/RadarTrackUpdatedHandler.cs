using HoldPlugin.Contracts;
using MediatR;
using VatSysExtensions.Core;
using VatSysExtensions.Core.BackgroundWork;
using VatSysExtensions.Windows;

namespace HoldPlugin.Handlers;

public class RadarTrackUpdatedHandler(
    HoldRepository holdRepository,
    HoldService holdService,
    WorkQueue workQueue,
    IErrorWindow errorWindow)
    : INotificationHandler<RadarTrackUpdatedNotification>
{
    public Task Handle(RadarTrackUpdatedNotification notification, CancellationToken cancellationToken)
    {
        var updated = notification.RadarTrack;

        workQueue.Enqueue(async _ =>
        {
            try
            {
                if (updated.CoupledFDR is null)
                    return;

                var holdItem = holdRepository.Find(updated.CoupledFDR.Callsign);
                if (holdItem is null)
                    return;

                // vatSys sends a radar update for each track every few seconds. Refresh the hold lists only when the
                // level changes, because each refresh posts to the UI thread.
                if (holdItem.Level == updated.CorrectedAltitude)
                    return;

                holdRepository.Update(holdItem.Callsign, h => h with { Level = updated.CorrectedAltitude });
                holdService.RefreshHolds();
            }
            catch (Exception ex)
            {
                errorWindow.Show(ex.Message);
            }
        });

        return Task.CompletedTask;
    }
}
