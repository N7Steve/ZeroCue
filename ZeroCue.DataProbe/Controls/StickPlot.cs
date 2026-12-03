using System;
using System.Collections.Generic;
using Avalonia;
using Avalonia.Media;

namespace ZeroCue.DataProbe.Controls
{
    /// <summary>Live stick position: physical input, applied output, deadzones and a short trail.</summary>
    public class StickPlot : ThemedControl
    {
        private const int TrailLength = 28;

        public static readonly StyledProperty<double> InputXProperty = AvaloniaProperty.Register<StickPlot, double>(nameof(InputX));
        public static readonly StyledProperty<double> InputYProperty = AvaloniaProperty.Register<StickPlot, double>(nameof(InputY));
        public static readonly StyledProperty<double> OutputXProperty = AvaloniaProperty.Register<StickPlot, double>(nameof(OutputX));
        public static readonly StyledProperty<double> OutputYProperty = AvaloniaProperty.Register<StickPlot, double>(nameof(OutputY));
        public static readonly StyledProperty<double> DeadzoneMinProperty = AvaloniaProperty.Register<StickPlot, double>(nameof(DeadzoneMin));
        public static readonly StyledProperty<double> DeadzoneMaxProperty = AvaloniaProperty.Register<StickPlot, double>(nameof(DeadzoneMax), 100);

        private readonly Queue<Point> _trail = new();

        static StickPlot()
        {
            AffectsRender<StickPlot>(InputXProperty, InputYProperty, OutputXProperty, OutputYProperty, DeadzoneMinProperty, DeadzoneMaxProperty);
        }

        /// <summary>Raw axis values, -32768..32767; Y grows upwards.</summary>
        public double InputX { get => GetValue(InputXProperty); set => SetValue(InputXProperty, value); }
        public double InputY { get => GetValue(InputYProperty); set => SetValue(InputYProperty, value); }
        public double OutputX { get => GetValue(OutputXProperty); set => SetValue(OutputXProperty, value); }
        public double OutputY { get => GetValue(OutputYProperty); set => SetValue(OutputYProperty, value); }

        /// <summary>Deadzone limits in percent of the stick travel.</summary>
        public double DeadzoneMin { get => GetValue(DeadzoneMinProperty); set => SetValue(DeadzoneMinProperty, value); }
        public double DeadzoneMax { get => GetValue(DeadzoneMaxProperty); set => SetValue(DeadzoneMaxProperty, value); }

        protected override Size MeasureOverride(Size availableSize)
        {
            var side = Math.Min(
                double.IsInfinity(availableSize.Width) ? 300 : availableSize.Width,
                double.IsInfinity(availableSize.Height) ? 420 : availableSize.Height);
            return new Size(side, side);
        }

        protected override void OnPropertyChanged(AvaloniaPropertyChangedEventArgs change)
        {
            base.OnPropertyChanged(change);
            if (change.Property == OutputXProperty || change.Property == OutputYProperty)
            {
                _trail.Enqueue(Normalize(OutputX, OutputY));
                while (_trail.Count > TrailLength)
                {
                    _trail.Dequeue();
                }
            }
        }

        private static Point Normalize(double x, double y)
        {
            var nx = Math.Clamp(x / 32767.0, -1, 1);
            var ny = Math.Clamp(y / 32767.0, -1, 1);
            var magnitude = Math.Sqrt((nx * nx) + (ny * ny));
            return magnitude > 1 ? new Point(nx / magnitude, ny / magnitude) : new Point(nx, ny);
        }

        public override void Render(DrawingContext context)
        {
            var center = new Rect(Bounds.Size).Center;
            var radius = (Math.Min(Bounds.Width, Bounds.Height) / 2) - 12;
            if (radius <= 0)
            {
                return;
            }

            Point At(Point normalized) => new(center.X + (normalized.X * radius), center.Y - (normalized.Y * radius));

            context.DrawEllipse(SurfaceBrush, new Pen(LineBrush, 1.5), center, radius, radius);
            var thin = new Pen(Fade(LineBrush, 0.6), 1);
            context.DrawEllipse(null, thin, center, radius / 2, radius / 2);
            context.DrawLine(thin, new Point(center.X - radius, center.Y), new Point(center.X + radius, center.Y));
            context.DrawLine(thin, new Point(center.X, center.Y - radius), new Point(center.X, center.Y + radius));

            var max = radius * Math.Clamp(DeadzoneMax / 100, 0, 1);
            var min = radius * Math.Clamp(DeadzoneMin / 100, 0, 1);
            context.DrawEllipse(null, new Pen(AccentBrush, 2, new DashStyle(new double[] { 3, 3 }, 0)), center, max, max);
            context.DrawEllipse(Fade(WarningBrush, 0.16), new Pen(WarningBrush, 2), center, min, min);

            var index = 0;
            foreach (var point in _trail)
            {
                index++;
                context.DrawEllipse(Fade(OutputBrush, 0.32 * index / TrailLength), null, At(point), 5, 5);
            }

            var input = At(Normalize(InputX, InputY));
            var output = At(Normalize(OutputX, OutputY));
            context.DrawLine(new Pen(Fade(OutputBrush, 0.55), 2), center, output);
            context.DrawEllipse(null, new Pen(AccentBrush, 2.5), input, 11, 11);
            context.DrawEllipse(Fade(OutputBrush, 0.25), null, output, 14, 14);
            context.DrawEllipse(OutputBrush, null, output, 7, 7);
        }
    }
}
