using System;
using System.Collections.Generic;
using System.ComponentModel;
using System.Linq;
using System.Windows.Input;
using Avalonia.Threading;
using ZeroCue.DataProbe.Services;

namespace ZeroCue.DataProbe.ViewModels
{
    /// <summary>
    /// The Triggers or the Sticks page: deadzones and a curve per side, which side is being
    /// edited, the presets and the live readings of both sides.
    /// </summary>
    public sealed class CurvePageViewModel : ViewModelBase
    {
        private static readonly TimeSpan SaveDelay = TimeSpan.FromMilliseconds(400);
        private readonly Action _save;
        private readonly DispatcherTimer _saveTimer;
        private ControlSide _selectedSide = ControlSide.Left;

        private CurvePageViewModel(CurveKind kind, CurveSettings left, CurveSettings right, IEnumerable<string> presets, Action save)
        {
            Kind = kind;
            _save = save;
            _saveTimer = new DispatcherTimer { Interval = SaveDelay };
            _saveTimer.Tick += (_, _) =>
            {
                _saveTimer.Stop();
                _save();
            };
            Left = new CurveSideViewModel(this, ControlSide.Left, left);
            Right = new CurveSideViewModel(this, ControlSide.Right, right);
            Presets = presets.Select(name => new CurvePresetOption(this, name)).ToList();

            SetPresetCommand = new RelayCommand<string>(SetPreset);
            SelectSideCommand = new RelayCommand<string>(side => SelectedSide = side == nameof(ControlSide.Right) ? ControlSide.Right : ControlSide.Left);
            CopyToOtherSideCommand = new RelayCommand(CopyToOtherSide);
            CommitEditCommand = new RelayCommand(() => _save());

            left.PropertyChanged += OnCurveChanged;
            right.PropertyChanged += OnCurveChanged;
        }

        public static CurvePageViewModel ForTriggers(ScufDeviceService service, Action save) =>
            new(CurveKind.Trigger, service.LeftTriggerCurve, service.RightTriggerCurve,
                new[] { "Lineal", "Exponencial", "Dinamica", "Agresiva", CurveSettings.Custom }, save);

        public static CurvePageViewModel ForSticks(ScufDeviceService service, Action save) =>
            new(CurveKind.Stick, service.LeftStickCurve, service.RightStickCurve,
                new[] { "Lineal", "Precisa", "Dinamica", "Agresiva", CurveSettings.Custom }, save);

        public CurveKind Kind { get; }
        public CurveSideViewModel Left { get; }
        public CurveSideViewModel Right { get; }
        public IReadOnlyList<CurvePresetOption> Presets { get; }

        public ICommand SetPresetCommand { get; }
        public ICommand SelectSideCommand { get; }
        public ICommand CopyToOtherSideCommand { get; }
        public ICommand CommitEditCommand { get; }

        public ControlSide SelectedSide
        {
            get => _selectedSide;
            set
            {
                if (SetProperty(ref _selectedSide, value))
                {
                    RefreshSelection();
                }
            }
        }

        public CurveSideViewModel Selected => _selectedSide == ControlSide.Left ? Left : Right;
        public CurveSideViewModel Other => _selectedSide == ControlSide.Left ? Right : Left;
        public bool IsLeftSelected => _selectedSide == ControlSide.Left;
        public bool IsRightSelected => _selectedSide == ControlSide.Right;
        public bool SidesMatch => Left.Curve.Preset == Right.Curve.Preset
            && Left.Curve.DeadzoneMin == Right.Curve.DeadzoneMin
            && Left.Curve.DeadzoneMax == Right.Curve.DeadzoneMax
            && (Left.Curve.Preset != CurveSettings.Custom
                || (Left.Curve.CustomX.SequenceEqual(Right.Curve.CustomX) && Left.Curve.CustomY.SequenceEqual(Right.Curve.CustomY)));

        public string CopyToOtherSideText => string.Format(LocalizationService.Get("CopyCurveToFormat"), Other.ShortName);

        public void SetPreset(string? preset)
        {
            if (string.IsNullOrWhiteSpace(preset) || Selected.Curve.Preset == preset)
            {
                return;
            }

            Selected.Curve.Preset = preset;
            _save();
        }

        /// <summary>Stores the profile once a slider has been still for a moment.</summary>
        internal void RequestSave()
        {
            _saveTimer.Stop();
            _saveTimer.Start();
        }

        private void CopyToOtherSide()
        {
            Other.Curve.CopyFrom(Selected.Curve);
            _save();
        }

        /// <summary>Live trigger readings, 0..1023, once per frame.</summary>
        public void UpdateTriggers(ushort left, ushort right)
        {
            Left.UpdateTrigger(left);
            Right.UpdateTrigger(right);
        }

