using System.ComponentModel;
using HoldPlugin.Contracts;
using MediatR;
using vatsys;

namespace HoldPlugin;

/// <summary>
///     Publishes a <see cref="FDRPropertyChangedNotification"/> when a property of an FDR changes.
///     Call <see cref="SubscribeToAllFDRs"/> from the work queue.
/// </summary>
/// <remarks>
///     The extension disposes the subscriptions when it stops, on the UI thread. A work item can still call
///     <see cref="SubscribeToAllFDRs"/> after that, thus the methods use a lock.
/// </remarks>
public class FdrSubscriptions(IMediator mediator) : IDisposable
{
    readonly object _lock = new();
    readonly Dictionary<string, FDP2.FDR> _subscribedFDRs = new();
    bool _disposed;

    public FDP2.FDR[] SubscribeToAllFDRs()
    {
        lock (_lock)
        {
            if (_disposed)
                return [];

            UnsubscribeFromAllFDRs();

            // Subscribe to all current FDRs (snapshot to avoid enumeration issues)
            foreach (var fdr in FDP2.GetFDRs.ToArray())
            {
                _subscribedFDRs[fdr.Callsign] = fdr;
                fdr.PropertyChanged += OnFDRPropertyChanged;
            }

            return _subscribedFDRs.Values.ToArray();
        }
    }

    public void Dispose()
    {
        lock (_lock)
        {
            _disposed = true;
            UnsubscribeFromAllFDRs();
        }
    }

    void UnsubscribeFromAllFDRs()
    {
        // Snapshot to avoid enumeration issues
        foreach (var fdr in _subscribedFDRs.Values.ToArray())
        {
            fdr.PropertyChanged -= OnFDRPropertyChanged;
        }

        _subscribedFDRs.Clear();
    }

    void OnFDRPropertyChanged(object? sender, PropertyChangedEventArgs e)
    {
        if (sender is not FDP2.FDR fdr)
            return;

        _ = mediator.Publish(new FDRPropertyChangedNotification(fdr, e.PropertyName));
    }
}
