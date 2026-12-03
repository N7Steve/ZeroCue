using System.Linq;
using Avalonia.Controls;
using ZeroCue.DataProbe.ViewModels;

namespace ZeroCue.DataProbe.Views
{
    public partial class SettingsView : UserControl
    {
        public SettingsView()
        {
            InitializeComponent();
            DataContextChanged += (_, _) =>
            {
                if (DataContext is MainViewModel viewModel)
                {
                    // Replacing the items resets the selection, so restore it from the view model.
                    var selected = viewModel.SelectedThemeIndex;
                    ThemeList.ItemsSource = viewModel.ThemeOptions.Select(ThemePreview.Load).ToList();
                    ThemeList.SelectedIndex = selected;
                }
            };
        }
    }
}
