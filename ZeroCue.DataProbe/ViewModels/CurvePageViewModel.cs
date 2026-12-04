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
    /// The Triggers or the Sticks page: a curve per side, which side is being edited, the presets
    /// and the live readings of both sides.
    /// </summary>
    public sealed class CurvePageViewModel : ViewModelBase
    {
        private readonly Action _save;
        private readonly Func<double, double>? _stickCurveInput;
        private ControlSide _selectedSide = ControlSide.Left;

        private CurvePageViewModel(CurveKind kind, CurveSettings left, CurveSettings right, IEnumerable<string> presets, Action save, Func<double, double>? stickCurveInput)
        {
            Kind = kind;
            _save = save;
            _stickCurveInput = stickCurveInput;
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
                new[] { "Lineal", "Exponencial", "Dinamica", "Agresiva", CurveSettings.Custom }, save, null);

        /// <param name="stickCurveInput">Maps a stick magnitude (0..1) to the curve input after the deadzones.</param>
        public static CurvePageViewModel ForSticks(ScufDeviceService service, Action save, Func<double, double> stickCurveInput) =>
            new(CurveKind.Stick, service.LeftStickCurve, service.RightStickCurve,
                new[] { "Lineal", "Precisa", "Dinamica", "Agresiva", CurveSettings.Custom }, save, stickCurveInput);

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
        public void UpdateSticks((short X, short Y) leftInput, (short X, short Y) leftOutput, (short X, short Y) rightInput, (short X, short Y) rightOutput, double deadzoneMin, double deadzoneMax)
        {
            Left.UpdateStick(leftInput, leftOutput, _stickCurveInput!, deadzoneMin, deadzoneMax);
            Right.UpdateStick(rightInput, rightOutput, _stickCurveInput!, deadzoneMin, deadzoneMax);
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
        private double _deadzoneMin;
        private double _deadzoneMax = 100;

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

        /// <summary>Curve input, 0..100 (trigger travel, or stick magnitude after the deadzones).</summary>
        public double InputPercent { get => _inputPercent; private set => SetProperty(ref _inputPercent, value); }

        /// <summary>Stick magnitude before the deadzones, 0..100.</summary>
        public double RawInputPercent { get => _rawInputPercent; private set => SetProperty(ref _rawInputPercent, value); }
        public double OutputPercent { get => _outputPercent; private set => SetProperty(ref _outputPercent, value); }
        public string RawText { get => _rawText; private set => SetProperty(ref _rawText, value); }
        public string OutputDetailText { get => _outputDetailText; private set => SetProperty(ref _outputDetailText, value); }

        // Raw stick axes, -32768..32767, Y up.
        public double InputX { get => _inputX; private set => SetProperty(ref _inputX, value); }
        public double InputY { get => _inputY; private set => SetProperty(ref _inputY, value); }
        public double OutputX { get => _outputX; private set => SetProperty(ref _outputX, value); }
        public double OutputY { get => _outputY; private set => SetProperty(ref _outputY, value); }

        // Stick deadzones in percent; both sticks share them.
        public double DeadzoneMin { get => _deadzoneMin; private set => SetProperty(ref _deadzoneMin, value); }
        public double DeadzoneMax { get => _deadzoneMax; private set => SetProperty(ref _deadzoneMax, value); }

        internal void UpdateTrigger(ushort raw)
        {
            var target = raw / 1023.0 * 100.0;
            InputPercent += TriggerSmoothing * (target - InputPercent);
            if (Math.Abs(target - InputPercent) < 0.05)
            {
                InputPercent = target;
            }

            RawText = $"{raw} / 1023";
            RefreshOutput();
        }

        internal void UpdateStick((short X, short Y) input, (short X, short Y) output, Func<double, double> curveInput, double deadzoneMin, double deadzoneMax)
        {
            DeadzoneMin = deadzoneMin;
            DeadzoneMax = deadzoneMax;
            InputX = input.X;
            InputY = input.Y;
            OutputX = output.X;
            OutputY = output.Y;
            var magnitude = Magnitude(input);
            RawInputPercent = magnitude * 100.0;
            InputPercent = curveInput(magnitude) * 100.0;
            OutputPercent = Magnitude(output) * 100.0;
        }

        internal void RefreshOutput()
        {
            if (_page.Kind != CurveKind.Trigger)
            {
                return;
            }

            OutputPercent = Curve.Evaluate(InputPercent / 100.0) * 100.0;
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
