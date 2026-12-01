using Avalonia.Controls;
using ChipDocs.Desktop.ViewModels;

namespace ChipDocs.Desktop;

public partial class AddChipWindow : Window
{
    private AddChipViewModel? _viewModel;

    public AddChipWindow()
    {
        InitializeComponent();
    }

    protected override void OnDataContextChanged(EventArgs e)
    {
        base.OnDataContextChanged(e);
        if (_viewModel is not null)
        {
            _viewModel.CloseRequested -= Close;
        }

        _viewModel = DataContext as AddChipViewModel;
        if (_viewModel is not null)
        {
            _viewModel.CloseRequested += Close;
        }
    }

    private void Close(bool added) => Close((object)added);
}