        /// <summary>Live stick readings once per frame; the output comes from the device service.</summary>
        public void UpdateSticks((short X, short Y) leftInput, (short X, short Y) leftOutput, (short X, short Y) rightInput, (short X, short Y) rightOutput)
        {
            Left.UpdateStick(leftInput, leftOutput);
            Right.UpdateStick(rightInput, rightOutput);
        }

        public void RefreshLocalizedText()
        {
            Left.RefreshText();
            Right.RefreshText();
            foreach (var preset in Presets)
            {
                preset.Refresh();
            }

            OnPropertyChanged(nameof(CopyToOtherSideText));
        }

        private void OnCurveChanged(object? sender, PropertyChangedEventArgs e)
        {
            // Profile loads can come from a background thread.
            if (!Dispatcher.UIThread.CheckAccess())
            {
                Dispatcher.UIThread.Post(() => OnCurveChanged(sender, e));
                return;
            }

            var side = sender == Left.Curve ? Left : Right;
            side.RefreshText();
            side.RefreshDeadzone();
            side.RefreshOutput();
            foreach (var preset in Presets)
            {
                preset.Refresh();
            }

            OnPropertyChanged(nameof(SidesMatch));
        }

        private void RefreshSelection()
        {
            Left.RefreshSelection();
            Right.RefreshSelection();
            foreach (var preset in Presets)
            {
                preset.Refresh();
            }

            OnPropertyChanged(nameof(Selected));
            OnPropertyChanged(nameof(Other));
            OnPropertyChanged(nameof(IsLeftSelected));
            OnPropertyChanged(nameof(IsRightSelected));
            OnPropertyChanged(nameof(CopyToOtherSideText));
        }

        internal static string DisplayName(string preset) => preset switch
        {
            "Lineal" => LocalizationService.Get("LinearCurve"),
            "Exponencial" => LocalizationService.Get("ExponentialCurve"),
            "Dinamica" => LocalizationService.Get("DynamicCurve"),
            "Agresiva" => LocalizationService.Get("AggressiveCurve"),
            "Precisa" => LocalizationService.Get("PreciseCurve"),
            "Custom" => LocalizationService.Get("CustomCurve"),
            _ => preset
        };
    }

    /// <summary>One trigger or one stick on its curve page.</summary>
    public sealed class CurveSideViewModel : ViewModelBase
    {
        private const double TriggerSmoothing = 0.35;
        private readonly CurvePageViewModel _page;
        private double _inputPercent;
        private double _rawInputPercent;
        private double _outputPercent;
        private string _rawText = string.Empty;
        private string _outputDetailText = string.Empty;
        private double _inputX;
        private double _inputY;
        private double _outputX;
        private double _outputY;
        private double _physicalInput;

        public CurveSideViewModel(CurvePageViewModel page, ControlSide side, CurveSettings curve)
        {
            _page = page;
            Side = side;
            Curve = curve;
            SelectCommand = new RelayCommand(() => _page.SelectedSide = Side);
        }

        public ControlSide Side { get; }
        public CurveSettings Curve { get; }
        public ICommand SelectCommand { get; }
        public bool IsSelected => _page.SelectedSide == Side;
        public bool IsLeft => Side == ControlSide.Left;

        public string Name => LocalizationService.Get((_page.Kind, Side) switch
        {
            (CurveKind.Trigger, ControlSide.Left) => "LeftTrigger",
            (CurveKind.Trigger, _) => "RightTrigger",
            (_, ControlSide.Left) => "LeftStick",
            _ => "RightStick"
        });

        public string ShortName => (_page.Kind, Side) switch
        {
            (CurveKind.Trigger, ControlSide.Left) => "LT",
            (CurveKind.Trigger, _) => "RT",
            (_, ControlSide.Left) => "LS",
            _ => "RS"
        };

        public string PresetDisplayName => CurvePageViewModel.DisplayName(Curve.Preset);
        public bool IsCustom => Curve.Preset == CurveSettings.Custom;

        public string Description => LocalizationService.Get((_page.Kind, Curve.Preset) switch
        {
            (_, "Custom") => _page.Kind == CurveKind.Trigger ? "TriggerCurveCustomDescription" : "StickCurveCustomDescription",
            (CurveKind.Trigger, "Exponencial") => "TriggerCurveExponentialDescription",
            (CurveKind.Trigger, "Dinamica") => "TriggerCurveDynamicDescription",
            (CurveKind.Trigger, "Agresiva") => "TriggerCurveAggressiveDescription",
            (CurveKind.Trigger, _) => "TriggerCurveLinearDescription",
            (_, "Precisa") => "StickCurvePreciseDescription",
            (_, "Dinamica") => "StickCurveDynamicDescription",
            (_, "Agresiva") => "StickCurveAggressiveDescription",
            _ => "StickCurveLinearDescription"
        });

