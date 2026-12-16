using HoldPlugin.Contracts;
using MediatR;
using VatSysExtensions.Core;
using VatSysExtensions.MediatR;

namespace HoldPlugin.Handlers;

// The messenger receives the messages on a background thread. HoldWindows opens the window on the GUI thread.
[PluginMessageHandler(HoldMessages.ToggleSetupWindow)]
public class ToggleSetupWindowHandler(HoldWindows holdWindows, IErrorWindow errorWindow)
    : INotificationHandler<ToggleSetupWindowNotification>
{
    public Task Handle(ToggleSetupWindowNotification notification, CancellationToken cancellationToken)
    {
        try
        {
            holdWindows.ToggleHoldSetup();
        }
        catch (Exception ex)
        {
            errorWindow.Show(ex.Message);
        }

        return Task.CompletedTask;
    }
}
