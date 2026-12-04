using System;
using System.ComponentModel;
using System.Windows.Input;
using Avalonia;
using Avalonia.Input;
using Avalonia.Media;
using Avalonia.Threading;
using ZeroCue.DataProbe.Services;

namespace ZeroCue.DataProbe.Controls
{
    /// <summary>
    /// Response curve chart of a <see cref="CurveSettings"/>: the curve, the live input of the
    /// side it belongs to and, for a custom curve, draggable points. As a thumbnail
    /// (<see cref="IsThumbnail"/>) it draws only the curve, using <see cref="Preset"/> when set.
    /// </summary>
    public class CurveEditor : ThemedControl
    {
        private const double HandleRadius = 8;
        private const double HandleHitRadius = 22;
        private const int Segments = 96;

        public static readonly StyledProperty<CurveSettings?> CurveProperty = AvaloniaProperty.Register<CurveEditor, CurveSettings?>(nameof(Curve));
        public static readonly StyledProperty<string?> PresetProperty = AvaloniaProperty.Register<CurveEditor, string?>(nameof(Preset));
        public static readonly StyledProperty<double> MarkerProperty = AvaloniaProperty.Register<CurveEditor, double>(nameof(Marker));
        public static readonly StyledProperty<bool> IsThumbnailProperty = AvaloniaProperty.Register<CurveEditor, bool>(nameof(IsThumbnail));
        public static readonly StyledProperty<ICommand?> EditCompletedCommandProperty =
            AvaloniaProperty.Register<CurveEditor, ICommand?>(nameof(EditCompletedCommand));

        private int _dragIndex = -1;
        private int _hoverIndex = -1;
        private bool _isAttached;

        static CurveEditor()
        {
            AffectsRender<CurveEditor>(CurveProperty, PresetProperty, MarkerProperty, IsThumbnailProperty);
        }

        public CurveSettings? Curve { get => GetValue(CurveProperty); set => SetValue(CurveProperty, value); }

        /// <summary>Draws this preset instead of the curve's own (preset thumbnails).</summary>
        public string? Preset { get => GetValue(PresetProperty); set => SetValue(PresetProperty, value); }

        /// <summary>Live input, 0..100.</summary>
        public double Marker { get => GetValue(MarkerProperty); set => SetValue(MarkerProperty, value); }
        public bool IsThumbnail { get => GetValue(IsThumbnailProperty); set => SetValue(IsThumbnailProperty, value); }

        /// <summary>Runs when a point drag ends, to store the curve once instead of on every move.</summary>
        public ICommand? EditCompletedCommand { get => GetValue(EditCompletedCommandProperty); set => SetValue(EditCompletedCommandProperty, value); }

        private string EffectivePreset => Preset ?? Curve?.Preset ?? CurveSettings.Linear;
        private bool IsEditable => !IsThumbnail && Curve != null && EffectivePreset == CurveSettings.Custom;
        private int PointCount => Curve == null ? 0 : CurveSettings.PointCount;

        protected override void OnPropertyChanged(AvaloniaPropertyChangedEventArgs change)
        {
            base.OnPropertyChanged(change);
            if (change.Property == CurveProperty)
            {
                if (change.OldValue is CurveSettings oldCurve)
                {
                    oldCurve.PropertyChanged -= OnCurveChanged;
                }

                if (change.NewValue is CurveSettings newCurve && _isAttached)
                {
                    newCurve.PropertyChanged += OnCurveChanged;
                }
            }
        }

        protected override void OnAttachedToVisualTree(VisualTreeAttachmentEventArgs e)
        {
            base.OnAttachedToVisualTree(e);
            _isAttached = true;
            if (Curve != null)
            {
                Curve.PropertyChanged -= OnCurveChanged;
                Curve.PropertyChanged += OnCurveChanged;
            }
        }

        protected override void OnDetachedFromVisualTree(VisualTreeAttachmentEventArgs e)
        {
            base.OnDetachedFromVisualTree(e);
            _isAttached = false;
            if (Curve != null)
            {
                Curve.PropertyChanged -= OnCurveChanged;
            }
        }

        private void OnCurveChanged(object? sender, PropertyChangedEventArgs e) =>
            Dispatcher.UIThread.Post(InvalidateVisual);

        private Rect Plot
        {
            get
            {
                var padding = IsThumbnail ? 3 : HandleRadius + 6;
                return new Rect(Bounds.Size).Deflate(padding);
            }
        }

        private Point ToScreen(double x, double y)
        {
            var plot = Plot;
            return new Point(plot.X + (x * plot.Width), plot.Bottom - (y * plot.Height));
        }

        private double Evaluate(double x) => Math.Clamp(Curve?.Evaluate(EffectivePreset, x) ?? x, 0, 1);

