using System.Windows;
using VarlikTakip.App.ViewModels;

namespace VarlikTakip.App.Views;

/// <summary>
/// Hareket ekleme/düzenleme penceresi.
/// </summary>
public partial class MovementEditorWindow : Window
{
    public MovementEditorWindow(MovementEditorViewModel viewModel)
    {
        InitializeComponent();
        DataContext = viewModel;
        viewModel.CloseRequested += () => DialogResult = true;
        Loaded += (_, _) =>
        {
            AmountBox.Focus();
            AmountBox.SelectAll();
        };
    }
}
