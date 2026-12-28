using HoldPlugin.Contracts;
using MediatR;
using vatsys;
using VatSysExtensions.Core.BackgroundWork;
using VatSysExtensions.MediatR;

namespace HoldPlugin.Handlers;

// Other plugins send this request. The hold waypoint comes from the flight plan route, thus read it on the work queue.
[PluginMessageHandler(HoldMessages.GetHold)]
public class GetHoldHandler(HoldRepository holdRepository, WorkQueue workQueue)
    : IRequestHandler<GetHoldRequest, GetHoldResponse>
{
    static readonly GetHoldResponse NoHold = new(null, null);

    public async Task<GetHoldResponse> Handle(GetHoldRequest request, CancellationToken cancellationToken)
    {
        var result = new TaskCompletionSource<GetHoldResponse>(TaskCreationOptions.RunContinuationsAsynchronously);
        using var registration = cancellationToken.Register(() => result.TrySetCanceled());

        workQueue.Enqueue(_ =>
        {
            try
            {
                result.TrySetResult(GetHold(request.Callsign));
            }
            catch (Exception ex)
            {
                result.TrySetException(ex);
            }

            return Task.CompletedTask;
        });

        return await result.Task;
    }

    GetHoldResponse GetHold(string callsign)
    {
        var hold = holdRepository.GetHolds()
            .FirstOrDefault(h => string.Equals(h.Callsign, callsign, StringComparison.OrdinalIgnoreCase));
        if (hold is null)
            return NoHold;

        // The hold point is the intersection name. Reply with the name in the flight plan route, the same name that
        // InitiateHold takes.
        var fdr = FDP2.GetFDRs.FirstOrDefault(f => f.Callsign == hold.Callsign);
        var waypointName = fdr?.FindHoldWaypoint(hold.HoldPoint)?.GetFlightPlanName() ?? hold.HoldPoint;

        return new GetHoldResponse(waypointName, DateTime.SpecifyKind(hold.HoldExitTime, DateTimeKind.Utc));
    }
}
