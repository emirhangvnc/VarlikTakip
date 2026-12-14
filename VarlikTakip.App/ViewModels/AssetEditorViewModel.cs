using System.Windows.Input;
using VarlikTakip.App.Services;
using VarlikTakip.Data.Entities;
using VarlikTakip.Data.Entities.Enums;
using VarlikTakip.Service.Assets;
using VarlikTakip.Service.Common;
using VarlikTakip.Service.Movements;
using VarlikTakip.Service.Portfolio;

namespace VarlikTakip.App.ViewModels;

/// <summary>
/// Varlık ekleme/düzenleme penceresinin mantığı. Yeni varlıkta açılış bakiyesi de girilebilir.
/// </summary>
public sealed class AssetEditorViewModel : ViewModelBase
{
    private readonly IAssetService _assets;
    private readonly IMovementService _movements;
    private readonly IPortfolioService _portfolio;

    private Asset? _existing;
    private bool _hasMovements;
    private string _name = string.Empty;
    private Option<AssetKind> _kind = Choices.Kinds.First(k => k.Value == AssetKind.Cash);
    private Option<AssetUnit> _unit = Choices.Units.First(u => u.Value == AssetUnit.Try);
    private string _note = string.Empty;
    private string _openingAmount = string.Empty;
    private DateTime? _openingDate = DateTime.Today;
    private string _openingPrice = string.Empty;
    private string _errorText = string.Empty;

    public AssetEditorViewModel(IAssetService assets, IMovementService movements, IPortfolioService portfolio)
    {
        _assets = assets;
        _movements = movements;
        _portfolio = portfolio;
        SaveCommand = new AsyncRelayCommand(SaveAsync);
    }

    public event Action? CloseRequested;

    public ICommand SaveCommand { get; }

    public IReadOnlyList<Option<AssetKind>> Kinds => Choices.Kinds;

    public IReadOnlyList<Option<AssetUnit>> Units => Choices.Units;

    public bool IsNew => _existing is null;

    public string Title => IsNew ? "Yeni varlık" : "Varlığı düzenle";

    public string Name { get => _name; set => SetProperty(ref _name, value); }

    public Option<AssetKind> Kind
    {
        get => _kind;
        set
        {
            if (!SetProperty(ref _kind, value) || !IsNew)
                return;

            Unit = value.Value switch
            {
                AssetKind.Gold => Choices.Units.First(u => u.Value == AssetUnit.GramGold),
                AssetKind.Currency => Choices.Units.First(u => u.Value == AssetUnit.Usd),
                _ => Choices.Units.First(u => u.Value == AssetUnit.Try)
            };
            OnPropertyChanged(nameof(KindHint));
        }
    }

    public Option<AssetUnit> Unit
    {
        get => _unit;
        set
        {
            if (SetProperty(ref _unit, value))
            {
                OnPropertyChanged(nameof(UnitSymbol));
                OnPropertyChanged(nameof(ShowOpeningPrice));
                OnPropertyChanged(nameof(OpeningPriceLabel));
            }
        }
    }

    public bool CanChangeUnit => !_hasMovements;

    public string UnitLockedHint => _hasMovements ? "Hareketi olduğu için birim değiştirilemez." : string.Empty;

    public string UnitSymbol => DisplayNames.Symbol(Unit.Value);

    public string KindHint => Kind.Value switch
    {
        AssetKind.Cash => "Cüzdandaki nakit para.",
        AssetKind.Bank => "Vadesiz hesap, kredi kartı olmayan banka bakiyesi.",
        AssetKind.Investment => "PPF, fon, vadeli hesap, BES gibi değeri kendiliğinden değişen varlıklar. Değerini zaman zaman \"Değer güncelle\" ile girersin.",
        AssetKind.Gold => "Fiziki ya da hesaptaki altın. Miktarı gram/adet olarak tutulur, TL değeri kurla hesaplanır.",
        AssetKind.Currency => "Dolar, euro gibi döviz. Miktarı döviz cinsinden tutulur, TL değeri kurla hesaplanır.",
        _ => "Diğer varlıklar."
    };

