using System;
using System.Diagnostics;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;

namespace ZeroCue.DataProbe.Services
{
    // Settings stored in the controller (lighting, motors, auto-off, firmware response), what it
    // reports about itself, and the background work that belongs to one connected session.
    public partial class ScufDeviceService
    {
        /// <summary>Idle minutes offered before the controller turns itself off; zero means never.</summary>
        public static readonly int[] AutoOffMinuteOptions = { 0, 5, 10, 15, 30, 60 };

        private const int WirelessModeCheckSeconds = 45;
        private const int TelemetryIntervalSeconds = 60;
        private const int WiredEffectIntervalMs = 50;

        // Every frame is a radio round trip that shares the link with the controller input.
        private const int WirelessEffectIntervalMs = 200;

        private CancellationTokenSource? _controllerSessionCts;
        private Task _controllerSessionTask = Task.CompletedTask;
        private LightingEffectRunner? _lightingRunner;
        private ControllerTelemetryMonitor? _telemetryMonitor;
        private readonly StickMouseMotion _leftStickMouse = new();
        private readonly StickMouseMotion _rightStickMouse = new();

        private ControllerTelemetry _telemetry = ControllerTelemetry.Empty;

        /// <summary>Battery and firmware of the connected controller; empty while disconnected.</summary>
        public ControllerTelemetry Telemetry
        {
            get => _telemetry;
            private set => SetProperty(ref _telemetry, value);
        }

        private byte _rightRumbleIntensity = 100;

        /// <summary>Strength of the right motor in percent; <see cref="RumbleIntensity"/> is the left one.</summary>
        public byte RightRumbleIntensity
        {
            get => _rightRumbleIntensity;
            set => SetProperty(ref _rightRumbleIntensity, Math.Clamp(value, (byte)0, (byte)100));
        }

        private string _lightingEffect = LightingEffects.Static;
        public string LightingEffect
        {
            get => _lightingEffect;
            set
            {
                SetProperty(ref _lightingEffect, LightingEffects.Normalize(value));
                _lightingRunner?.Notify();
            }
        }

        private int _lightingSpeed = LightingEffects.DefaultSpeed;
        public int LightingSpeed
        {
            get => _lightingSpeed;
            set => SetProperty(ref _lightingSpeed, Math.Clamp(value, LightingEffects.MinSpeed, LightingEffects.MaxSpeed));
        }

        private StickOutputSettings _leftStickOutput = StickOutputSettings.Default;
        private StickOutputSettings _rightStickOutput = StickOutputSettings.Default;

        public StickOutputSettings GetStickOutput(ControlSide side) =>
            side == ControlSide.Left ? _leftStickOutput : _rightStickOutput;

        public void SetStickOutput(ControlSide side, StickOutputSettings settings)
        {
            // The input thread reads these references; the records themselves never change.
            if (side == ControlSide.Left)
            {
                Volatile.Write(ref _leftStickOutput, settings);
            }
            else
            {
                Volatile.Write(ref _rightStickOutput, settings);
            }
        }

        private int _autoOffMinutes;

        /// <summary>Machine-wide setting, not part of a profile: switching profiles must not change it.</summary>
        public int AutoOffMinutes
        {
            get => _autoOffMinutes;
            set
            {
                var normalized = NormalizeAutoOffMinutes(value);
                if (_autoOffMinutes != normalized)
                {
                    SetProperty(ref _autoOffMinutes, normalized);
                    SaveAppSettings();
                }
            }
        }

        internal static int NormalizeAutoOffMinutes(int minutes) =>
            AutoOffMinuteOptions.Contains(minutes) ? minutes : 0;

        public Task ApplyAutoOffAsync(CancellationToken ct) =>
            _modeController?.SetSleepTimeoutAsync(AutoOffMinutes, ct) ?? Task.CompletedTask;

        public Task SetStaticRgbAsync(byte r, byte g, byte b, CancellationToken ct)
        {
            // While an effect runs, its next frame already picks up the new colour.
            var modeController = _modeController;
            if (modeController == null || LightingEffect != LightingEffects.Static)
            {
                return Task.CompletedTask;
            }

            double factor = RgbBrightness / 1000.0;
            return modeController.SetStaticRgbAsync((byte)(r * factor), (byte)(g * factor), (byte)(b * factor), ct);
        }

