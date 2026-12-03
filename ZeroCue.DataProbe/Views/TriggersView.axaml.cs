using Avalonia.Controls;
using ZeroCue.DataProbe.ViewModels;

namespace ZeroCue.DataProbe.Views
{
    public partial class TriggersView : UserControl
    {
        private readonly CurvePageBinder _binder;

        public TriggersView()
        {
            InitializeComponent();
            _binder = new CurvePageBinder(
                this,
                Editor,
                (viewModel, curve, x) => viewModel.EvaluateTriggerCurve(curve, x),
                viewModel => viewModel.SelectedTriggerCurve,
                viewModel => (viewModel.CustomCurveX, viewModel.CustomCurveY),
                (viewModel, index, x, y) => viewModel.UpdateCustomCurvePoint(index, x, y),
                nameof(MainViewModel.SelectedTriggerCurve));
        }
    }
}