    public string Note { get => _note; set => SetProperty(ref _note, value); }

    public string OpeningAmount { get => _openingAmount; set => SetProperty(ref _openingAmount, value); }

    public DateTime? OpeningDate { get => _openingDate; set => SetProperty(ref _openingDate, value); }

    public string OpeningPrice { get => _openingPrice; set => SetProperty(ref _openingPrice, value); }

    public bool ShowOpeningPrice => IsNew && Unit.Value != AssetUnit.Try;

    public string OpeningPriceLabel => $"Alış fiyatı (1 {UnitSymbol} = ? TL) · isteğe bağlı";

    public string BalanceText { get; private set; } = string.Empty;

    public string ErrorText
    {
        get => _errorText;
        private set
        {
            if (SetProperty(ref _errorText, value))
                OnPropertyChanged(nameof(HasError));
        }
    }

    public bool HasError => !string.IsNullOrEmpty(ErrorText);

    /// <summary>
    /// Var olan varlığın bilgilerini forma doldurur.
    /// </summary>
    public async Task InitializeAsync(Asset? asset)
    {
        _existing = asset;
        if (asset is null)
            return;

        _name = asset.Name;
        _kind = Choices.Kinds.First(k => k.Value == asset.Kind);
        _unit = Choices.Units.First(u => u.Value == asset.Unit);
        _note = asset.Note ?? string.Empty;

        var ledger = await _portfolio.LoadLedgerAsync();
        _hasMovements = ledger.Movements.Any(m => m.SourceAssetId == asset.Id || m.TargetAssetId == asset.Id);
        var position = ledger.PositionsAt(DateOnly.FromDateTime(DateTime.Today)).GetValueOrDefault(asset.Id);
        BalanceText = "Güncel bakiye: " + DisplayNames.Quantity(position?.Quantity ?? 0, asset.Unit)
                      + ". Bakiyeyi değiştirmek için gelir/gider/transfer ya da değer güncelleme gir.";

        RaiseAllChanged();
    }

    private async Task SaveAsync()
    {
        ErrorText = string.Empty;

        try
        {
            var opening = IsNew ? NumberText.ParseOptional(OpeningAmount, "Açılış bakiyesi") : null;
            var price = ShowOpeningPrice ? NumberText.ParseOptional(OpeningPrice, "Alış fiyatı") : null;
            if (opening is < 0)
                throw new InvalidOperationException("Açılış bakiyesi negatif olamaz.");
            if (opening is > 0 && OpeningDate is null)
                throw new InvalidOperationException("Açılış tarihini seçin.");
            if (opening is > 0 && (OpeningDate!.Value.Year < 1990 || OpeningDate.Value > DateTime.Today.AddYears(5)))
                throw new InvalidOperationException($"Açılış tarihi geçersiz görünüyor: {OpeningDate.Value:dd.MM.yyyy}");

            var asset = new Asset
            {
                Id = _existing?.Id ?? 0,
                Name = Name,
                Kind = Kind.Value,
                Unit = Unit.Value,
                Note = string.IsNullOrWhiteSpace(Note) ? null : Note.Trim(),
                SortOrder = _existing?.SortOrder ?? 0,
                IsArchived = _existing?.IsArchived ?? false,
                CreatedAt = _existing?.CreatedAt ?? DateTime.Now
            };

            await _assets.SaveAsync(asset);

            if (opening is > 0)
            {
                await _movements.SaveAsync(new Movement
                {
                    Type = MovementType.Opening,
                    Date = DateOnly.FromDateTime(OpeningDate!.Value),
                    TargetAssetId = asset.Id,
                    Amount = opening.Value,
                    CostTry = price is > 0 ? Math.Round(opening.Value * price.Value, 2) : null,
                    Note = "Açılış bakiyesi"
                });
            }

            CloseRequested?.Invoke();
        }
        catch (InvalidOperationException ex)
        {
            ErrorText = ex.Message;
        }
    }
}
