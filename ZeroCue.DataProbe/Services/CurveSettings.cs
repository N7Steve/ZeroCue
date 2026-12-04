using System;
using System.ComponentModel;

namespace ZeroCue.DataProbe.Services
{
    public enum CurveKind
    {
        Trigger,
        Stick
    }

    public enum ControlSide
    {
        Left,
        Right
    }

    /// <summary>
    /// Response of one trigger or one stick: its deadzones, a preset name and the five points of
    /// the custom curve. Each side owns its own arrays, so editing one never changes the other.
    /// </summary>
    public sealed class CurveSettings : INotifyPropertyChanged
    {
        public const string Linear = "Lineal";
        public const string Custom = "Custom";
        public const int PointCount = 5;

        private string _preset = Linear;
        private double[] _customX = DefaultPoints();
        private double[] _customY = DefaultPoints();
        private double _deadzoneMin;
        private double _deadzoneMax;

        public CurveSettings(CurveKind kind)
        {
            Kind = kind;
            (_deadzoneMin, _deadzoneMax) = DefaultDeadzone(kind);
        }

        /// <summary>Sticks rest off-centre, so they start with a small inner deadzone.</summary>
        public static (double Min, double Max) DefaultDeadzone(CurveKind kind) =>
            kind == CurveKind.Stick ? (8.0, 100.0) : (0.0, 100.0);

        public event PropertyChangedEventHandler? PropertyChanged;

        public CurveKind Kind { get; }

        public string Preset
        {
            get => _preset;
            set
            {
                var normalized = string.IsNullOrWhiteSpace(value) ? Linear : value;
                if (_preset == normalized)
                {
                    return;
                }

                _preset = normalized;
                Raise(nameof(Preset));
            }
        }

        /// <summary>Input (percent of travel) below which the output stays at zero.</summary>
        public double DeadzoneMin => _deadzoneMin;

        /// <summary>Input (percent of travel) from which the output is full.</summary>
        public double DeadzoneMax => _deadzoneMax;

        public double[] CustomX => _customX;
        public double[] CustomY => _customY;

        public static double[] DefaultPoints() => new[] { 0.0, 0.25, 0.5, 0.75, 1.0 };

        /// <summary>Replaces the whole curve; the arrays are copied so callers cannot alias them.</summary>
        public void Load(string? preset, double[]? customX, double[]? customY)
        {
            _preset = string.IsNullOrWhiteSpace(preset) ? Linear : preset;
            _customX = ValidPoints(customX) ? (double[])customX!.Clone() : DefaultPoints();
            _customY = ValidPoints(customY) ? (double[])customY!.Clone() : DefaultPoints();
            Raise(nameof(Preset));
            Raise(nameof(CustomX));
        }

        public void CopyFrom(CurveSettings other)
        {
            Load(other.Preset, other.CustomX, other.CustomY);
            SetDeadzone(other.DeadzoneMin, other.DeadzoneMax);
        }

        public void Reset()
        {
            Load(Linear, null, null);
            var (min, max) = DefaultDeadzone(Kind);
            SetDeadzone(min, max);
        }

        /// <summary>Sets both limits, keeping at least one percent of travel between them.</summary>
        public void SetDeadzone(double min, double max)
        {
            min = double.IsFinite(min) ? Math.Clamp(min, 0.0, 95.0) : 0.0;
            max = double.IsFinite(max) ? Math.Clamp(max, 5.0, 100.0) : 100.0;
            if (max - min < 1.0)
            {
                max = Math.Min(100.0, min + 1.0);
                min = Math.Min(min, max - 1.0);
            }

            if (min == _deadzoneMin && max == _deadzoneMax)
            {
                return;
            }

            _deadzoneMin = min;
            _deadzoneMax = max;
            Raise(nameof(DeadzoneMin));
        }

        /// <summary>Maps a physical input (0..1) through the deadzones to the curve input (0..1).</summary>
        public double CurveInput(double input)
        {
            double min = _deadzoneMin / 100.0;
            double max = _deadzoneMax / 100.0;
            if (input <= min) return 0.0;
            if (input >= max) return 1.0;
            return Math.Clamp((input - min) / (max - min), 0.0, 1.0);
        }

        /// <summary>Output (0..1) for a physical input (0..1): deadzones, then the curve.</summary>
        public double Apply(double input)
        {
            input = Math.Clamp(input, 0.0, 1.0);

            // Without an inner deadzone the curve is used as is, including its value at rest.
            return _deadzoneMin > 0.0 && input <= _deadzoneMin / 100.0 ? 0.0 : Evaluate(CurveInput(input));
        }

