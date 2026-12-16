using HoldPlugin.Contracts;
using MediatR;
using VatSysExtensions.Core;
using VatSysExtensions.MediatR;

namespace HoldPlugin.Handlers;

// Other plugins send this message. CancelHoldHandler terminates the hold on the work queue.
[PluginMessageHandler(HoldMessages.TerminateHold)]
public class TerminateHoldMessageHandler(IMediator mediator, IErrorWindow errorWindow)
    : INotificationHandler<TerminateHoldNotification>
{
    public async Task Handle(TerminateHoldNotification notification, CancellationToken cancellationToken)
    {
        try
        {
            await mediator.Send(new CancelHoldCommand(notification.Callsign), cancellationToken);
        }
        catch (Exception ex)
        {
            errorWindow.Show(ex.Message);
        }
    }
}
