using System;
using System.Collections.Generic;
using System.ComponentModel;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using System.Windows.Input;
using Avalonia.Threading;
using Material.Icons;
using ZeroCue.DataProbe.Services;

namespace ZeroCue.DataProbe.ViewModels
{
    /// <summary>One entry of a localized picker.</summary>
    public sealed class ChoiceOption<T> : ViewModelBase
    {
        private readonly Func<T, string> _getText;

        public ChoiceOption(T value, Func<T, string> getText)
        {
            Value = value;
            _getText = getText;
        }

        public T Value { get; }
        public string Text => _getText(Value);

        internal void Refresh() => OnPropertyChanged(nameof(Text));

        public override string ToString() => Text;
    }

    /// <summary>
    /// Settings stored in the controller (lighting effect, motors, auto-off) and what it reports
    /// about itself (battery, firmware).
    /// </summary>
    public sealed class ControllerDeviceViewModel : ViewModelBase
    {
        private static readonly TimeSpan ApplyDelay = TimeSpan.FromMilliseconds(200);
        private readonly ScufDeviceService _service;
        private readonly Action _saveProfile;
        private readonly DispatcherTimer _applyTimer;
        private bool _rumbleChanged;

        public ControllerDeviceViewModel(ScufDeviceService service, CurvePageViewModel sticks, Action saveProfile)
        {
            _service = service;
            _saveProfile = saveProfile;
            _applyTimer = new DispatcherTimer { Interval = ApplyDelay };
            _applyTimer.Tick += (_, _) => ApplyPendingChanges();
            StickOutput = new StickOutputViewModel(service, sticks, RequestApply);
            Effects = LightingEffects.All.Select(effect => new ChoiceOption<string>(effect, GetEffectName)).ToList();
            AutoOffOptions = ScufDeviceService.AutoOffMinuteOptions
                .Select(minutes => new ChoiceOption<int>(minutes, GetAutoOffText))
                .ToList();
            TestRumbleCommand = new RelayCommand(() => _service.TestRumble(ToMotor(LeftRumble), ToMotor(RightRumble)));
            _service.PropertyChanged += OnServicePropertyChanged;
        }

        public ICommand TestRumbleCommand { get; }
        public StickOutputViewModel StickOutput { get; }

        // Battery and firmware
        public bool HasBattery => _service.Telemetry.BatteryPercent.HasValue;
        public string BatteryText => _service.Telemetry.BatteryPercent is { } percent
            ? _service.Telemetry.ChargeState switch
            {
                BatteryChargeState.Charging => $"{percent}% · {LocalizationService.Get("BatteryCharging")}",
                BatteryChargeState.Full => $"{percent}% · {LocalizationService.Get("BatteryFull")}",
                _ => $"{percent}%"
            }
            : LocalizationService.Get("ValueUnknown");

        public MaterialIconKind BatteryIcon => (_service.Telemetry.ChargeState, _service.Telemetry.BatteryPercent ?? 0) switch
        {
            (BatteryChargeState.Charging, _) => MaterialIconKind.BatteryCharging,
            (_, > 70) => MaterialIconKind.BatteryHigh,
            (_, > 35) => MaterialIconKind.BatteryMedium,
            (_, > 15) => MaterialIconKind.BatteryLow,
            _ => MaterialIconKind.BatteryAlert
        };

        public string FirmwareText => _service.Telemetry.FirmwareVersion ?? LocalizationService.Get("ValueUnknown");

        // Auto-off
        public IReadOnlyList<ChoiceOption<int>> AutoOffOptions { get; }

        public ChoiceOption<int> SelectedAutoOff
        {
            get => AutoOffOptions.First(option => option.Value == _service.AutoOffMinutes);
            set
            {
                if (value == null || value.Value == _service.AutoOffMinutes)
                {
                    return;
                }

                _service.AutoOffMinutes = value.Value;
                OnPropertyChanged();
                SendToController(_service.ApplyAutoOffAsync);
            }
        }

        // Vibration
        public byte LeftRumble
        {
            get => _service.RumbleIntensity;
            set
            {
                if (value != _service.RumbleIntensity)
                {
                    _service.RumbleIntensity = value;
                    OnRumbleChanged();
                }
            }
        }

        public byte RightRumble
        {
            get => _service.RightRumbleIntensity;
            set
            {
                if (value != _service.RightRumbleIntensity)
                {
                    _service.RightRumbleIntensity = value;
                    OnRumbleChanged();
                }
            }
        }

        // Lighting effect
        public IReadOnlyList<ChoiceOption<string>> Effects { get; }

        public ChoiceOption<string> SelectedEffect
        {
            get => Effects.First(option => option.Value == _service.LightingEffect);
            set
            {
                if (value == null || value.Value == _service.LightingEffect)
                {
                    return;
                }

                _service.LightingEffect = value.Value;
                RaiseEffect();
                RequestApply();
            }
        }

        public bool IsEffectAnimated => _service.LightingEffect != LightingEffects.Static;

        public int EffectSpeed
        {
            get => _service.LightingSpeed;
            set
            {
                if (value != _service.LightingSpeed)
                {
                    _service.LightingSpeed = value;
                    OnPropertyChanged();
                    RequestApply();
                }
            }
        }

