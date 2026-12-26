using System.Windows;

namespace VarlikTakip.App.Views;

/// <summary>
/// Temaya uygun soru ve bilgi penceresi (Windows'un beyaz mesaj kutusunun yerine).
/// </summary>
public partial class MessageWindow : Window
{
    /// <summary>
    /// <paramref name="reject"/> boşsa tek düğmeli bilgi penceresi olur. Soruda Enter "hayır" düğmesine gider.
    /// </summary>
    public MessageWindow(string title, string message, string accept, string? reject = null)
    {
        InitializeComponent();
        Title = title;
        TitleText.Text = title;
        MessageText.Text = message;
        YesButton.Content = accept;

        if (reject is null)
        {
            NoButton.Visibility = Visibility.Collapsed;
            YesButton.IsDefault = true;
            YesButton.IsCancel = true;
            NoButton.IsCancel = false;
            YesButton.Focus();
        }
        else
        {
            NoButton.Content = reject;
            NoButton.IsDefault = true;
            NoButton.Focus();
        }
    }

    private void Yes_Click(object sender, RoutedEventArgs e) => DialogResult = true;
}
