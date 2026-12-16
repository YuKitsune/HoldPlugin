using HoldPlugin.Contracts;
using MediatR;
using vatsys;
using VatSysExtensions.Core;
using VatSysExtensions.Core.BackgroundWork;
using VatSysExtensions.Windows;

namespace HoldPlugin.Handlers;

public class ChangeGlobalOpsHandler(WorkQueue workQueue, IErrorWindow errorWindow) : IRequestHandler<ChangeGlobalOpsCommand>
{
    public Task Handle(ChangeGlobalOpsCommand request, CancellationToken cancellationToken)
    {
        workQueue.Enqueue(async _ =>
        {
            try
            {
                var fdr = FDP2.GetFDRs.FirstOrDefault(f => f.Callsign == request.Callsign);
                if (fdr is null)
                    return;

                FDP2.SetGlobalOps(fdr, request.GlobalOps);
            }
            catch (Exception ex)
            {
                errorWindow.Show(ex.Message);
            }
        });

        return Task.CompletedTask;
    }
}
