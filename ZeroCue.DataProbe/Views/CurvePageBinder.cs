using System;
using System.ComponentModel;
using System.Linq;
using Avalonia.Controls;
using Avalonia.LogicalTree;
using ZeroCue.DataProbe.Controls;
using ZeroCue.DataProbe.ViewModels;

namespace ZeroCue.DataProbe.Views
{
    /// <summary>Connects the chart and the preset thumbnails of a curve page to the view model.</summary>
    internal sealed class CurvePageBinder
    {
        private readonly UserControl _page;
        private readonly CurveEditor _editor;
        private readonly Func<MainViewModel, string, double, double> _evaluate;
        private readonly Func<MainViewModel, string> _selectedCurve;
        private readonly Func<MainViewModel, (double[] X, double[] Y)> _points;
        private readonly string _changedProperty;
        private MainViewModel? _viewModel;

        public CurvePageBinder(
            UserControl page,
            CurveEditor editor,
            Func<MainViewModel, string, double, double> evaluate,
            Func<MainViewModel, string> selectedCurve,
            Func<MainViewModel, (double[] X, double[] Y)> points,
            Action<MainViewModel, int, double, double> movePoint,
            string changedProperty)
        {
            _page = page;
            _editor = editor;
            _evaluate = evaluate;
            _selectedCurve = selectedCurve;
            _points = points;
            _changedProperty = changedProperty;

            editor.PointMoved += (index, x, y) =>
            {
                if (_viewModel != null)
                {
                    movePoint(_viewModel, index, x, y);
                }
            };
            editor.EditCompleted += () => _viewModel?.CommitCurveEdit();
            page.DataContextChanged += (_, _) => Attach();
        }

        private void Attach()
        {
            if (_viewModel != null)
            {
                _viewModel.PropertyChanged -= OnViewModelChanged;
            }

            _viewModel = _page.DataContext as MainViewModel;
            if (_viewModel is not { } viewModel)
            {
                return;
            }

            viewModel.PropertyChanged += OnViewModelChanged;
            foreach (var thumbnail in Thumbnails())
            {
                var curve = (string)thumbnail.Tag!;
                thumbnail.Evaluator = x => _evaluate(viewModel, curve, x);
            }

            _editor.Evaluator = x => _evaluate(viewModel, _selectedCurve(viewModel), x);
            Refresh();
        }

        private System.Collections.Generic.IEnumerable<CurveEditor> Thumbnails() =>
            _page.GetLogicalDescendants().OfType<CurveEditor>().Where(control => control.IsThumbnail);

        private void OnViewModelChanged(object? sender, PropertyChangedEventArgs e)
        {
            // Raised for a new preset, a moved point and a profile load.
            if (e.PropertyName == _changedProperty)
            {
                Refresh();
            }
        }

        private void Refresh()
        {
            if (_viewModel == null)
            {
                return;
            }

            var (x, y) = _points(_viewModel);
            _editor.SetPoints(x, y);
            foreach (var thumbnail in Thumbnails())
            {
                thumbnail.InvalidateVisual();
            }
        }
    }
}