        /// <summary>Shows the settings of a newly loaded profile and sends the motor strengths.</summary>
        public void OnProfileLoaded()
        {
            if (!Dispatcher.UIThread.CheckAccess())
            {
                Dispatcher.UIThread.Post(OnProfileLoaded);
                return;
            }

            // A change still waiting belongs to the previous profile and must not be saved into this one.
            _applyTimer.Stop();
            _rumbleChanged = false;
            RaiseRumble();
            RaiseEffect();
            OnPropertyChanged(nameof(EffectSpeed));
            StickOutput.Refresh();
            SendRumble();
        }

        public void RefreshLocalizedText()
        {
            foreach (var option in Effects)
            {
                option.Refresh();
            }

            foreach (var option in AutoOffOptions)
            {
                option.Refresh();
            }

            StickOutput.RefreshLocalizedText();
            RaiseTelemetry();
        }

        private void RequestApply()
        {
            _applyTimer.Stop();
            _applyTimer.Start();
        }

        private void ApplyPendingChanges()
        {
            _applyTimer.Stop();
            if (_rumbleChanged)
            {
                _rumbleChanged = false;
                SendRumble();
            }

            _saveProfile();
        }

        private void SendRumble()
        {
            var left = LeftRumble;
            var right = RightRumble;
            SendToController(ct => _service.SetRumbleIntensityAsync(left, right, ct));
        }

        /// <summary>Runs a device command off the UI thread; the service ignores it while disconnected.</summary>
        private static void SendToController(Func<CancellationToken, Task> command)
        {
            _ = Task.Run(async () =>
            {
                try
                {
                    await command(CancellationToken.None);
                }
                catch (Exception ex)
                {
                    ZeroCueLog.Communication($"[DEVICE] WARN setting command failed: {ex.Message}");
                }
            });
        }

        private void OnRumbleChanged()
        {
            _rumbleChanged = true;
            RaiseRumble();
            RequestApply();
        }

        private void OnServicePropertyChanged(object? sender, PropertyChangedEventArgs e)
        {
            if (e.PropertyName == nameof(ScufDeviceService.Telemetry))
            {
                Dispatcher.UIThread.Post(RaiseTelemetry);
            }
        }

        private void RaiseTelemetry()
        {
            OnPropertyChanged(nameof(HasBattery));
            OnPropertyChanged(nameof(BatteryText));
            OnPropertyChanged(nameof(BatteryIcon));
            OnPropertyChanged(nameof(FirmwareText));
        }

        private void RaiseRumble()
        {
            OnPropertyChanged(nameof(LeftRumble));
            OnPropertyChanged(nameof(RightRumble));
        }

        private void RaiseEffect()
        {
            OnPropertyChanged(nameof(SelectedEffect));
            OnPropertyChanged(nameof(IsEffectAnimated));
        }

        private static byte ToMotor(byte percent) => (byte)Math.Round(percent / 100.0 * byte.MaxValue);

        private static string GetEffectName(string effect) => LocalizationService.Get($"LightingEffect{effect}");

        private static string GetAutoOffText(int minutes) => minutes == 0
            ? LocalizationService.Get("AutoOffNever")
            : string.Format(LocalizationService.Get("AutoOffMinutesFormat"), minutes);
    }

    /// <summary>What the stick being edited on the Sticks page drives: the virtual pad or the pointer.</summary>
    public sealed class StickOutputViewModel : ViewModelBase
    {
        private readonly ScufDeviceService _service;
        private readonly CurvePageViewModel _sticks;
        private readonly Action _requestSave;

        public StickOutputViewModel(ScufDeviceService service, CurvePageViewModel sticks, Action requestSave)
        {
            _service = service;
            _sticks = sticks;
            _requestSave = requestSave;
            Modes = new[] { StickOutputSettings.Gamepad, StickOutputSettings.Mouse }
                .Select(mode => new ChoiceOption<string>(mode, value => LocalizationService.Get($"StickMode{value}")))
                .ToList();
            _sticks.PropertyChanged += (_, e) =>
            {
                if (e.PropertyName == nameof(CurvePageViewModel.Selected))
                {
                    Refresh();
                }
            };
        }

        public IReadOnlyList<ChoiceOption<string>> Modes { get; }

        private StickOutputSettings Current => _service.GetStickOutput(_sticks.SelectedSide);

        public ChoiceOption<string> SelectedMode
        {
            get => Modes.First(option => option.Value == Current.Mode);
            set
            {
                if (value != null)
                {
                    Update(Current with { Mode = value.Value });
                }
            }
        }

        public bool IsMouse => Current.IsMouse;

        public int Sensitivity
        {
            get => Current.MouseSensitivity;
            set => Update(Current with { MouseSensitivity = value });
        }

        public bool InvertY
        {
            get => Current.InvertMouseY;
            set => Update(Current with { InvertMouseY = value });
        }

        internal void Refresh()
        {
            OnPropertyChanged(nameof(SelectedMode));
            OnPropertyChanged(nameof(IsMouse));
            OnPropertyChanged(nameof(Sensitivity));
            OnPropertyChanged(nameof(InvertY));
        }

        internal void RefreshLocalizedText()
        {
            foreach (var mode in Modes)
            {
                mode.Refresh();
            }
        }

        private void Update(StickOutputSettings settings)
        {
            if (settings == Current)
            {
                return;
            }

            _service.SetStickOutput(_sticks.SelectedSide, settings);
            Refresh();
            _requestSave();
        }
    }
}
