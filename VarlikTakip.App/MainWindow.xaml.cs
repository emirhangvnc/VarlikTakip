using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Input;
using System.Windows.Media;
using VarlikTakip.App.ViewModels;

namespace VarlikTakip.App;

/// <summary>
/// Ana pencere.
/// </summary>
public partial class MainWindow : Window
{
    private readonly MainViewModel _viewModel;

    public MainWindow(MainViewModel viewModel)
    {
        InitializeComponent();
        _viewModel = viewModel;
        DataContext = viewModel;
        ContentRendered += async (_, _) => await _viewModel.StartAsync();
    }

    private void Grid_MouseDoubleClick(object sender, MouseButtonEventArgs e)
    {
        if (sender is not DataGrid { Tag: ICommand command } grid || !IsOnRow(e.OriginalSource as DependencyObject))
            return;

        if (grid.SelectedItem is { } item && command.CanExecute(item))
            command.Execute(item);
    }

    private static bool IsOnRow(DependencyObject? source)
    {
        while (source is not null)
        {
            if (source is DataGridRow)
                return true;
            if (source is Button or DataGridColumnHeader)
                return false;
            source = source is Visual or System.Windows.Media.Media3D.Visual3D
                ? VisualTreeHelper.GetParent(source)
                : LogicalTreeHelper.GetParent(source);
        }

        return false;
    }
}
