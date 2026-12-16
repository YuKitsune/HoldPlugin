using HoldPlugin.Contracts;
using MediatR;
using vatsys;
using VatSysExtensions.Core;
using VatSysExtensions.Core.BackgroundWork;
using VatSysExtensions.Windows;

namespace HoldPlugin.Handlers;

public class CancelHoldHandler(
    HoldRepository holdRepository,
    HoldService holdService,
    WorkQueue workQueue,
    IErrorWindow errorWindow)
    : IRequestHandler<CancelHoldCommand>
{
    public Task Handle(CancelHoldCommand request, CancellationToken cancellationToken)
    {
        workQueue.Enqueue(async _ =>
        {
            try
            {
                var hold = holdRepository.Find(request.Callsign);
                if (hold == null)
                    return;

                var fdr = FDP2.GetFDRs.FirstOrDefault(f => f.Callsign == hold.Callsign);
                holdService.CancelHold(fdr, hold);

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