        public override void Render(DrawingContext context)
        {
            // Transparent fill so the whole chart receives pointer input.
            context.FillRectangle(Brushes.Transparent, new Rect(Bounds.Size));
            var plot = Plot;
            if (plot.Width <= 0 || plot.Height <= 0)
            {
                return;
            }

            if (!IsThumbnail)
            {
                DrawGrid(context, plot);
            }

            var line = new StreamGeometry();
            var area = new StreamGeometry();
            using (var lineContext = line.Open())
            using (var areaContext = area.Open())
            {
                lineContext.BeginFigure(ToScreen(0, Evaluate(0)), false);
                areaContext.BeginFigure(plot.BottomLeft, true);
                areaContext.LineTo(ToScreen(0, Evaluate(0)));
                for (var i = 1; i <= Segments; i++)
                {
                    var x = i / (double)Segments;
                    var point = ToScreen(x, Evaluate(x));
                    lineContext.LineTo(point);
                    areaContext.LineTo(point);
                }

                lineContext.EndFigure(false);
                areaContext.LineTo(plot.BottomRight);
                areaContext.EndFigure(true);
            }

            var accent = ColorOf(AccentBrush);
            if (!IsThumbnail)
            {
                context.DrawGeometry(
                    new LinearGradientBrush
                    {
                        StartPoint = new RelativePoint(0, 0, RelativeUnit.Relative),
                        EndPoint = new RelativePoint(0, 1, RelativeUnit.Relative),
                        GradientStops =
                        {
                            new GradientStop(WithAlpha(accent, 0.34), 0),
                            new GradientStop(WithAlpha(accent, 0.02), 1)
                        }
                    },
                    null,
                    area);
            }

            context.DrawGeometry(null, new Pen(AccentBrush, IsThumbnail ? 2 : 3, lineCap: PenLineCap.Round, lineJoin: PenLineJoin.Round), line);
            if (IsThumbnail)
            {
                return;
            }

            DrawMarker(context, plot, Marker, OutputBrush);
            DrawHandles(context);
        }

        private void DrawGrid(DrawingContext context, Rect plot)
        {
            var pen = new Pen(Fade(LineBrush, 0.55), 1);
            for (var i = 0; i <= 4; i++)
            {
                var x = plot.X + (plot.Width * i / 4);
                var y = plot.Y + (plot.Height * i / 4);
                context.DrawLine(pen, new Point(x, plot.Y), new Point(x, plot.Bottom));
                context.DrawLine(pen, new Point(plot.X, y), new Point(plot.Right, y));
            }

            // Reference: output equal to input.
            context.DrawLine(new Pen(LineBrush, 1.2, new DashStyle(new double[] { 4, 5 }, 0)), plot.BottomLeft, plot.TopRight);
        }

        private void DrawMarker(DrawingContext context, Rect plot, double percent, IBrush brush)
        {
            var x = Math.Clamp(percent / 100.0, 0, 1);
            if (x < 0.005)
            {
                return;
            }

            var point = ToScreen(x, Evaluate(x));
            var guide = new Pen(Fade(brush, 0.5), 1.2);
            context.DrawLine(guide, point, new Point(point.X, plot.Bottom));
            context.DrawLine(guide, point, new Point(plot.X, point.Y));
            context.DrawEllipse(Fade(brush, 0.25), null, point, 13, 13);
            context.DrawEllipse(brush, null, point, 6, 6);
        }

        private void DrawHandles(DrawingContext context)
        {
            if (!IsEditable)
            {
                return;
            }

            for (var i = 0; i < PointCount; i++)
            {
                var point = ToScreen(Curve!.CustomX[i], Curve.CustomY[i]);
                var isActive = i == _dragIndex || i == _hoverIndex;
                if (isActive)
                {
                    context.DrawEllipse(Fade(AccentBrush, 0.25), null, point, HandleRadius + 7, HandleRadius + 7);
                }

                context.DrawEllipse(SurfaceBrush, new Pen(AccentBrush, 3), point, HandleRadius, HandleRadius);
            }
        }

        private int HitTestHandle(Point position)
        {
            if (!IsEditable)
            {
                return -1;
            }

            var best = -1;
            var bestDistance = HandleHitRadius;
            for (var i = 0; i < PointCount; i++)
            {
                var delta = ToScreen(Curve!.CustomX[i], Curve.CustomY[i]) - position;
                var distance = Math.Sqrt((delta.X * delta.X) + (delta.Y * delta.Y));
                if (distance < bestDistance)
                {
                    bestDistance = distance;
                    best = i;
                }
            }

            return best;
        }

        protected override void OnPointerPressed(PointerPressedEventArgs e)
        {
            base.OnPointerPressed(e);
            if (!e.GetCurrentPoint(this).Properties.IsLeftButtonPressed)
            {
                return;
            }

            _dragIndex = HitTestHandle(e.GetPosition(this));
            if (_dragIndex >= 0)
            {
                e.Pointer.Capture(this);
                e.Handled = true;
                InvalidateVisual();
            }
        }

        protected override void OnPointerMoved(PointerEventArgs e)
        {
            base.OnPointerMoved(e);
            var position = e.GetPosition(this);
            if (_dragIndex >= 0)
            {
                var plot = Plot;
                Curve?.MovePoint(
                    _dragIndex,
                    Math.Clamp((position.X - plot.X) / plot.Width, 0, 1),
                    Math.Clamp((plot.Bottom - position.Y) / plot.Height, 0, 1));
                InvalidateVisual();
                return;
            }

            var hover = HitTestHandle(position);
            if (hover != _hoverIndex)
            {
                _hoverIndex = hover;
                Cursor = new Cursor(hover >= 0 ? StandardCursorType.Hand : StandardCursorType.Arrow);
                InvalidateVisual();
            }
        }

        protected override void OnPointerReleased(PointerReleasedEventArgs e)
        {
            base.OnPointerReleased(e);
            e.Pointer.Capture(null);
            FinishDrag();
        }

        protected override void OnPointerCaptureLost(PointerCaptureLostEventArgs e)
        {
            base.OnPointerCaptureLost(e);
            FinishDrag();
        }

        private void FinishDrag()
        {
            if (_dragIndex < 0)
            {
                return;
            }

            _dragIndex = -1;
            InvalidateVisual();
            if (EditCompletedCommand?.CanExecute(null) == true)
            {
                EditCompletedCommand.Execute(null);
            }
        }
    }
}
