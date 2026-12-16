using HoldPlugin.Contracts;
using MediatR;
using VatSysExtensions.Core;
using VatSysExtensions.Core.BackgroundWork;
using VatSysExtensions.Windows;

namespace HoldPlugin.Handlers;

public class HoldPointRemovedHandler(
    HoldRepository holdRepository,
    HoldSlotRepository holdSlotRepository,
    HoldService holdService,
    HoldWindows holdWindows,
    WindowManager windowManager,
    WorkQueue workQueue,
    IErrorWindow errorWindow)
    : IRequestHandler<HoldPointRemovedCommand>
{
    public Task Handle(HoldPointRemovedCommand request, CancellationToken cancellationToken)
    {
        workQueue.Enqueue(async _ =>
        {
            try
            {
                if (!holdSlotRepository.TryFreeSlot(request.PointName))
                    return;

                // Close the window for this hold point
                windowManager.Close(WindowKeys.HoldFor(request.PointName));

                // Check if any aircraft were holding at this point
                var holdsAtRemovedPoint = holdRepository.GetHolds().Where(h => h.HoldPoint == request.PointName).ToArray();

                // If aircraft exist, they need to be shown in OTHER window
                if (holdsAtRemovedPoint.Any())
                {
                    holdService.RefreshHolds();
                    holdWindows.EnsureHoldWindowsAreOpen();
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
