using System;
using System.Threading;
using System.Threading.Tasks;

namespace ZeroCue.DataProbe.Services
{
    /// <summary>What the controller reported about itself; null or Unknown until it answers.</summary>
    public sealed record ControllerTelemetry(int? BatteryPercent, BatteryChargeState ChargeState, string? FirmwareVersion)
    {
        public static ControllerTelemetry Empty { get; } = new(null, BatteryChargeState.Unknown, null);
    }

    /// <summary>Polls battery and firmware during one controller session and merges unsolicited events.</summary>
    public sealed class ControllerTelemetryMonitor
    {
        private readonly Func<ScufProperty, CancellationToken, Task<byte[]?>> _readProperty;
        private readonly Action<ControllerTelemetry> _publish;
        private readonly Action<string> _logger;
        private readonly TimeSpan _interval;
        private readonly object _gate = new();
        private ControllerTelemetry _current = ControllerTelemetry.Empty;
        private bool _failureLogged;

        public ControllerTelemetryMonitor(
            Func<ScufProperty, CancellationToken, Task<byte[]?>> readProperty,
            Action<ControllerTelemetry> publish,
            Action<string> logger,
            TimeSpan interval)
        {
            _readProperty = readProperty;
            _publish = publish;
            _logger = logger;
            _interval = interval;
        }

        public async Task RunAsync(CancellationToken ct)
        {
            while (!ct.IsCancellationRequested)
            {
                try
                {
                    await PollAsync(ct).ConfigureAwait(false);
                    _failureLogged = false;
                }
                catch (OperationCanceledException) when (ct.IsCancellationRequested)
                {
                    throw;
                }
                catch (Exception ex)
                {
                    // Losing a reading is harmless; the heartbeat decides whether the session is lost.
                    if (!_failureLogged)
                    {
                        _failureLogged = true;
                        _logger($"[BATTERY] WARN telemetry read failed: {ex.Message}");
                    }
                }

                await Task.Delay(_interval, ct).ConfigureAwait(false);
            }
        }

        internal async Task PollAsync(CancellationToken ct)
        {
            if (_current.FirmwareVersion == null)
            {
                var firmware = ScufReports.DecodeFirmwareVersion(await _readProperty(ScufProperty.FirmwareVersion, ct).ConfigureAwait(false));
                Update(state => state with { FirmwareVersion = firmware ?? state.FirmwareVersion });
            }

            var level = ScufReports.DecodeBatteryLevel(await _readProperty(ScufProperty.BatteryLevel, ct).ConfigureAwait(false));
            var charge = ScufReports.DecodeChargeState(await _readProperty(ScufProperty.BatteryCharge, ct).ConfigureAwait(false));
            Update(state => state with
            {
                BatteryPercent = level ?? state.BatteryPercent,
                ChargeState = charge == BatteryChargeState.Unknown ? state.ChargeState : charge
            });
        }

        /// <summary>Applies a property-change event; returns false when it is not a battery event.</summary>
        public bool Observe(ScufProperty property, ReadOnlySpan<byte> value)
        {
            switch (property)
            {
                case ScufProperty.BatteryLevel:
                    if (ScufReports.DecodeBatteryLevel(value) is { } level)
                    {
                        Update(state => state with { BatteryPercent = level });
                    }

                    return true;
                case ScufProperty.BatteryCharge:
                    var charge = ScufReports.DecodeChargeState(value);
                    if (charge != BatteryChargeState.Unknown)
                    {
                        Update(state => state with { ChargeState = charge });
                    }

                    return true;
                default:
                    return false;
            }
        }

        private void Update(Func<ControllerTelemetry, ControllerTelemetry> change)
        {
            ControllerTelemetry updated;
            lock (_gate)
            {
                updated = change(_current);
                if (updated == _current)
                {
                    return;
                }

                _current = updated;
            }

            _logger($"[BATTERY] level={updated.BatteryPercent?.ToString() ?? "unknown"}% charge={updated.ChargeState} firmware={updated.FirmwareVersion ?? "unknown"}");
            _publish(updated);
        }
    }
}
