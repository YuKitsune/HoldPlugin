using HoldPlugin.Contracts;
using MediatR;
using vatsys;
using VatSysExtensions.Core;
using VatSysExtensions.Core.BackgroundWork;
using VatSysExtensions.Windows;

namespace HoldPlugin.Handlers;

public class SetHoldDelayHandler(HoldService holdService, WorkQueue workQueue, IErrorWindow errorWindow)
    : IRequestHandler<SetHoldDelayCommand>
{
    public Task Handle(SetHoldDelayCommand request, CancellationToken cancellationToken)
    {
        workQueue.Enqueue(async _ =>
        {
            try
            {
                var fdr = FDP2.GetFDRs.FirstOrDefault(f => f.Callsign == request.Callsign);
                if (fdr is null)
                    return;

                if (request.Delay == TimeSpan.Zero)
                {
                    holdService.RemoveDelay(fdr, request.WaypointName);
                }
                else
                {
                    holdService.SetDelay(fdr, request.WaypointName, request.Delay);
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