        public async Task SetBrightnessAsync(ushort value, CancellationToken ct)
        {
            var modeController = _modeController;
            if (modeController == null) return;

            // The hardware brightness stays at maximum; the colour itself is scaled.
            await modeController.SetBrightnessAsync(1000, ct);
            if (LightingEffect != LightingEffects.Static)
            {
                return;
            }

            double factor = value / 1000.0;
            await modeController.SetStaticRgbAsync((byte)(RgbRed * factor), (byte)(RgbGreen * factor), (byte)(RgbBlue * factor), ct);
        }

        public Task SetEcoModeAsync(bool enabled, CancellationToken ct) =>
            _modeController?.SetEcoModeAsync(enabled, ct) ?? Task.CompletedTask;

        public Task SetRumbleIntensityAsync(byte left, byte right, CancellationToken ct) =>
            _modeController?.SetRumbleIntensityAsync(left, right, ct) ?? Task.CompletedTask;

        public async Task ResetLightsAsync(CancellationToken ct)
        {
            if (_modeController == null) return;
            await _modeController.SetStaticRgbAsync(255, 255, 255, ct);
            await _modeController.SetBrightnessAsync(1000, ct);
        }

        private LightingSettings GetLightingSettings() =>
            new(LightingEffect, RgbRed, RgbGreen, RgbBlue, RgbBrightness / 1000.0, LightingSpeed);

        /// <summary>Starts the background work of a connected controller; it ends with the session token.</summary>
        private void StartControllerSession(CancellationToken sessionToken)
        {
            StopControllerSession();
            var modeController = _modeController;
            if (modeController == null)
            {
                return;
            }

            var wireless = ConnectionKind == ScufConnectionKind.Wireless;
            var cts = CancellationTokenSource.CreateLinkedTokenSource(sessionToken);
            var ct = cts.Token;
            var lighting = new LightingEffectRunner(
                GetLightingSettings,
                modeController.WriteLedFrameAsync,
                LogInput,
                TimeSpan.FromMilliseconds(wireless ? WirelessEffectIntervalMs : WiredEffectIntervalMs));
            var telemetry = new ControllerTelemetryMonitor(
                modeController.ReadPropertyAsync,
                state =>
                {
                    if (!ct.IsCancellationRequested)
                    {
                        Telemetry = state;
                    }
                },
                LogInput,
                TimeSpan.FromSeconds(TelemetryIntervalSeconds));
            _lightingRunner = lighting;
            _telemetryMonitor = telemetry;
            _controllerSessionCts = cts;
            _controllerSessionTask = Task.Run(
                () => RunControllerSessionAsync(modeController, lighting, telemetry, wireless, ct),
                CancellationToken.None);
        }

        private async Task RunControllerSessionAsync(
            DeviceModeController modeController,
            LightingEffectRunner lighting,
            ControllerTelemetryMonitor telemetry,
            bool wireless,
            CancellationToken ct)
        {
            try
            {
                await Task.Delay(250, ct).ConfigureAwait(false);
                await ApplyControllerSettingsAsync(modeController, ct).ConfigureAwait(false);
                await Task.WhenAll(
                    lighting.RunAsync(ct),
                    telemetry.RunAsync(ct),
                    wireless ? WatchSoftwareModeAsync(modeController, ct) : Task.CompletedTask).ConfigureAwait(false);
            }
            catch (OperationCanceledException)
            {
                // Normal end of the session.
            }
            catch (Exception ex)
            {
                LogInput($"[DEVICE] WARN controller session work stopped: {ex.Message}");
            }
        }

        /// <summary>Writes every stored setting. One rejected command must not keep the others from applying.</summary>
        private async Task ApplyControllerSettingsAsync(DeviceModeController modeController, CancellationToken ct)
        {
            await ApplySettingAsync("g5-mask", () => modeController.SuppressG5HardwareEcoToggleAsync(ct), ct).ConfigureAwait(false);
            await ApplySettingAsync("analog", () => modeController.ApplyAnalogConfigurationAsync(AnalogConfiguration.Neutral, ct), ct).ConfigureAwait(false);
            await ApplySettingAsync("eco", () => modeController.SetEcoModeAsync(EcoMode, ct), ct).ConfigureAwait(false);
            await ApplySettingAsync("lighting", () => SetBrightnessAsync(RgbBrightness, ct), ct).ConfigureAwait(false);
            await ApplySettingAsync("rumble", () => modeController.SetRumbleIntensityAsync(RumbleIntensity, RightRumbleIntensity, ct), ct).ConfigureAwait(false);
            await ApplySettingAsync("auto-off", () => modeController.SetSleepTimeoutAsync(AutoOffMinutes, ct), ct).ConfigureAwait(false);
        }

