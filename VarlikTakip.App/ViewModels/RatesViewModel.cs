using System.Collections.ObjectModel;
using System.Windows.Input;
using System.Windows.Media;
using VarlikTakip.App.Services;
using VarlikTakip.Data.Entities;
using VarlikTakip.Data.Entities.Enums;
using VarlikTakip.Service.Common;
using VarlikTakip.Service.Rates;

namespace VarlikTakip.App.ViewModels;

/// <summary>
/// Kur geçmişindeki satır.
/// </summary>
public sealed class RateRow
{
    public RateRow(Rate r)
    {
        Rate = r;
        UnitName = DisplayNames.Unit(r.Unit);
        DateText = r.Date.ToString("dd.MM.yyyy", DisplayNames.Culture);
        ValueText = DisplayNames.Money(r.TryValue);
        SourceText = r.Source == RateSource.Manual ? "Elle" : "İnternet";
    }

    public Rate Rate { get; }

    public string UnitName { get; }

    public string DateText { get; }

    public string ValueText { get; }

    public string SourceText { get; }
}

/// <summary>
/// Her birimin en güncel kuru.
/// </summary>
public sealed class LatestRateRow
{
    public LatestRateRow(AssetUnit unit, Rate? rate)
    {
        Unit = unit;
        UnitName = DisplayNames.Unit(unit);
        ValueText = rate is null ? "kur yok" : DisplayNames.Money(rate.TryValue);
        ShortValueText = rate is null ? "—" : rate.TryValue.ToString("N2", DisplayNames.Culture);
        var today = DateOnly.FromDateTime(DateTime.Today);
        DateText = rate is null ? string.Empty
            : rate.Date == today ? "bugün"
            : rate.Date.ToString("dd.MM.yyyy", DisplayNames.Culture);
        SourceText = rate is null ? string.Empty : rate.Source == RateSource.Manual ? "elle" : "internet";
        DateBrush = RowStyle.Brush(rate is null ? "StatBad" : rate.Date == today ? "TextMuted" : "StatWarn");
    }

    public AssetUnit Unit { get; }

    public string UnitName { get; }

    public string ValueText { get; }

    public string ShortValueText { get; }

    public string DateText { get; }

    public string SourceText { get; }

    public Brush DateBrush { get; }
}

/// <summary>
/// Kurlar sekmesi: güncel kurlar, elle kur girişi, internetten güncelleme ve geçmiş.
/// </summary>
public sealed class RatesViewModel : ViewModelBase
{
    private readonly IRateService _rates;
    private readonly IDialogService _dialogs;
    private readonly AppState _state;

    private Option<AssetUnit> _unit = Choices.RateUnits[0];
    private DateTime? _date = DateTime.Today;
    private string _value = string.Empty;

    public RatesViewModel(IRateService rates, IDialogService dialogs, AppState state)
    {
        _rates = rates;
        _dialogs = dialogs;
        _state = state;

        SaveCommand = new AsyncRelayCommand(SaveAsync);
        RefreshOnlineCommand = new AsyncRelayCommand(RefreshOnlineAsync);
        DeleteCommand = new AsyncRelayCommand(p => DeleteAsync(p as RateRow));
        PickCommand = new RelayCommand(p =>
        {
            if (p is LatestRateRow row)
                Unit = Choices.RateUnits.First(u => u.Value == row.Unit);
        });
    }

    public ObservableCollection<LatestRateRow> Latest { get; } = new();

    /// <summary>
    /// Sol menünün altında her zaman görünen kurlar.
    /// </summary>
    public ObservableCollection<LatestRateRow> Pinned { get; } = new();

    public ObservableCollection<RateRow> History { get; } = new();

    public IReadOnlyList<Option<AssetUnit>> Units => Choices.RateUnits;

    public ICommand SaveCommand { get; }

    public ICommand RefreshOnlineCommand { get; }

    public ICommand DeleteCommand { get; }

    public ICommand PickCommand { get; }

    public Option<AssetUnit> Unit { get => _unit; set => SetProperty(ref _unit, value); }

    public DateTime? Date { get => _date; set => SetProperty(ref _date, value); }

    public string Value { get => _value; set => SetProperty(ref _value, value); }

    /// <summary>
    /// Kur listelerini yeniden yükler.
    /// </summary>
    public async Task RefreshAsync()
    {
        var all = await _rates.GetAllAsync();
        var latest = all.GroupBy(r => r.Unit).ToDictionary(g => g.Key, g => g.OrderByDescending(r => r.Date).First());

        DashboardViewModel.Replace(Latest, Choices.RateUnits.Select(u => new LatestRateRow(u.Value, latest.GetValueOrDefault(u.Value))));
        DashboardViewModel.Replace(Pinned, Latest.Where(r => r.Unit is AssetUnit.Usd or AssetUnit.Eur or AssetUnit.GramGold));
        DashboardViewModel.Replace(History, all.Take(500).Select(r => new RateRow(r)));
    }

    /// <summary>
    /// Kurları internetten çeker ve sonucu durum çubuğuna yazar.
    /// </summary>
    public async Task RefreshOnlineAsync()
    {
        _state.Status = "Kurlar internetten alınıyor…";
        var result = await _rates.RefreshOnlineAsync();

        _state.Status = result.Updated > 0
            ? $"{result.Updated} kur güncellendi ({string.Join(", ", result.Sources)})."
              + (result.SkippedManual > 0 ? $" Elle girilmiş {result.SkippedManual} kur korundu." : string.Empty)
              + (result.Errors.Count > 0 ? " Bazı kaynaklara ulaşılamadı." : string.Empty)
            : "Kurlar alınamadı: " + (result.Errors.Count > 0 ? string.Join(" | ", result.Errors) : "kaynak boş döndü.");

        await _state.NotifyDataChangedAsync();
    }

    private async Task SaveAsync()
    {
        try
        {
            if (Date is null || Date.Value.Year < 1990 || Date.Value > DateTime.Today.AddDays(1))
                throw new InvalidOperationException("Geçerli bir tarih seçin.");
            if (!NumberText.TryParse(Value, out var value))
                throw new InvalidOperationException("Kur değerini yazın (örnek: 51,25).");

            await _rates.SetAsync(Unit.Value, DateOnly.FromDateTime(Date.Value), value, RateSource.Manual);
            _state.Status = $"{Unit.Label} kuru kaydedildi: {DisplayNames.Money(value)}";
            Value = string.Empty;
            await _state.NotifyDataChangedAsync();
        }
        catch (InvalidOperationException ex)
        {
            _dialogs.Error(ex.Message);
        }
    }

    private async Task DeleteAsync(RateRow? row)
    {
        if (row is null)
            return;

        if (!_dialogs.Confirm($"{row.UnitName} için {row.DateText} tarihli {row.ValueText} kuru silinsin mi?"))
            return;

        await _rates.DeleteAsync(row.Rate.Id);
        _state.Status = "Kur kaydı silindi.";
        await _state.NotifyDataChangedAsync();
    }
}
