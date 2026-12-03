using System.ComponentModel;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Interactivity;
using Avalonia.Media;
using ZeroCue.DataProbe.ViewModels;

namespace ZeroCue.DataProbe.Views
{
    public partial class LightingView : UserControl
    {
        private MainViewModel? _viewModel;

        public LightingView()
        {
            InitializeComponent();
            DataContextChanged += (_, _) => Attach();
        }

        private void Attach()
        {
            if (_viewModel != null)
            {
                _viewModel.PropertyChanged -= OnViewModelChanged;
            }

            _viewModel = DataContext as MainViewModel;
            if (_viewModel != null)
            {
                _viewModel.PropertyChanged += OnViewModelChanged;
                ShowHex();
            }
        }

        private void OnViewModelChanged(object? sender, PropertyChangedEventArgs e)
        {
            if (e.PropertyName == nameof(MainViewModel.LightColor) && !HexBox.IsFocused)
            {
                ShowHex();
            }
        }

        private void ShowHex()
        {
            if (_viewModel != null)
            {
                var color = _viewModel.LightColor;
                HexBox.Text = $"#{color.R:X2}{color.G:X2}{color.B:X2}";
            }
        }

        private void ApplyHex()
        {
            var text = (HexBox.Text ?? string.Empty).Trim().TrimStart('#');
            if (_viewModel != null && text.Length == 6 && Color.TryParse("#" + text, out var color))
            {
                _viewModel.LightColor = color;
            }

            ShowHex();
        }

        private void HexBox_KeyDown(object? sender, KeyEventArgs e)
        {
            if (e.Key == Key.Enter)
            {
                ApplyHex();
                e.Handled = true;
            }
        }

        private void HexBox_LostFocus(object? sender, RoutedEventArgs e) => ApplyHex();

        private void Preset_Click(object? sender, RoutedEventArgs e)
        {
            if (_viewModel != null && sender is Button { Tag: string hex } && Color.TryParse(hex, out var color))
            {
                _viewModel.LightColor = color;
            }
        }
    }
}