        /// <summary>Moves a custom point, keeping the X coordinates in ascending order.</summary>
        public void MovePoint(int index, double x, double y)
        {
            if (index < 0 || index >= PointCount)
            {
                return;
            }

            x = Math.Clamp(x, 0.0, 1.0);
            if (index > 0)
            {
                x = Math.Max(x, _customX[index - 1]);
            }

            if (index < PointCount - 1)
            {
                x = Math.Min(x, _customX[index + 1]);
            }

            _customX[index] = x;
            _customY[index] = Math.Clamp(y, 0.0, 1.0);
            Raise(nameof(CustomX));
        }

        public double Evaluate(double x) => Evaluate(_preset, x);

        public double Evaluate(string preset, double x)
        {
            x = Math.Clamp(x, 0.0, 1.0);
            if (preset == Custom)
            {
                return EvaluateSpline(x, _customX, _customY);
            }

            return Kind == CurveKind.Trigger
                ? preset switch
                {
                    "Exponencial" => Math.Pow(x, 1.75),
                    "Dinamica" => Dynamic(x),
                    "Agresiva" => 1.0 - Math.Pow(1.0 - x, 2.35),
                    _ => x
                }
                : preset switch
                {
                    "Precisa" => Math.Pow(x, 1.65),
                    "Dinamica" => Dynamic(x),
                    "Agresiva" => 1.0 - Math.Pow(1.0 - x, 2.2),
                    _ => x
                };
        }

        private static bool ValidPoints(double[]? points) => points is { Length: PointCount };

        private static double Dynamic(double x)
        {
            double cubic = Math.Clamp(4.0 * (x - 0.5) * (x - 0.5) * (x - 0.5) + 0.5, 0.0, 1.0);
            return Math.Clamp((x * 0.45) + (cubic * 0.55), 0.0, 1.0);
        }

        /// <summary>Monotone cubic (Fritsch–Carlson) interpolation through the custom points.</summary>
        internal static double EvaluateSpline(double x, double[]? curveX, double[]? curveY)
        {
            if (curveX == null || curveY == null)
            {
                return x;
            }

            int n = Math.Min(curveX.Length, curveY.Length);
            if (n < 2) return x;
            if (x <= curveX[0]) return curveY[0];
            if (x >= curveX[n - 1]) return curveY[n - 1];

            Span<double> dx = stackalloc double[n - 1];
            Span<double> dy = stackalloc double[n - 1];
            Span<double> m = stackalloc double[n];

            for (int i = 0; i < n - 1; i++)
            {
                dx[i] = curveX[i + 1] - curveX[i];
                dy[i] = curveY[i + 1] - curveY[i];
                if (dx[i] == 0) dx[i] = 0.0001;
            }

            for (int i = 1; i < n - 1; i++)
            {
                if (dy[i - 1] * dy[i] <= 0)
                {
                    m[i] = 0;
                }
                else
                {
                    double d1 = dy[i - 1] / dx[i - 1];
                    double d2 = dy[i] / dx[i];
                    m[i] = 2.0 / (1.0 / d1 + 1.0 / d2);
                }
            }

            m[0] = dy[0] / dx[0];
            m[n - 1] = dy[n - 2] / dx[n - 2];

            for (int i = 0; i < n - 1; i++)
            {
                double d = dy[i] / dx[i];
                if (d == 0)
                {
                    m[i] = 0;
                    m[i + 1] = 0;
                }
                else
                {
                    double a = m[i] / d;
                    double b = m[i + 1] / d;
                    if (a * a + b * b > 9.0)
                    {
                        double tau = 3.0 / Math.Sqrt(a * a + b * b);
                        m[i] = tau * a * d;
                        m[i + 1] = tau * b * d;
                    }
                }
            }

            for (int i = 0; i < n - 1; i++)
            {
                if (x >= curveX[i] && x <= curveX[i + 1])
                {
                    double h = dx[i];
                    double t = (x - curveX[i]) / h;
                    double t2 = t * t;
                    double t3 = t2 * t;

                    double h00 = 2 * t3 - 3 * t2 + 1;
                    double h10 = t3 - 2 * t2 + t;
                    double h01 = -2 * t3 + 3 * t2;
                    double h11 = t3 - t2;

                    double y = h00 * curveY[i] + h10 * h * m[i] + h01 * curveY[i + 1] + h11 * h * m[i + 1];
                    return Math.Clamp(y, 0.0, 1.0);
                }
            }

            return x;
        }

        private void Raise(string name) => PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(name));
    }
}
