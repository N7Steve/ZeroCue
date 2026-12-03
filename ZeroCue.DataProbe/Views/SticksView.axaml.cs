using Avalonia.Controls;
using ZeroCue.DataProbe.ViewModels;

namespace ZeroCue.DataProbe.Views
{
    public partial class SticksView : UserControl
    {
        private readonly CurvePageBinder _binder;

        public SticksView()
        {
            InitializeComponent();
            _binder = new CurvePageBinder(
                this,
                Editor,
                (viewModel, curve, x) => viewModel.EvaluateStickCurve(curve, x),
                viewModel => viewModel.SelectedStickCurve,
                viewModel => (viewModel.StickCustomCurveX, viewModel.StickCustomCurveY),
                (viewModel, index, x, y) => viewModel.UpdateStickCustomCurvePoint(index, x, y),
                nameof(MainViewModel.SelectedStickCurve));
        }
    }
}
