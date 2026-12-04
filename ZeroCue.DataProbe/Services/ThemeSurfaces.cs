using System;
using System.Collections.Generic;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Media;

namespace ZeroCue.DataProbe.Services
{
    /// <summary>
    /// Surface brushes of the interface. A theme may define any of them, usually as gradients;
    /// the ones it leaves out are derived from its flat colours, so every theme gets the same
    /// depth (lighter top edges, darker wells) without repeating itself.
    /// </summary>
    public static class ThemeSurfaces
    {
        /// <summary>Every surface key and how it is derived when the theme does not define it.</summary>
        private static readonly IReadOnlyList<(string Key, Func<Func<string, Color>, IBrush> Derive)> Surfaces = new (string, Func<Func<string, Color>, IBrush>)[]
        {
            ("AppBackgroundBrush", c => Vertical(Shift(c("AppBackgroundColor"), 0.035), Shift(c("AppBackgroundColor"), -0.015))),
            ("SidebarBrush", c => Vertical(Shift(c("SidebarBackgroundColor"), 0.03), c("SidebarBackgroundColor"))),
            ("CardBrush", c => Vertical(Shift(c("PanelBackgroundColor"), 0.035), Shift(c("PanelBackgroundColor"), -0.01))),
            ("CardBorderBrush", c => Vertical(c("BorderHighlightColor"), c("BorderColor"))),
            ("RaisedBrush", c => Vertical(Shift(c("AltPanelBackgroundColor"), 0.04), c("AltPanelBackgroundColor"))),
            ("RaisedHoverBrush", c => Vertical(Shift(c("HeaderBackgroundColor"), 0.05), c("HeaderBackgroundColor"))),
            ("RaisedBorderBrush", c => Vertical(Shift(c("BorderHighlightColor"), 0.06), c("BorderColor"))),
            ("InsetBrush", c => Vertical(Shift(c("ToggleContainerColor"), -0.02), Shift(c("ToggleContainerColor"), 0.02))),
            ("AccentGradientBrush", c => Diagonal(Shift(c("AccentColor"), 0.12), Shift(c("AccentColor"), -0.12))),
            ("AccentSoftBrush", c => Horizontal(WithAlpha(c("AccentColor"), 0.24), WithAlpha(c("AccentColor"), 0.05))),
            ("ChipBrush", c => Vertical(Shift(c("InactiveMappingColor"), 0.2), Shift(c("InactiveMappingColor"), 0.08))),
            ("ChipBorderBrush", c => Vertical(Shift(c("InactiveMappingColor"), 0.32), Shift(c("InactiveMappingColor"), 0.12))),
            ("ChipActiveBrush", c => Vertical(Shift(c("ActiveMappingColor"), 0.18), c("ActiveMappingColor"))),
        };

        /// <summary>Builds the surfaces <paramref name="theme"/> does not define itself.</summary>
        public static ResourceDictionary DeriveMissing(IResourceProvider theme)
        {
            Color ColorOf(string key) =>
                theme.TryGetResource(key, null, out var value) && value is ISolidColorBrush brush ? brush.Color
                : value is Color color ? color
                : Colors.Gray;

            var derived = new ResourceDictionary();
            foreach (var (key, derive) in Surfaces)
            {
                if (!theme.TryGetResource(key, null, out _))
                {
                    derived[key] = derive(ColorOf);
                }
            }

            return derived;
        }

        /// <summary>Lightens (positive) or darkens (negative) a colour by a fraction of its lightness range.</summary>
        internal static Color Shift(Color color, double amount)
        {
            byte Channel(byte value) => (byte)Math.Clamp(
                Math.Round(amount >= 0 ? value + ((255 - value) * amount) : value * (1 + amount)), 0, 255);
            return Color.FromArgb(color.A, Channel(color.R), Channel(color.G), Channel(color.B));
        }

        private static Color WithAlpha(Color color, double alpha) => Color.FromArgb((byte)(255 * alpha), color.R, color.G, color.B);

        private static IBrush Vertical(Color top, Color bottom) => Gradient(top, bottom, new RelativePoint(0, 0, RelativeUnit.Relative), new RelativePoint(0, 1, RelativeUnit.Relative));

        private static IBrush Horizontal(Color start, Color end) => Gradient(start, end, new RelativePoint(0, 0, RelativeUnit.Relative), new RelativePoint(1, 0, RelativeUnit.Relative));

        private static IBrush Diagonal(Color start, Color end) => Gradient(start, end, new RelativePoint(0, 0, RelativeUnit.Relative), new RelativePoint(1, 1, RelativeUnit.Relative));

        private static IBrush Gradient(Color start, Color end, RelativePoint from, RelativePoint to) =>
            new LinearGradientBrush
            {
                StartPoint = from,
                EndPoint = to,
                GradientStops = { new GradientStop(start, 0), new GradientStop(end, 1) }
            };
    }
}
