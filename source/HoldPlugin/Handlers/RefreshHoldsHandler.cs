using CommunityToolkit.Mvvm.Messaging;
using HoldPlugin.Contracts;
using MediatR;
using VatSysExtensions.Core;
using VatSysExtensions.Core.BackgroundWork;
using VatSysExtensions.Windows;

namespace HoldPlugin.Handlers;

/// <summary>
///     Open the hold lists that have holds, and tell the open hold lists to show the holds again.
/// </summary>
public class RefreshHoldsHandler(HoldWindows holdWindows, WorkQueue workQueue, IErrorWindow errorWindow)
    : INotificationHandler<RefreshHoldsCommand>
{
    public Task Handle(RefreshHoldsCommand notification, CancellationToken cancellationToken)
    {
        try
        {
            // The hold list view models are not MediatR handlers.
            WeakReferenceMessenger.Default.Send(notification);
        }
        catch (Exception ex)
        {
            errorWindow.Show(ex.Message);
        }

        workQueue.Enqueue(async _ =>
        {
            try
            {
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
