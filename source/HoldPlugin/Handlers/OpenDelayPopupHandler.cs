using HoldPlugin.Contracts;
using HoldPlugin.Controls;
using HoldPlugin.ViewModels;
using MediatR;
using VatSysExtensions.Core;
using VatSysExtensions.Windows;

namespace HoldPlugin.Handlers;

public class OpenDelayPopupHandler(WindowManager windowManager, IMediator mediator, IErrorWindow errorWindow)
    : IRequestHandler<OpenDelayPopupCommand>
{
    public Task Handle(OpenDelayPopupCommand request, CancellationToken cancellationToken)
    {
        windowManager.ShowPopup(windowHandle =>
        {
            var viewModel = new DelayPopupViewModel(request.Callsign, request.WaypointName, request.Delay, windowHandle, mediator, errorWindow);
            return new DelayPopup(viewModel, windowHandle);
        });

        return Task.CompletedTask;
    }
}
