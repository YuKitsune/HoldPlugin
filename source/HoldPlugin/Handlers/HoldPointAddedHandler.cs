using HoldPlugin.Contracts;
using HoldPlugin.ViewModels;
using MediatR;
using VatSysExtensions.Core;
using VatSysExtensions.Core.BackgroundWork;
using VatSysExtensions.Windows;

namespace HoldPlugin.Handlers;

public class HoldPointAddedHandler(
    HoldRepository holdRepository,
    HoldSlotRepository holdSlotRepository,
    HoldService holdService,
    HoldWindows holdWindows,
    WindowManager windowManager,
    WorkQueue workQueue,
    IErrorWindow errorWindow)
    : IRequestHandler<HoldPointAddedCommand>
{
    public Task Handle(HoldPointAddedCommand request, CancellationToken cancellationToken)
    {
        workQueue.Enqueue(async _ =>
        {
            try
            {
                holdSlotRepository.TryAllocateSlot(request.Index, request.PointName);

                holdService.RefreshHolds();

                // Check if there are any aircraft that should still be in OTHER
                var allocatedNames = HoldWindows.GetAllocatedHoldPointNames(holdSlotRepository.GetSlots());
                var otherHolds = holdRepository.GetHolds()
                    .Where(h => !allocatedNames.Contains(h.HoldPoint) && h.State != HoldItemState.Unconcerned)
                    .ToArray();

                // Close OTHER window only if no aircraft should be in it
                if (!otherHolds.Any())
                {
                    windowManager.Close(WindowKeys.HoldOther);
                }

                holdWindows.EnsureHoldWindowsAreOpen();
            }
            catch (Exception ex)
            {
                errorWindow.Show(ex.Message);
            }
        });

        return Task.CompletedTask;
    }
}
