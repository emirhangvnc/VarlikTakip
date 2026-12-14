using System.Windows;
using VarlikTakip.App.ViewModels;

namespace VarlikTakip.App.Views;

/// <summary>
/// Varlık ekleme/düzenleme penceresi.
/// </summary>
public partial class AssetEditorWindow : Window
{
    public AssetEditorWindow(AssetEditorViewModel viewModel)
    {
        InitializeComponent();
        DataContext = viewModel;
        viewModel.CloseRequested += () => DialogResult = true;
        Loaded += (_, _) => NameBox.Focus();
    }
}
