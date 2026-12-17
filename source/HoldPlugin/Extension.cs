using System.Windows.Forms;
using HoldPlugin.Contracts;
using HoldPlugin.Patches;
using MediatR;
using Microsoft.Extensions.DependencyInjection;
using vatsys;
using vatsys.Plugin;
using VatSysExtensions.Core;
using VatSysExtensions.Core.BackgroundWork;
using VatSysExtensions.Hosting;
using VatSysExtensions.MediatR;
using VatSysExtensions.Messaging;
using VatSysExtensions.Windows;

namespace HoldPlugin;

// TODO: Add DLE detection, and Delay menu
// TODO: Smaller label when in the hold
// TODO: Clean up

/// <summary>
/// The vatSys extension. The vatSys Extension Host starts and stops it while vatSys runs. The plugin build runs it as
/// a normal vatSys plugin (see <c>Plugin</c>).
/// </summary>
public class Extension : IExtension
{
#if DEBUG
    public const string Name = "Hold Plugin - Debug";
#else
    public const string Name = "Hold Plugin";
#endif

    /// <summary>
    /// The name that other plugins use to send messages to this extension. Keep it the same as the ID in extension.json.
    /// </summary>
    public const string MailboxName = "dev.eoinmotherway.hold";

    // The actions that undo the start, in the opposite sequence of the start
    readonly Stack<Action> _stopActions = new();

    IMediator _mediator = null!;
    HoldWindows _holdWindows = null!;

    // The service collection already contains the logging services and ExtensionContext
    public void ConfigureExtension(IServiceCollection services, ExtensionContext context)
    {
        services
            .AddErrorWindow(Name)
            .AddWindowManager()
            .AddWorkQueue()
            .AddPluginMessenger(MailboxName)
            .AddMediatR(c => c.RegisterServicesFromAssemblyContaining<Extension>())
            .AddSingleton<HoldRepository>()
            .AddSingleton<HoldSlotRepository>()
            .AddSingleton<KeySettings>()
            .AddSingleton<HoldService>()
            .AddSingleton<HoldWindows>()
            .AddSingleton<FdrSubscriptions>();
    }

    public Task StartAsync(IServiceProvider serviceProvider, CancellationToken cancellationToken)
    {
        _mediator = serviceProvider.GetRequiredService<IMediator>();
        _holdWindows = serviceProvider.GetRequiredService<HoldWindows>();

        _stopActions.Push(serviceProvider.GetRequiredService<WindowManager>().CloseAll);
        _stopActions.Push(serviceProvider.GetRequiredService<FdrSubscriptions>().Dispose);

        var errorWindow = serviceProvider.GetRequiredService<IErrorWindow>();
        HoldKeyPatches.Initialize(serviceProvider.GetRequiredService<KeySettings>(), errorWindow, _mediator);
        var harmony = HoldPatches.Apply(Name, serviceProvider.GetRequiredService<HoldRepository>(), errorWindow, _mediator);
        _stopActions.Push(() => harmony.UnpatchAll(harmony.Id));

        MMI.SelectedTrackChanged += OnSelectedTrackChanged;
        _stopActions.Push(() => MMI.SelectedTrackChanged -= OnSelectedTrackChanged);

        FDP2.FDRsChanged += OnFDRsChanged;
        _stopActions.Push(() => FDP2.FDRsChanged -= OnFDRsChanged);

        // FDR updates are not used. FDRPropertyChangedHandler detects the holds, because it responds immediately.
        serviceProvider.GetRequiredService<IVatSysEvents>().SubscribeToRadarTrackUpdates(OnRadarTrackUpdate);

        AddMenuItem();

        // Continue the holds and the delays that are already in the remarks (for example, after a reload)
        _ = _mediator.Publish(new ResumeHoldsNotification());

        // Connect the handlers that have the PluginMessageHandler attribute to the messages from other plugins.
        // Add all the handlers before you start the messenger.
        var messenger = serviceProvider.GetRequiredService<IPluginMessenger>();
        var handlers = messenger.SubscribeHandlers(typeof(Extension).Assembly, _mediator, new JsonMessageSerializer());
        _stopActions.Push(handlers.Dispose);
        messenger.Start();

        return Task.CompletedTask;
    }

    // Undo all that StartAsync did. After the stop, the extension host disposes the services. Thus, the messenger
    // closes its mailbox, and the work queue stops. The extension host removes the radar track callback.
    public Task StopAsync(IServiceProvider serviceProvider, CancellationToken cancellationToken)
    {
        while (_stopActions.Count > 0)
            _stopActions.Pop()();

        return Task.CompletedTask;
    }

    void AddMenuItem()
    {
        var item = new ToolStripMenuItem("Hold Setup");
        item.Click += (_, _) => _holdWindows.OpenHoldSetup();

        MMI.AddCustomMenuItem(new CustomToolStripMenuItem(
            CustomToolStripMenuItemWindowType.Main,
            CustomToolStripMenuItemCategory.Tools,
            item));

        // vatSys has no method that removes a custom menu item
        _stopActions.Push(() => item.Owner?.Items.Remove(item));
    }

    void OnSelectedTrackChanged(object? sender, EventArgs e) =>
        _ = _mediator.Publish(new SelectedTrackChangedNotification());

    void OnFDRsChanged(object? sender, EventArgs e) =>
        _ = _mediator.Publish(new FDRsChangedNotification());

    void OnRadarTrackUpdate(RDP.RadarTrack radarTrack) =>
        _ = _mediator.Publish(new RadarTrackUpdatedNotification(radarTrack));
}
