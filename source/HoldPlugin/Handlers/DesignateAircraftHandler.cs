using HoldPlugin.Contracts;
using MediatR;
using vatsys;
using VatSysExtensions.Core;

namespace HoldPlugin.Handlers;

public class DesignateAircraftHandler(IErrorWindow errorWindow) : IRequestHandler<DesignateAircraftCommand>
{
    public Task Handle(DesignateAircraftCommand request, CancellationToken cancellationToken)
    {
        try
        {
            var fdr = FDP2.GetFDRs.FirstOrDefault(f => f.Callsign == request.Callsign);
            if (fdr is null)
                return Task.CompletedTask;

            var track = MMI.FindTrack(fdr);
            if (track is null)
                return Task.CompletedTask;

            MMI.SelectOrDeselectTrack(track);
        }
        catch (Exception ex)
        {
            errorWindow.Show(ex.Message);
        }

        return Task.CompletedTask;
    }
}