        private async Task ApplySettingAsync(string name, Func<Task> apply, CancellationToken ct)
        {
            try
            {
                await apply().ConfigureAwait(false);
            }
            catch (Exception ex) when (!ct.IsCancellationRequested)
            {
                LogInput($"[DEVICE] WARN could not apply setting={name}: {ex.Message}");
            }

            await Task.Delay(50, ct).ConfigureAwait(false);
        }

        /// <summary>
        /// Checks that the controller is still in software mode and writes the settings again only if
        /// it left it. This used to rewrite colour, curves and masks every time without looking.
        /// </summary>
        private async Task WatchSoftwareModeAsync(DeviceModeController modeController, CancellationToken ct)
        {
            while (true)
            {
                await Task.Delay(TimeSpan.FromSeconds(WirelessModeCheckSeconds), ct).ConfigureAwait(false);
                try
                {
                    var mode = await modeController.ReadPropertyAsync(ScufProperty.OperatingMode, ct).ConfigureAwait(false);
                    if (mode == null || mode[0] == ScufCommands.SoftwareMode)
                    {
                        continue;
                    }

                    LogInput($"[DEVICE] Controller left software mode (mode=0x{mode[0]:X2}); applying the settings again.");
                    await modeController.SelectSoftwareModeAsync(ct).ConfigureAwait(false);
                    await ApplyControllerSettingsAsync(modeController, ct).ConfigureAwait(false);
                }
                catch (Exception ex) when (!ct.IsCancellationRequested)
                {
                    LogInput($"[DEVICE] WARN software mode check failed: {ex.Message}");
                }
            }
        }

        /// <summary>Ends the session work and waits for its last command before the transport is closed.</summary>
        private void StopControllerSession()
        {
            var cts = Interlocked.Exchange(ref _controllerSessionCts, null);
            if (cts == null)
            {
                return;
            }

            _lightingRunner = null;
            _telemetryMonitor = null;
            cts.Cancel();
            try
            {
                // The work runs on the thread pool without a captured context, so this cannot deadlock.
                if (!_controllerSessionTask.Wait(2000))
                {
                    LogInput("[DEVICE] WARN controller session work did not stop in time.");
                }
            }
            catch (AggregateException)
            {
                // The session task logs its own failures.
            }

            _controllerSessionTask = Task.CompletedTask;
            cts.Dispose();
            Telemetry = ControllerTelemetry.Empty;
        }

        /// <summary>Handles battery and radio link events; returns false for any other frame.</summary>
        private bool ObserveControllerEvent(byte[] frame, int length)
        {
            if (!ScufReports.TryReadPropertyEvent(frame.AsSpan(0, length), out var property, out var value))
            {
                return false;
            }

            if (property == ScufProperty.RadioLink)
            {
                LogInput($"[WIRELESS] Radio link event state=0x{value[0]:X2}.");
            }
            else
            {
                _telemetryMonitor?.Observe(property, value);
            }

            return true;
        }

        /// <summary>Moves the pointer with the sticks set to mouse mode and centres them on the virtual pad.</summary>
        private void RouteSticksToMouse(ref (short X, short Y) left, ref (short X, short Y) right)
        {
            var leftSettings = Volatile.Read(ref _leftStickOutput);
            var rightSettings = Volatile.Read(ref _rightStickOutput);
            if (!leftSettings.IsMouse && !rightSettings.IsMouse)
            {
                return;
            }

            var timestamp = Stopwatch.GetTimestamp();
            int dx = 0;
            int dy = 0;
            if (leftSettings.IsMouse)
            {
                Accumulate(_leftStickMouse, leftSettings, ref left);
            }

            if (rightSettings.IsMouse)
            {
                Accumulate(_rightStickMouse, rightSettings, ref right);
            }

            if (dx != 0 || dy != 0)
            {
                KeyboardSimulator.MoveMouse(dx, dy);
            }

            void Accumulate(StickMouseMotion motion, StickOutputSettings settings, ref (short X, short Y) stick)
            {
                var step = motion.Advance(stick.X / 32767.0, stick.Y / 32767.0, settings, timestamp);
                dx += step.Dx;
                dy += step.Dy;
                stick = (0, 0);
            }
        }
    }
}
