using System;
using Avalonia;
using Avalonia.Media;

namespace ZeroCue.DataProbe.Controls
{
    /// <summary>Trigger travel as two vertical columns: physical input and applied output.</summary>
    public class TriggerGauge : ThemedControl
    {
        public static readonly StyledProperty<double> InputProperty = AvaloniaProperty.Register<TriggerGauge, double>(nameof(Input));
        public static readonly StyledProperty<double> OutputProperty = AvaloniaProperty.Register<TriggerGauge, double>(nameof(Output));

        static TriggerGauge()
        {
            AffectsRender<TriggerGauge>(InputProperty, OutputProperty);
        }

        /// <summary>Percent, 0..100.</summary>
        public double Input { get => GetValue(InputProperty); set => SetValue(InputProperty, value); }
        public double Output { get => GetValue(OutputProperty); set => SetValue(OutputProperty, value); }

        public override void Render(DrawingContext context)
        {
            var gap = 10.0;
            var width = (Bounds.Width - gap) / 2;
            DrawColumn(context, new Rect(0, 0, width, Bounds.Height), Input, AccentBrush);
            DrawColumn(context, new Rect(width + gap, 0, width, Bounds.Height), Output, OutputBrush);
        }

        private void DrawColumn(DrawingContext context, Rect rect, double percent, IBrush brush)
        {
            if (rect.Width <= 0 || rect.Height <= 0)
            {
                return;
            }

            var shape = new RoundedRect(rect, 10);
            context.DrawRectangle(SurfaceBrush, null, shape);
            var height = rect.Height * Math.Clamp(percent / 100, 0, 1);
            using (context.PushClip(shape))
            {
                var fill = new Rect(rect.X, rect.Bottom - height, rect.Width, height);
                context.FillRectangle(Fade(brush, 0.4), fill);
                if (height > 1)
                {
                    context.FillRectangle(brush, new Rect(fill.X, fill.Y, fill.Width, 4));
                }

                var tick = new Pen(Fade(LineBrush, 0.7), 1);
                for (var i = 1; i < 4; i++)
                {
                    var y = rect.Y + (rect.Height * i / 4);
                    context.DrawLine(tick, new Point(rect.X, y), new Point(rect.Right, y));
                }
            }
        }
    }
}
