using System;
using Avalonia.Controls;
using Avalonia.Markup.Xaml.Styling;
using Avalonia.Media;
using Avalonia.Styling;

namespace ZeroCue.DataProbe.Views
{
    /// <summary>Colours of a theme for its card in Settings, read from the theme dictionary itself.</summary>
    public sealed record ThemePreview(string Name, IBrush Background, IBrush Panel, IBrush Accent)
    {
        public static ThemePreview Load(string name)
        {
            var uri = new Uri($"avares://ZeroCue.DataProbe/Themes/{name.Replace(" ", string.Empty)}Theme.axaml");
            var theme = new ResourceInclude(uri) { Source = uri };
            IBrush Read(string key) =>
                theme.Loaded.TryGetResource(key, ThemeVariant.Dark, out var value) && value is IBrush brush ? brush : Brushes.Gray;

            return new ThemePreview(name, Read("AppBackgroundColor"), Read("HeaderBackgroundColor"), Read("AccentColor"));
        }
    }
}
