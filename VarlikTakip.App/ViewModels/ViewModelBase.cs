using System.ComponentModel;
using System.Runtime.CompilerServices;

namespace VarlikTakip.App.ViewModels;

/// <summary>
/// Özellik değişikliklerini arayüze bildiren temel sınıf.
/// </summary>
public abstract class ViewModelBase : INotifyPropertyChanged
{
    public event PropertyChangedEventHandler? PropertyChanged;

    /// <summary>
    /// Alanı değiştirir ve değer farklıysa bildirim yapar.
    /// </summary>
    protected bool SetProperty<T>(ref T field, T value, [CallerMemberName] string? propertyName = null)
    {
        if (EqualityComparer<T>.Default.Equals(field, value))
            return false;

        field = value;
        PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(propertyName));
        return true;
    }

    /// <summary>
    /// Verilen özellik için değişiklik bildirir.
    /// </summary>
    protected void OnPropertyChanged([CallerMemberName] string? propertyName = null)
        => PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(propertyName));

    /// <summary>
    /// Tüm bağlamaların yenilenmesini sağlar.
    /// </summary>
    protected void RaiseAllChanged() => PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(string.Empty));
}
