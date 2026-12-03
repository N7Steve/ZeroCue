using System;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Data;
using Avalonia.Input;
using Avalonia.Media;

namespace ZeroCue.DataProbe.Controls
{
    /// <summary>
    /// Hue (angle) and saturation (distance) picker. The HSV value of the current colour is kept,
    /// so dark colours chosen with the RGB sliders are not brightened by touching the wheel.
    /// </summary>
    public class ColorWheel : ThemedControl
    {
        public static readonly StyledProperty<Color> ColorProperty =
            AvaloniaProperty.Register<ColorWheel, Color>(nameof(Color), Colors.White, defaultBindingMode: BindingMode.TwoWay);

        private bool _isDragging;
        private double _lastHue;

        static ColorWheel()
        {
            AffectsRender<ColorWheel>(ColorProperty);
            CursorProperty.OverrideDefaultValue<ColorWheel>(new Cursor(StandardCursorType.Cross));
        }

        public Color Color { get => GetValue(ColorProperty); set => SetValue(ColorProperty, value); }

        protected override Size MeasureOverride(Size availableSize)
        {
            var side = Math.Min(
                double.IsInfinity(availableSize.Width) ? 280 : availableSize.Width,
                double.IsInfinity(availableSize.Height) ? 280 : availableSize.Height);
            return new Size(side, side);
        }

        private Point Center => new Rect(Bounds.Size).Center;
        private double Radius => Math.Max(1, (Math.Min(Bounds.Width, Bounds.Height) / 2) - 14);

        public override void Render(DrawingContext context)
        {
            var radius = Radius;
            var hue = new ConicGradientBrush { Angle = 90 };
            for (var i = 0; i <= 12; i++)
            {
                // Clockwise from the right-hand side, matching HueAt.
                hue.GradientStops.Add(new GradientStop(new HsvColor(1, (i * 30) % 360, 1, 1).ToRgb(), i / 12.0));
            }

            var saturation = new RadialGradientBrush
            {
                GradientStops =
                {
                    new GradientStop(Colors.White, 0),
                    new GradientStop(Color.FromArgb(0, 255, 255, 255), 1)
                }
            };

            context.DrawEllipse(Fade(new SolidColorBrush(Color), 0.18), null, Center, radius + 13, radius + 13);
            context.DrawEllipse(hue, null, Center, radius, radius);
            context.DrawEllipse(saturation, null, Center, radius, radius);

            var hsv = Color.ToHsv();
            var angle = (hsv.S < 0.001 ? _lastHue : hsv.H) * Math.PI / 180;
            var point = new Point(
                Center.X + (Math.Cos(angle) * radius * hsv.S),
                Center.Y + (Math.Sin(angle) * radius * hsv.S));
            context.DrawEllipse(new SolidColorBrush(Color), new Pen(Brushes.Black, 5), point, 12, 12);
            context.DrawEllipse(null, new Pen(Brushes.White, 3), point, 12, 12);
        }

        private void Pick(Point position)
        {
            var delta = position - Center;
            var hue = Math.Atan2(delta.Y, delta.X) * 180 / Math.PI;
            hue = hue < 0 ? hue + 360 : hue;
            var saturation = Math.Min(1, Math.Sqrt((delta.X * delta.X) + (delta.Y * delta.Y)) / Radius);
            var value = Color.ToHsv().V;
            _lastHue = hue;

            // A black starting colour has no visible hue: picking one means turning it on.
            SetCurrentValue(ColorProperty, new HsvColor(1, hue, saturation, value < 0.02 ? 1 : value).ToRgb());
        }

        protected override void OnPointerPressed(PointerPressedEventArgs e)
        {
            base.OnPointerPressed(e);
            if (!e.GetCurrentPoint(this).Properties.IsLeftButtonPressed)
            {
                return;
            }

            _isDragging = true;
            e.Pointer.Capture(this);
            Pick(e.GetPosition(this));
            e.Handled = true;
        }

        protected override void OnPointerMoved(PointerEventArgs e)
        {
            base.OnPointerMoved(e);
            if (_isDragging)
            {
                Pick(e.GetPosition(this));
            }
        }

        protected override void OnPointerReleased(PointerReleasedEventArgs e)
        {
            base.OnPointerReleased(e);
            _isDragging = false;
            e.Pointer.Capture(null);
        }

        protected override void OnPointerCaptureLost(PointerCaptureLostEventArgs e)
        {
            base.OnPointerCaptureLost(e);
            _isDragging = false;
        }
    }
}
