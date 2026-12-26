using VarlikTakip.App.Services;

namespace VarlikTakip.App.ViewModels;

/// <summary>
/// Parçalanan gider/gelirin tek parçası. Tutarı boş bırakılan parça kalanı alır.
/// </summary>
public sealed class SplitRow : ViewModelBase
{
    private readonly Action _changed;
    private string _amountText = string.Empty;
    private CategoryOption? _category = CategoryOption.None;
    private string _note = string.Empty;

    public SplitRow(Action changed) => _changed = changed;

    public string AmountText
    {
        get => _amountText;
        set
        {
            if (SetProperty(ref _amountText, value))
                _changed();
        }
    }

    public CategoryOption? Category { get => _category; set => SetProperty(ref _category, value); }

    public string Note { get => _note; set => SetProperty(ref _note, value); }

    public bool IsBlank => string.IsNullOrWhiteSpace(AmountText);

    /// <summary>
    /// Yazılan tutar; boşsa ya da okunamıyorsa 0.
    /// </summary>
    public decimal Amount => NumberText.TryParse(AmountText, out var value) ? value : 0;

    /// <summary>
    /// Toplamı parçalara dağıtır. Yalnızca bir parça boş olabilir ve kalanı alır; toplam tutmuyorsa hata verir.
    /// </summary>
    public static List<(decimal Amount, SplitRow Row)> Distribute(IReadOnlyList<SplitRow> rows, decimal total)
    {
        foreach (var row in rows.Where(r => !r.IsBlank))
        {
            if (!NumberText.TryParse(row.AmountText, out var value))
                throw new InvalidOperationException($"Parça tutarı okunamadı: {row.AmountText}");
            if (value <= 0)
                throw new InvalidOperationException("Parça tutarı sıfırdan büyük olmalı.");
        }

        var remaining = total - rows.Sum(r => r.Amount);
        var blanks = rows.Count(r => r.IsBlank);

        if (blanks > 1)
            throw new InvalidOperationException("Yalnızca bir parçanın tutarı boş kalabilir; kalan ona yazılır.");
        if (remaining < 0)
            throw new InvalidOperationException("Parçaların toplamı tutarı aşıyor.");
        if (blanks == 1 && remaining == 0)
            throw new InvalidOperationException("Boş parçaya kalan tutar yok; parçayı kaldır ya da tutarları düzelt.");
        if (blanks == 0 && remaining > 0)
            throw new InvalidOperationException("Parçaların toplamı tutardan az; kalanı bir parçaya ekle.");

        return rows.Select(r => (r.IsBlank ? remaining : r.Amount, r)).ToList();
    }
}
