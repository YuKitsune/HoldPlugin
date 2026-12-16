using System.Windows.Forms;
using HoldPlugin.Contracts;
using MediatR;
using vatsys;
using VatSysExtensions.Core;
using VatSysExtensions.Core.BackgroundWork;
using VatSysExtensions.Windows;

namespace HoldPlugin.Handlers;

public class OpenHoldExitMenuHandler(
    HoldRepository holdRepository,
    HoldService holdService,
    WorkQueue workQueue,
    IErrorWindow errorWindow)
    : IRequestHandler<OpenHoldExitMenuCommand>
{
    public Task Handle(OpenHoldExitMenuCommand request, CancellationToken cancellationToken)
    {
        try
        {
            var holdItem = holdRepository.Find(request.Callsign);
            if (holdItem is null)
                return Task.CompletedTask;

            var fdr = FDP2.GetFDRs.FirstOrDefault(f => f.Callsign == request.Callsign);
            if (fdr is null || !fdr.HavePermission)
                return Task.CompletedTask;

            // TimeMenu window = new TimeMenu(holdItem.HoldExitTime, TimeSelected: false);
            var window = Activator.CreateInstance(
                Type.GetType("vatsys.TimeMenu, vatsys"),
                [
                    holdItem.HoldExitTime, // Selected time
                    false, // bool TimeSelected
                    true, // bool CancelButton
                    -90, // int TimeCountMin = -90
                    90, //int TimeCountMax = 90
                ]) as BaseForm;

            if (window is null)
                return Task.CompletedTask;

            try
            {

                window.Text = holdItem.Callsign;
                window.StartPosition = FormStartPosition.Manual;
                window.Location = Cursor.Position;
                MMI.EnsureWindowVisible((Form)window);
                window.ShowDialog();

                if (window.DialogResult == DialogResult.OK)
                {
                    var selectedTime = (DateTime)window.GetType().GetField("SelectedTime").GetValue(window);
                    if (selectedTime >= DateTime.UtcNow)
                    {
                        workQueue.Enqueue(async _ =>
                        {
                            var hold = holdRepository.Find(holdItem.Callsign);
                            var holdSegment = hold is not null ? fdr.FindHoldWaypoint(hold.HoldPoint) : null;
                            if (holdSegment is null)
                                return;

                            holdService.SetHold(fdr, holdSegment.GetFlightPlanName(), selectedTime);
                        });
                    }
                }
            }
            finally
            {
                window.Dispose();
            }
        }
        catch (Exception ex)
        {
            errorWindow.Show(ex.Message);
        }

        return Task.CompletedTask;
    }
}
