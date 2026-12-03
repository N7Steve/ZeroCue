using Avalonia;
using Avalonia.Controls;
using Avalonia.Media;

namespace ZeroCue.DataProbe.Controls
{
    /// <summary>
    /// Base for self-drawn controls. The brushes come from the active theme through
    /// SharedStyles.axaml, so a theme change repaints every chart.
    /// </summary>
    public abstract class ThemedControl : Control
    {
        public static readonly StyledProperty<IBrush> AccentBrushProperty =
            AvaloniaProperty.Register<ThemedControl, IBrush>(nameof(AccentBrush), Brushes.DeepSkyBlue);
        public static readonly StyledProperty<IBrush> OutputBrushProperty =
            AvaloniaProperty.Register<ThemedControl, IBrush>(nameof(OutputBrush), Brushes.LimeGreen);
        public static readonly StyledProperty<IBrush> LineBrushProperty =
            AvaloniaProperty.Register<ThemedControl, IBrush>(nameof(LineBrush), Brushes.DimGray);
        public static readonly StyledProperty<IBrush> SurfaceBrushProperty =
            AvaloniaProperty.Register<ThemedControl, IBrush>(nameof(SurfaceBrush), Brushes.Black);
        public static readonly StyledProperty<IBrush> TextBrushProperty =
            AvaloniaProperty.Register<ThemedControl, IBrush>(nameof(TextBrush), Brushes.White);
        public static readonly StyledProperty<IBrush> WarningBrushProperty =
            AvaloniaProperty.Register<ThemedControl, IBrush>(nameof(WarningBrush), Brushes.IndianRed);

        static ThemedControl()
        {
            AffectsRender<ThemedControl>(
                AccentBrushProperty, OutputBrushProperty, LineBrushProperty,
                SurfaceBrushProperty, TextBrushProperty, WarningBrushProperty);
        }

        public IBrush AccentBrush { get => GetValue(AccentBrushProperty); set => SetValue(AccentBrushProperty, value); }
        public IBrush OutputBrush { get => GetValue(OutputBrushProperty); set => SetValue(OutputBrushProperty, value); }
        public IBrush LineBrush { get => GetValue(LineBrushProperty); set => SetValue(LineBrushProperty, value); }
        public IBrush SurfaceBrush { get => GetValue(SurfaceBrushProperty); set => SetValue(SurfaceBrushProperty, value); }
        public IBrush TextBrush { get => GetValue(TextBrushProperty); set => SetValue(TextBrushProperty, value); }
        public IBrush WarningBrush { get => GetValue(WarningBrushProperty); set => SetValue(WarningBrushProperty, value); }

        protected static Color ColorOf(IBrush brush) => brush is ISolidColorBrush solid ? solid.Color : Colors.White;

        protected static Color WithAlpha(Color color, double alpha) =>
            Color.FromArgb((byte)(255 * alpha), color.R, color.G, color.B);

        protected static IBrush Fade(IBrush brush, double alpha) => new SolidColorBrush(WithAlpha(ColorOf(brush), alpha));
    }
}