        /// <summary>Curve input after the deadzones, 0..100.</summary>
        public double InputPercent { get => _inputPercent; private set => SetProperty(ref _inputPercent, value); }

        /// <summary>Physical travel (trigger) or magnitude (stick) before the deadzones, 0..100.</summary>
        public double RawInputPercent { get => _rawInputPercent; private set => SetProperty(ref _rawInputPercent, value); }
        public double OutputPercent { get => _outputPercent; private set => SetProperty(ref _outputPercent, value); }
        public string RawText { get => _rawText; private set => SetProperty(ref _rawText, value); }
        public string OutputDetailText { get => _outputDetailText; private set => SetProperty(ref _outputDetailText, value); }

        // Raw stick axes, -32768..32767, Y up.
        public double InputX { get => _inputX; private set => SetProperty(ref _inputX, value); }
        public double InputY { get => _inputY; private set => SetProperty(ref _inputY, value); }
        public double OutputX { get => _outputX; private set => SetProperty(ref _outputX, value); }
        public double OutputY { get => _outputY; private set => SetProperty(ref _outputY, value); }

        /// <summary>Inner deadzone in percent of travel; the slider writes it and the profile is stored shortly after.</summary>
        public double DeadzoneMin
        {
            get => Curve.DeadzoneMin;
            set
            {
                Curve.SetDeadzone(value, Curve.DeadzoneMax);
                _page.RequestSave();
            }
        }

        /// <summary>Outer deadzone: the travel from which the output is full.</summary>
        public double DeadzoneMax
        {
            get => Curve.DeadzoneMax;
            set
            {
                Curve.SetDeadzone(Curve.DeadzoneMin, value);
                _page.RequestSave();
            }
        }

        internal void UpdateTrigger(ushort raw)
        {
            var target = raw / 1023.0 * 100.0;
            _physicalInput += TriggerSmoothing * (target - _physicalInput);
            if (Math.Abs(target - _physicalInput) < 0.05)
            {
                _physicalInput = target;
            }

            RawInputPercent = _physicalInput;
            RawText = $"{raw} / 1023";
            RefreshOutput();
        }

        internal void UpdateStick((short X, short Y) input, (short X, short Y) output)
        {
            InputX = input.X;
            InputY = input.Y;
            OutputX = output.X;
            OutputY = output.Y;
            var magnitude = Magnitude(input);
            RawInputPercent = magnitude * 100.0;
            InputPercent = Curve.CurveInput(magnitude) * 100.0;
            OutputPercent = Magnitude(output) * 100.0;
        }

        internal void RefreshOutput()
        {
            if (_page.Kind != CurveKind.Trigger)
            {
                return;
            }

            InputPercent = Curve.CurveInput(_physicalInput / 100.0) * 100.0;
            OutputPercent = Curve.Apply(_physicalInput / 100.0) * 100.0;
            OutputDetailText = $"{Math.Round(OutputPercent / 100.0 * 255.0):0} / 255";
        }

        internal void RefreshText()
        {
            OnPropertyChanged(nameof(Name));
            OnPropertyChanged(nameof(PresetDisplayName));
            OnPropertyChanged(nameof(IsCustom));
            OnPropertyChanged(nameof(Description));
        }

        internal void RefreshSelection() => OnPropertyChanged(nameof(IsSelected));

        internal void RefreshDeadzone()
        {
            OnPropertyChanged(nameof(DeadzoneMin));
            OnPropertyChanged(nameof(DeadzoneMax));
        }

        private static double Magnitude((short X, short Y) axes)
        {
            var x = Math.Clamp(axes.X / 32767.0, -1.0, 1.0);
            var y = Math.Clamp(axes.Y / 32767.0, -1.0, 1.0);
            return Math.Min(1.0, Math.Sqrt((x * x) + (y * y)));
        }
    }

    /// <summary>A preset card: its thumbnail draws the preset on the side being edited.</summary>
    public sealed class CurvePresetOption : ViewModelBase
    {
        private readonly CurvePageViewModel _page;

        public CurvePresetOption(CurvePageViewModel page, string name)
        {
            _page = page;
            Name = name;
            SelectCommand = new RelayCommand(() => _page.SetPreset(Name));
        }

        public string Name { get; }
        public ICommand SelectCommand { get; }
        public string DisplayName => CurvePageViewModel.DisplayName(Name);
        public CurveSettings Curve => _page.Selected.Curve;
        public bool IsSelected => _page.Selected.Curve.Preset == Name;

        internal void Refresh()
        {
            OnPropertyChanged(nameof(DisplayName));
            OnPropertyChanged(nameof(Curve));
            OnPropertyChanged(nameof(IsSelected));
        }
    }
}
