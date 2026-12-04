using System;
using Avalonia;
using Avalonia.Media;

namespace ZeroCue.DataProbe.Controls
{
    /// <summary>A horizontal level, 0..100: the travel of a trigger or a stick.</summary>
    public class LevelBar : ThemedControl
    {
        public static readonly StyledProperty<double> ValueProperty = AvaloniaProperty.Register<LevelBar, double>(nameof(Value));
        public static readonly StyledProperty<bool> IsOutputProperty = AvaloniaProperty.Register<LevelBar, bool>(nameof(IsOutput));

        static LevelBar()
        {
            AffectsRender<LevelBar>(ValueProperty, IsOutputProperty);
        }

        public double Value { get => GetValue(ValueProperty); set => SetValue(ValueProperty, value); }

        /// <summary>Draws in the output colour instead of the accent.</summary>
        public bool IsOutput { get => GetValue(IsOutputProperty); set => SetValue(IsOutputProperty, value); }

        protected override Size MeasureOverride(Size availableSize) =>
            new(double.IsInfinity(availableSize.Width) ? 120 : availableSize.Width, 10);

        public override void Render(DrawingContext context)
        {
            var track = new Rect(Bounds.Size);
            if (track.Width <= 0 || track.Height <= 0)
            {
                return;
            }

            var radius = track.Height / 2;
            context.DrawRectangle(SurfaceBrush, null, new RoundedRect(track, radius));

            var width = track.Width * Math.Clamp(Value / 100.0, 0, 1);
            if (width < 1)
            {
                return;
            }

            var color = ColorOf(IsOutput ? OutputBrush : AccentBrush);
            var fill = new LinearGradientBrush
            {
                StartPoint = new RelativePoint(0, 0, RelativeUnit.Relative),
                EndPoint = new RelativePoint(1, 0, RelativeUnit.Relative),
                GradientStops =
                {
                    new GradientStop(WithAlpha(color, 0.45), 0),
                    new GradientStop(color, 1)
                }
            };
            context.DrawRectangle(fill, null, new RoundedRect(new Rect(0, 0, Math.Max(width, track.Height), track.Height), radius));
        }
    }
}
