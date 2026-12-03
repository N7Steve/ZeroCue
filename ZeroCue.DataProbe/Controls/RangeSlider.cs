using System;
using Avalonia;
using Avalonia.Data;
using Avalonia.Input;
using Avalonia.Media;

namespace ZeroCue.DataProbe.Controls
{
    /// <summary>
    /// Deadzone range on a single 0..100 track. Each handle keeps its own limits, so the lower one
    /// cannot leave 0..<see cref="LowerLimit"/> nor the upper one <see cref="UpperLimit"/>..100.
    /// Arrow keys move the last used handle.
    /// </summary>
    public class RangeSlider : ThemedControl
    {
        private const double HandleRadius = 10;

        public static readonly StyledProperty<double> LowerProperty =
            AvaloniaProperty.Register<RangeSlider, double>(nameof(Lower), defaultBindingMode: BindingMode.TwoWay);
        public static readonly StyledProperty<double> UpperProperty =
            AvaloniaProperty.Register<RangeSlider, double>(nameof(Upper), 100, defaultBindingMode: BindingMode.TwoWay);
        public static readonly StyledProperty<double> LowerLimitProperty = AvaloniaProperty.Register<RangeSlider, double>(nameof(LowerLimit), 40);
        public static readonly StyledProperty<double> UpperLimitProperty = AvaloniaProperty.Register<RangeSlider, double>(nameof(UpperLimit), 60);

        private bool _isUpperActive;
        private bool _isDragging;

        static RangeSlider()
        {
            AffectsRender<RangeSlider>(LowerProperty, UpperProperty, IsFocusedProperty);
            FocusableProperty.OverrideDefaultValue<RangeSlider>(true);
        }

        public double Lower { get => GetValue(LowerProperty); set => SetValue(LowerProperty, value); }
        public double Upper { get => GetValue(UpperProperty); set => SetValue(UpperProperty, value); }
        public double LowerLimit { get => GetValue(LowerLimitProperty); set => SetValue(LowerLimitProperty, value); }
        public double UpperLimit { get => GetValue(UpperLimitProperty); set => SetValue(UpperLimitProperty, value); }

        protected override Size MeasureOverride(Size availableSize) =>
            new(double.IsInfinity(availableSize.Width) ? 200 : availableSize.Width, 36);

        private double ToX(double value) => HandleRadius + 2 + (value / 100 * (Bounds.Width - (2 * HandleRadius) - 4));

        private double ToValue(double x) =>
            Math.Clamp((x - HandleRadius - 2) / Math.Max(1, Bounds.Width - (2 * HandleRadius) - 4) * 100, 0, 100);

        public override void Render(DrawingContext context)
        {
            context.FillRectangle(Brushes.Transparent, new Rect(Bounds.Size));
            var y = Bounds.Height / 2;
            var start = ToX(0);
            var end = ToX(100);
            var lower = ToX(Lower);
            var upper = ToX(Upper);

            void Segment(double from, double to, IBrush brush)
            {
                if (to > from)
                {
                    context.DrawRectangle(brush, null, new RoundedRect(new Rect(from, y - 4, to - from, 8), 4));
                }
            }

            Segment(start, end, LineBrush);
            Segment(start, lower, WarningBrush);
            Segment(lower, upper, AccentBrush);
            DrawHandle(context, new Point(lower, y), WarningBrush, IsFocused && !_isUpperActive);
            DrawHandle(context, new Point(upper, y), AccentBrush, IsFocused && _isUpperActive);
        }

        private void DrawHandle(DrawingContext context, Point point, IBrush brush, bool isActive)
        {
            if (isActive)
            {
                context.DrawEllipse(Fade(brush, 0.25), null, point, HandleRadius + 6, HandleRadius + 6);
            }

            context.DrawEllipse(SurfaceBrush, new Pen(brush, 3), point, HandleRadius - 1, HandleRadius - 1);
        }

        private void Assign(double value)
        {
            value = Math.Round(value);
            if (_isUpperActive)
            {
                SetCurrentValue(UpperProperty, Math.Clamp(value, UpperLimit, 100));
            }
            else
            {
                SetCurrentValue(LowerProperty, Math.Clamp(value, 0, LowerLimit));
            }
        }

        protected override void OnPointerPressed(PointerPressedEventArgs e)
        {
            base.OnPointerPressed(e);
            if (!e.GetCurrentPoint(this).Properties.IsLeftButtonPressed)
            {
                return;
            }

            Focus();
            var x = e.GetPosition(this).X;
            _isUpperActive = Math.Abs(x - ToX(Upper)) < Math.Abs(x - ToX(Lower));
            _isDragging = true;
            e.Pointer.Capture(this);
            Assign(ToValue(x));
            InvalidateVisual();
            e.Handled = true;
        }

        protected override void OnPointerMoved(PointerEventArgs e)
        {
            base.OnPointerMoved(e);
            if (_isDragging)
            {
                Assign(ToValue(e.GetPosition(this).X));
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

        protected override void OnKeyDown(KeyEventArgs e)
        {
            base.OnKeyDown(e);
            var step = e.Key switch
            {
                Key.Left or Key.Down => -1,
                Key.Right or Key.Up => 1,
                _ => 0
            };
            if (step != 0)
            {
                Assign((_isUpperActive ? Upper : Lower) + step);
                e.Handled = true;
            }
        }
    }
}
