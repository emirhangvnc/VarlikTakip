using System.Collections.ObjectModel;
using System.Windows.Input;
using VarlikTakip.App.Services;
using VarlikTakip.Data.Entities;
using VarlikTakip.Data.Entities.Enums;
using VarlikTakip.Service.Assets;
using VarlikTakip.Service.Categories;
using VarlikTakip.Service.Common;
using VarlikTakip.Service.Movements;
using VarlikTakip.Service.Portfolio;
using VarlikTakip.Service.Templates;

namespace VarlikTakip.App.ViewModels;

/// <summary>
/// Şablon açılır listesindeki seçenek.
/// </summary>
public sealed record TemplateOption(RecurringTemplate? Template, string Label)
{
    public static readonly TemplateOption None = new(null, "— Şablon kullanma —");

    public override string ToString() => Label;
}

/// <summary>
/// Hareket ekleme/düzenleme penceresinin mantığı.
/// </summary>
public sealed class MovementEditorViewModel : ViewModelBase
{
    private static int? _lastSourceId;
    private static int? _lastTargetId;

    private readonly IAssetService _assetService;
    private readonly ICategoryService _categoryService;
    private readonly ITemplateService _templateService;
    private readonly IMovementService _movementService;
    private readonly IPortfolioService _portfolio;
    private readonly IDialogService _dialogs;

    private List<Category> _allCategories = new();
    private CategoryType _loadedCategoryType = CategoryType.Expense;
    private Ledger? _ledger;
    private Ledger? _fullLedger;
    private Movement? _original;
    private int _editId;
    private bool _syncing;

    private MovementType _type = MovementType.Expense;
    private DateTime? _date = DateTime.Today;
    private AssetOption? _source;
    private AssetOption? _target;
    private string _amountText = string.Empty;
    private string _targetAmountText = string.Empty;
    private string _priceText = string.Empty;
    private string _costPriceText = string.Empty;
    private string _feeText = string.Empty;
    private CategoryOption? _category = CategoryOption.None;
    private TemplateOption? _template = TemplateOption.None;
    private string _note = string.Empty;
    private string _errorText = string.Empty;
    private string? _templateFill;
    private bool _isSplit;

    public MovementEditorViewModel(
        IAssetService assetService,
        ICategoryService categoryService,
        ITemplateService templateService,
        IMovementService movementService,
        IPortfolioService portfolio,
        IDialogService dialogs)
    {
        _assetService = assetService;
        _categoryService = categoryService;
        _templateService = templateService;
        _movementService = movementService;
        _portfolio = portfolio;
        _dialogs = dialogs;

        SaveCommand = new AsyncRelayCommand(() => SaveAsync(closeAfter: true));
        SaveAndNewCommand = new AsyncRelayCommand(() => SaveAsync(closeAfter: false));
        AddCategoryCommand = new AsyncRelayCommand(AddCategoryAsync);
        AddSplitCommand = new RelayCommand(() => { AddSplitRow(); });
        RemoveSplitCommand = new RelayCommand(p => RemoveSplitRow(p as SplitRow));

        PropertyChanged += (_, e) =>
        {
            if (HasError && e.PropertyName is nameof(Type) or nameof(AmountText) or nameof(Source) or nameof(Target)
                or nameof(Date) or nameof(IsSplit) or nameof(SplitSummaryText) or nameof(PriceText) or nameof(TargetAmountText))
                ErrorText = string.Empty;
        };
    }

    public event Action? CloseRequested;

    public int SavedCount { get; private set; }

    public ObservableCollection<AssetOption> AssetOptions { get; } = new();

    public ObservableCollection<CategoryOption> CategoryOptions { get; } = new();

    public ObservableCollection<TemplateOption> TemplateOptions { get; } = new();

    public ObservableCollection<SplitRow> SplitRows { get; } = new();

    public ICommand SaveCommand { get; }

    public ICommand SaveAndNewCommand { get; }

    public ICommand AddCategoryCommand { get; }

    public ICommand AddSplitCommand { get; }

    public ICommand RemoveSplitCommand { get; }

    public MovementType Type
    {
        get => _type;
        set
        {
            if (!SetProperty(ref _type, value))
                return;

            ReloadCategoryOptions();
            if (value != MovementType.Expense)
                _template = TemplateOption.None;
            if (value == MovementType.Revaluation && Target is null)
                Target = AssetOptions.FirstOrDefault(a => a.Kind == AssetKind.Investment);
            RaiseAllChanged();
        }
    }

    public bool IsExpense { get => Type == MovementType.Expense; set { if (value) Type = MovementType.Expense; } }

    public bool IsIncome { get => Type == MovementType.Income; set { if (value) Type = MovementType.Income; } }

    public bool IsTransfer { get => Type == MovementType.Transfer; set { if (value) Type = MovementType.Transfer; } }

    public bool IsRevaluation { get => Type == MovementType.Revaluation; set { if (value) Type = MovementType.Revaluation; } }

    public bool IsOpening { get => Type == MovementType.Opening; set { if (value) Type = MovementType.Opening; } }

    public string Title => (_editId == 0 ? "Yeni " : "Düzenle · ") + (IsReconcile ? "bakiye eşitleme" : DisplayNames.MovementType(Type).ToLower(DisplayNames.Culture));

    public string TypeHint => Type switch
    {
        MovementType.Expense => "Harcama. Seçtiğin varlıktan düşer, aylık raporda gider olarak sayılır.",
        MovementType.Income => "Maaş, prim, kira geliri gibi dışarıdan gelen para. Varlığa eklenir, gelir olarak sayılır.",
        MovementType.Transfer => "Varlıklar arasında para taşıma: bankadan PPF'e ekleme, döviz/altın alma ya da bozdurma. Gelir, gider ya da getiri sayılmaz; varsa işlem ücreti ayrıca yazılır ve yalnızca o gider sayılır.",
        MovementType.Revaluation when IsReconcile => "Hesaptaki ya da cüzdandaki gerçek bakiyeyi yaz. Kayıtlı bakiyeyle arasındaki fark gider ya da gelir olarak kaydedilir; istersen kategorilere parçalayabilirsin.",
        MovementType.Revaluation => "PPF, fon gibi değeri kendiliğinden değişen varlığın şu anki toplamını gir. Önceki bakiyeyle arasındaki fark getiri olarak raporlanır.",
        MovementType.Opening => "Önceden sahip olduğun parayı programa ilk kez girmek için. Gelir sayılmaz.",
        _ => string.Empty
    };

    public DateTime? Date
    {
        get => _date;
        set
        {
            if (SetProperty(ref _date, value))
                RaiseHints();
        }
    }

    public AssetOption? Source
    {
        get => _source;
        set
        {
            if (!SetProperty(ref _source, value))
                return;

            if (_template?.Template is RecurringTemplate t && _templateFill is not null && _amountText == _templateFill)
            {
                FillTemplateAmount(t);
                OnPropertyChanged(nameof(AmountText));
            }

            RecalculateTarget();
            RaiseLayout();
        }
    }

    public AssetOption? Target
    {
        get => _target;
        set
        {
            if (!SetProperty(ref _target, value))
                return;
            RecalculateTarget();
            RaiseLayout();
        }
    }

    public string AmountText
    {
        get => _amountText;
        set
        {
            if (!SetProperty(ref _amountText, value))
                return;
            RecalculateTarget();
            RaiseHints();
        }
    }

    public string TargetAmountText
    {
        get => _targetAmountText;
        set
        {
            if (!SetProperty(ref _targetAmountText, value))
                return;
            RecalculatePrice();
            RaiseHints();
        }
    }

    public string PriceText
    {
        get => _priceText;
        set
        {
            if (!SetProperty(ref _priceText, value))
                return;
            RecalculateTarget();
            RaiseHints();
        }
    }

    public string CostPriceText
    {
        get => _costPriceText;
        set
        {
            if (SetProperty(ref _costPriceText, value))
                RaiseHints();
        }
    }

    public string FeeText
    {
        get => _feeText;
        set
        {
            if (SetProperty(ref _feeText, value))
                RaiseHints();
        }
    }

    public CategoryOption? Category { get => _category; set => SetProperty(ref _category, value); }

    public TemplateOption? Template
    {
        get => _template;
        set
        {
            if (SetProperty(ref _template, value) && _template?.Template is RecurringTemplate t && !_syncing)
                ApplyTemplate(t);
        }
    }

    public string Note { get => _note; set => SetProperty(ref _note, value); }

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

    public bool ShowSource => Type is MovementType.Expense or MovementType.Transfer;

    public bool ShowTarget => Type != MovementType.Expense;

    public bool ShowCategory => Type is MovementType.Expense or MovementType.Income or MovementType.Transfer || IsReconcile;

    public bool ShowFee => Type == MovementType.Transfer;

    public bool ShowCategoryRow => ShowSplitOption && !IsSplit;

    public bool ShowSplitOption => Type is MovementType.Expense or MovementType.Income || IsReconcile;

    public bool ShowSplit => ShowSplitOption && IsSplit;

    /// <summary>
    /// Nakit ve banka hesabında değer güncelleme getiri değil, gider ya da gelir olarak kaydedilir.
    /// </summary>
    public bool IsReconcile => Type == MovementType.Revaluation && Target?.Kind is AssetKind.Cash or AssetKind.Bank;

    /// <summary>
    /// Tutarın kategorilere bölünüp ayrı hareketler olarak kaydedilip kaydedilmeyeceği.
    /// </summary>
    public bool IsSplit
    {
        get => _isSplit;
        set
        {
            if (_isSplit == value)
                return;

            _isSplit = value;
            if (value)
            {
                SplitRows.Clear();
                AddSplitRow().Category = Category ?? CategoryOption.None;
                AddSplitRow();
            }
            else
            {
                var first = SplitRows.FirstOrDefault()?.Category;
                SplitRows.Clear();
                Category = first ?? CategoryOption.None;
            }

            OnPropertyChanged();
            OnPropertyChanged(nameof(ShowSplit));
            OnPropertyChanged(nameof(ShowCategoryRow));
            OnPropertyChanged(nameof(SplitSummaryText));
        }
    }

    public string CategoryLabel => Type == MovementType.Transfer ? "Ücretin kategorisi · isteğe bağlı" : "Kategori";

    public string FeeLabel => $"İşlem ücreti ({Symbol(Source)}) · isteğe bağlı";

    public bool ShowTemplate => Type == MovementType.Expense && TemplateOptions.Count > 1;

    public bool ShowCrossUnit => Type == MovementType.Transfer && Source is not null && Target is not null && Source.Unit != Target.Unit;

    public bool ShowCostPrice => Type is MovementType.Opening or MovementType.Income && Target is not null && Target.Unit != AssetUnit.Try;

    public bool ShowSaveAndNew => _editId == 0;

    public string SourceLabel => "Nereden (paranın çıktığı varlık)";

    public string TargetLabel => Type switch
    {
        MovementType.Revaluation => "Güncellenecek varlık",
        MovementType.Transfer => "Nereye (paranın girdiği varlık)",
        _ => "Hangi varlığa"
    };

    public string AmountLabel => Type switch
    {
        MovementType.Transfer => ShowCrossUnit ? "Çıkan miktar" : "Tutar",
        MovementType.Revaluation => IsReconcile ? "Gerçek bakiye" : "Yeni toplam değer",
        MovementType.Opening => "Şu anki miktar",
        _ => "Tutar"
    };

    public string AmountUnit => Symbol(Type is MovementType.Expense or MovementType.Transfer ? Source : Target);

    public string TargetUnit => Symbol(Target);

    public string PriceLabel
    {
        get
        {
            if (!ShowCrossUnit)
                return string.Empty;
            if (Source!.Unit == AssetUnit.Try)
                return $"Kaçtan aldın? (1 {Symbol(Target)} = ? TL)";
            if (Target!.Unit == AssetUnit.Try)
                return $"Kaçtan sattın? (1 {Symbol(Source)} = ? TL)";
            return $"Çevrim oranı (1 {Symbol(Source)} = ? {Symbol(Target)})";
        }
    }

    public string FeeSummaryText
    {
        get
        {
            if (!ShowFee || !NumberText.TryParse(FeeText, out var fee) || fee <= 0)
                return "EFT/havale masrafı gibi; kaynaktan ayrıca düşer ve gider olarak raporlanır.";
            if (!NumberText.TryParse(AmountText, out var amount))
                return "Ücret gider olarak raporlanır.";
            var unit = Source?.Unit ?? AssetUnit.Try;
            return $"Kaynaktan toplam çıkacak: {DisplayNames.Quantity(amount + fee, unit)}  (ücret {DisplayNames.Quantity(fee, unit)} gider sayılır)";
        }
    }

    public string CostPriceLabel => $"Alış fiyatı (1 {Symbol(Target)} = ? TL) · isteğe bağlı";

    public string SourceBalanceText => BalanceText(Source);

    public string TargetBalanceText => Type is MovementType.Revaluation ? string.Empty : BalanceText(Target);

    public string RevaluationText
    {
        get
        {
            if (Type != MovementType.Revaluation || Target?.Id is null || _ledger is null)
                return string.Empty;

            var before = BalanceBefore;
            var text = (IsReconcile ? "Kayıtlı bakiye: " : "Önceki bakiye: ") + DisplayNames.Quantity(before, Target.Unit);
            if (Difference is not decimal delta)
                return text;

            if (IsReconcile)
            {
                return delta == 0
                    ? $"{text}   →   Fark yok, bakiye zaten doğru."
                    : $"{text}   →   Fark: {DisplayNames.Quantity(Math.Abs(delta), Target.Unit)} {(delta < 0 ? "gider" : "gelir")} olarak kaydedilecek.";
            }

            var pct = before > 0 ? Math.Round(delta / before * 100m, 2) : (decimal?)null;
            var deltaText = Target.Unit == AssetUnit.Try
                ? DisplayNames.SignedMoney(delta)
                : (delta >= 0 ? "+" : "−") + DisplayNames.Quantity(Math.Abs(delta), Target.Unit);
            return $"{text}   →   Fark: {deltaText} ({DisplayNames.Percent(pct)})";
        }
    }

    public string SplitSummaryText
    {
        get
        {
            if (!ShowSplit)
                return string.Empty;
            if (SplitTotal is not > 0)
                return "Önce yukarıdaki tutarı yaz.";

            var total = SplitTotal.Value;
            var unit = (Type == MovementType.Expense ? Source : Target)?.Unit ?? AssetUnit.Try;
            var remaining = total - SplitRows.Sum(r => r.Amount);
            var blanks = SplitRows.Count(r => r.IsBlank);

            if (remaining < 0)
                return $"Parçalar toplamı {DisplayNames.Quantity(-remaining, unit)} aşıyor.";
            if (remaining == 0)
                return $"{DisplayNames.Quantity(total, unit)} tamamen dağıtıldı.";
            return blanks == 1
                ? $"Kalan {DisplayNames.Quantity(remaining, unit)}, tutarı boş bırakılan parçaya yazılacak."
                : $"Dağıtılacak kalan: {DisplayNames.Quantity(remaining, unit)}";
        }
    }

    public string CostPreviewText
    {
        get
        {
            if (!ShowCostPrice)
                return string.Empty;
            if (NumberText.TryParse(AmountText, out var q) && NumberText.TryParse(CostPriceText, out var p))
                return "Maliyet: " + DisplayNames.Money(q * p);
            var rate = _ledger?.Rates.Get(Target!.Unit, SelectedDate) ?? 0;
            return rate > 0
                ? $"Boş bırakırsan o günün kuru ({DisplayNames.Money(rate)}) kullanılır."
                : "Bu birim için henüz kur yok; alış fiyatını yazman önerilir.";
        }
    }

    public string MarketRateText
    {
        get
        {
            if (!ShowCrossUnit || _ledger is null)
                return string.Empty;
            var unit = Source!.Unit == AssetUnit.Try ? Target!.Unit : Source.Unit;
            var rate = _ledger.Rates.Get(unit, SelectedDate);
            return rate > 0 ? $"Kayıtlı kur: 1 {DisplayNames.Symbol(unit)} = {DisplayNames.Money(rate)}" : string.Empty;
        }
    }

    private DateOnly SelectedDate => DateOnly.FromDateTime(Date ?? DateTime.Today);

    /// <summary>
    /// Değeri güncellenen varlığın bu kayıttan önceki bakiyesi.
    /// </summary>
    private decimal BalanceBefore => Target?.Id is int id && _ledger is not null
        ? _ledger.QuantityBefore(id, SelectedDate, _editId == 0 ? null : _editId)
        : 0;

    private decimal? Difference => NumberText.TryParse(AmountText, out var now) ? now - BalanceBefore : null;

    /// <summary>
    /// Kaydedilecek hareketin türü; bakiye eşitlemede farkın yönüne göre gider ya da gelirdir.
    /// </summary>
    private MovementType EffectiveType => !IsReconcile ? Type
        : Difference > 0 ? MovementType.Income : MovementType.Expense;

    private CategoryType WantedCategoryType => EffectiveType == MovementType.Income ? CategoryType.Income : CategoryType.Expense;

    private decimal? SplitTotal => IsReconcile
        ? (Difference is decimal d ? Math.Abs(d) : null)
        : NumberText.TryParse(AmountText, out var amount) ? amount : null;

    /// <summary>
    /// Listeleri yükler ve isteğe göre alanları doldurur.
    /// </summary>
    public async Task InitializeAsync(MovementEditorRequest request)
    {
        var existing = request.Existing;
        _editId = existing?.Id ?? 0;
        _original = _editId == 0 ? null : existing;

        var assets = await _assetService.GetAllAsync(includeArchived: true);
        var usedIds = new[] { existing?.SourceAssetId, existing?.TargetAssetId };
        foreach (var a in assets.Where(a => !a.IsArchived || usedIds.Contains(a.Id)))
            AssetOptions.Add(AssetOption.From(a));

        _allCategories = await _categoryService.GetAllAsync(includeArchived: true);

        TemplateOptions.Add(TemplateOption.None);
        foreach (var t in await _templateService.GetAllAsync())
        {
            if (t.IsActive || t.Id == existing?.TemplateId || t.Id == request.Template?.Id)
                TemplateOptions.Add(new TemplateOption(t, $"{t.Name}  ·  {DisplayNames.Money(t.Amount)}"));
        }

        await LoadLedgerAsync();

        _type = request.Type;
        ReloadCategoryOptions(existing?.CategoryId);

        if (existing is not null)
            Fill(existing);
        else
            Defaults(request);

        if (WantedCategoryType != _loadedCategoryType)
            ReloadCategoryOptions();
        RaiseAllChanged();
    }

    private void Fill(Movement m)
    {
        _syncing = true;
        _date = m.Date.ToDateTime(TimeOnly.MinValue);
        _source = AssetOptions.FirstOrDefault(a => a.Id == m.SourceAssetId);
        _target = AssetOptions.FirstOrDefault(a => a.Id == m.TargetAssetId);
        _amountText = NumberText.ForInput(m.Amount);
        _targetAmountText = NumberText.ForInput(m.TargetAmount);
        _category = CategoryOptions.FirstOrDefault(c => c.Id == m.CategoryId) ?? CategoryOption.None;
        _template = TemplateOptions.FirstOrDefault(t => t.Template?.Id == m.TemplateId) ?? TemplateOption.None;
        _note = m.Note ?? string.Empty;
        _feeText = NumberText.ForInput(m.Fee);

        if (m.CostTry is decimal cost && m.Amount > 0)
            _costPriceText = NumberText.ForInput(cost / m.Amount);

        _syncing = false;
        RecalculatePrice();
    }

    private void Defaults(MovementEditorRequest request)
    {
        AssetOption? Find(int? id) => id is null ? null : AssetOptions.FirstOrDefault(a => a.Id == id);

        _source = Find(request.AssetId) ?? Find(_lastSourceId) ?? AssetOptions.FirstOrDefault(a => a.Kind == AssetKind.Cash) ?? AssetOptions.FirstOrDefault();

        _target = Type switch
        {
            MovementType.Revaluation => Find(request.AssetId) ?? AssetOptions.FirstOrDefault(a => a.Kind == AssetKind.Investment),
            MovementType.Transfer => Find(_lastTargetId is int t && t != _source?.Id ? t : null) ?? AssetOptions.FirstOrDefault(a => a.Id != _source?.Id),
            _ => Find(request.AssetId) ?? Find(_lastTargetId) ?? AssetOptions.FirstOrDefault(a => a.Kind == AssetKind.Bank) ?? AssetOptions.FirstOrDefault()
        };

        if (request.Template is RecurringTemplate template)
        {
            _template = TemplateOptions.FirstOrDefault(t => t.Template?.Id == template.Id) ?? TemplateOption.None;
            ApplyTemplate(template);
        }
    }

    private void ApplyTemplate(RecurringTemplate t)
    {
        if (t.AssetId is int assetId)
            _source = AssetOptions.FirstOrDefault(a => a.Id == assetId);
        FillTemplateAmount(t);
        if (t.CategoryId is int categoryId && CategoryOptions.FirstOrDefault(c => c.Id == categoryId) is CategoryOption category)
            _category = category;
        if (string.IsNullOrWhiteSpace(_note))
            _note = t.Name;
        RaiseAllChanged();
    }

    /// <summary>
    /// Şablon tutarı TL'dir; ödeme döviz/altın varlığından yapılıyorsa o günün kuruyla çevrilir. Kur yoksa boş bırakılır.
    /// </summary>
    private void FillTemplateAmount(RecurringTemplate t)
    {
        var rate = _ledger?.Rates.Get(Source?.Unit ?? AssetUnit.Try, SelectedDate) ?? 1m;
        _templateFill = rate > 0 ? NumberText.ForInput(t.Amount / rate, Source is null || Source.Unit == AssetUnit.Try ? 2 : 4) : string.Empty;
        _amountText = _templateFill;
    }

    private async Task LoadLedgerAsync()
    {
        _fullLedger = await _portfolio.LoadLedgerAsync();
        _ledger = _editId == 0
            ? _fullLedger
            : new Ledger(_fullLedger.Assets.Values, _fullLedger.Movements.Where(m => m.Id != _editId), _fullLedger.Rates);
    }

    private void ReloadCategoryOptions(int? keepId = null)
    {
        var wanted = WantedCategoryType;
        var selectedId = keepId ?? _category?.Id;
        var rowIds = SplitRows.Select(r => r.Category?.Id).ToList();

        _loadedCategoryType = wanted;
        CategoryOptions.Clear();
        CategoryOptions.Add(CategoryOption.None);
        foreach (var c in _allCategories.Where(c => c.Type == wanted && (!c.IsArchived || c.Id == selectedId || rowIds.Contains(c.Id))))
            CategoryOptions.Add(new CategoryOption(c.Id, c.Name, c.Type));

        CategoryOption Find(int? id) => CategoryOptions.FirstOrDefault(c => c.Id == id) ?? CategoryOption.None;

        _category = Find(selectedId);
        OnPropertyChanged(nameof(Category));
        for (var i = 0; i < rowIds.Count; i++)
            SplitRows[i].Category = Find(rowIds[i]);
    }

    private async Task AddCategoryAsync()
    {
        var type = WantedCategoryType;
        var name = _dialogs.Prompt("Yeni kategori", $"{DisplayNames.CategoryType(type)} kategorisinin adı:");
        if (string.IsNullOrWhiteSpace(name))
            return;

        try
        {
            await _categoryService.SaveAsync(new Category { Name = name, Type = type });
            _allCategories = await _categoryService.GetAllAsync(includeArchived: true);
            var created = _allCategories.First(c => c.Type == type && c.Name == name.Trim());

            if (!ShowSplit)
            {
                ReloadCategoryOptions(created.Id);
                return;
            }

            ReloadCategoryOptions();
            if (SplitRows.FirstOrDefault(r => r.Category?.Id is null) is SplitRow row)
                row.Category = CategoryOptions.First(c => c.Id == created.Id);
        }
        catch (InvalidOperationException ex)
        {
            _dialogs.Error(ex.Message);
        }
    }

    private SplitRow AddSplitRow()
    {
        var row = new SplitRow(() => OnPropertyChanged(nameof(SplitSummaryText)));
        SplitRows.Add(row);
        OnPropertyChanged(nameof(SplitSummaryText));
        return row;
    }

    private void RemoveSplitRow(SplitRow? row)
    {
        if (row is null)
            return;

        SplitRows.Remove(row);
        if (SplitRows.Count < 2)
            IsSplit = false;
        OnPropertyChanged(nameof(SplitSummaryText));
    }

    private async Task SaveAsync(bool closeAfter)
    {
        ErrorText = string.Empty;

        try
        {
            if (Date is null)
                throw new InvalidOperationException("Tarih seçin.");
            if (Date.Value.Year < 1990 || Date.Value > DateTime.Today.AddYears(5))
                throw new InvalidOperationException($"Tarih geçersiz görünüyor: {Date.Value:dd.MM.yyyy}");
            if (!NumberText.TryParse(AmountText, out var amount))
                throw new InvalidOperationException($"\"{AmountLabel}\" alanına bir sayı yazın.");

            var type = Type;
            var source = ShowSource ? Source?.Id : null;
            var target = ShowTarget ? Target?.Id : null;
            var note = Note;

            if (IsReconcile)
            {
                if (amount < 0)
                    throw new InvalidOperationException("Yeni bakiye negatif olamaz.");

                var difference = Difference ?? 0;
                if (difference == 0)
                    throw new InvalidOperationException("Bakiye zaten bu tutarda; kaydedilecek fark yok.");

                type = EffectiveType;
                amount = Math.Abs(difference);
                (source, target) = type == MovementType.Expense ? (target, (int?)null) : (null, target);
                if (string.IsNullOrWhiteSpace(note))
                    note = "Bakiye eşitleme";
            }

            decimal? targetAmount = ShowCrossUnit ? NumberText.ParseOptional(TargetAmountText, "Giren miktar") : null;
            var price = ShowCostPrice ? NumberText.ParseOptional(CostPriceText, "Alış fiyatı") : null;
            decimal? fee = ShowFee ? NumberText.ParseOptional(FeeText, "İşlem ücreti") : null;

            Movement Build(int id, decimal value, int? categoryId, string text) => new()
            {
                Id = id,
                Date = SelectedDate,
                Type = type,
                SourceAssetId = source,
                TargetAssetId = target,
                Amount = value,
                TargetAmount = targetAmount,
                CostTry = price is decimal p ? Math.Round(value * p, 2) : null,
                Fee = fee,
                CategoryId = categoryId,
                TemplateId = Type == MovementType.Expense ? Template?.Template?.Id : null,
                Note = text
            };

            var whole = Build(_editId, amount, ShowCategory ? Category?.Id : null, note);
            var parts = ShowSplit
                ? SplitRow.Distribute(SplitRows, amount)
                    .Select((x, i) => Build(i == 0 ? _editId : 0, x.Amount, x.Row.Category?.Id, string.IsNullOrWhiteSpace(x.Row.Note) ? note : x.Row.Note))
                    .ToList()
                : [whole];

            var order = IsReconcile ? RevaluationOrder.Keep : AskRevaluationOrder(whole);
            if (!IsReconcile && !ConfirmNegativeBalance(whole, order))
                return;

            await _movementService.SaveAsync(parts, order);
            SavedCount++;
            if (ShowSource)
                _lastSourceId = Source?.Id;
            if (ShowTarget && Type != MovementType.Revaluation)
                _lastTargetId = Target?.Id;

            if (closeAfter)
            {
                CloseRequested?.Invoke();
                return;
            }

            _editId = 0;
            _original = null;
            _syncing = true;
            _amountText = string.Empty;
            _targetAmountText = string.Empty;
            _priceText = string.Empty;
            _costPriceText = string.Empty;
            _feeText = string.Empty;
            _note = string.Empty;
            _template = TemplateOption.None;
            _templateFill = null;
            _isSplit = false;
            SplitRows.Clear();
            _syncing = false;
            await LoadLedgerAsync();
            if (WantedCategoryType != _loadedCategoryType)
                ReloadCategoryOptions();
            RaiseAllChanged();
        }
        catch (InvalidOperationException ex)
        {
            ErrorText = ex.Message;
        }
    }

    /// <summary>
    /// Aynı gün değeri girilmiş bir varlığa hareket ekleniyorsa, paranın o değere dahil olup olmadığını sorar.
    /// </summary>
    private RevaluationOrder AskRevaluationOrder(Movement m)
    {
        if (_ledger is null || m.Type == MovementType.Revaluation)
            return RevaluationOrder.Keep;

        if (_original is not null && _original.Date == m.Date
            && _original.SourceAssetId == m.SourceAssetId && _original.TargetAssetId == m.TargetAssetId)
            return RevaluationOrder.Keep;

        var values = _ledger.Movements
            .Where(x => x.Type == MovementType.Revaluation && x.Date == m.Date
                        && x.TargetAssetId is int id && (id == m.SourceAssetId || id == m.TargetAssetId))
            .GroupBy(x => x.TargetAssetId!.Value)
            .Select(g => g.Last())
            .Select(x => $"{_ledger.Assets[x.TargetAssetId!.Value].Name}: {DisplayNames.Quantity(x.Amount, _ledger.Assets[x.TargetAssetId.Value].Unit)}")
            .ToList();
        if (values.Count == 0)
            return RevaluationOrder.Keep;

        return _dialogs.Confirm(
            $"{m.Date:dd.MM.yyyy} için güncel değer daha önce girilmiş:\n{string.Join("\n", values)}\n\n"
            + "Şimdi kaydettiğin hareket bu değere zaten dahil miydi?\n\n"
            + "Evet: girdiğin değer olduğu gibi kalır.\nHayır: hareket değerin üzerine ayrıca işlenir.",
            "Aynı gün değer güncellemesi var")
            ? RevaluationOrder.Before
            : RevaluationOrder.After;
    }

    /// <summary>
    /// Hareket bir varlığı eksiye düşürüyorsa onay ister.
    /// </summary>
    private bool ConfirmNegativeBalance(Movement m, RevaluationOrder order)
    {
        if (_ledger is null || _fullLedger is null || m.Type == MovementType.Revaluation)
            return true;

        var simulated = new Movement
        {
            Id = order switch
            {
                RevaluationOrder.Before => 0,
                RevaluationOrder.After => int.MaxValue,
                _ => _editId == 0 ? int.MaxValue : _editId
            },
            Date = m.Date,
            Type = m.Type,
            SourceAssetId = m.SourceAssetId,
            TargetAssetId = m.TargetAssetId,
            Amount = m.Amount,
            TargetAmount = m.TargetAmount,
            Fee = m.Fee
        };
        var after = new Ledger(_ledger.Assets.Values, _ledger.Movements.Append(simulated), _ledger.Rates);

        var today = DateOnly.FromDateTime(DateTime.Today);
        foreach (var date in new[] { m.Date, today }.Where(d => d >= m.Date).Distinct())
        {
            var positions = after.PositionsAt(date);
            var current = _fullLedger.PositionsAt(date);
            foreach (var id in new[] { m.SourceAssetId, m.TargetAssetId }.OfType<int>())
            {
                if (!positions.TryGetValue(id, out var position) || position.Quantity >= 0 || position.Quantity >= current[id].Quantity)
                    continue;

                var asset = after.Assets[id];
                return _dialogs.Confirm(
                    $"{asset.Name} eksiye düşüyor: {date:dd.MM.yyyy} bakiyesi {DisplayNames.Quantity(position.Quantity, asset.Unit)} olacak.\n\nYine de kaydedilsin mi?",
                    "Bakiye yetersiz");
            }
        }

        return true;
    }

    private void RecalculateTarget()
    {
        if (_syncing || !ShowCrossUnit)
            return;
        if (!NumberText.TryParse(_amountText, out var amount) || !NumberText.TryParse(_priceText, out var price) || price <= 0)
            return;

        var target = Source!.Unit == AssetUnit.Try ? amount / price : amount * price;
        _syncing = true;
        _targetAmountText = NumberText.ForInput(target, Target!.Unit == AssetUnit.Try ? 2 : 4);
        _syncing = false;
        OnPropertyChanged(nameof(TargetAmountText));
    }

    private void RecalculatePrice()
    {
        if (_syncing || !ShowCrossUnit)
            return;
        if (!NumberText.TryParse(_amountText, out var amount) || !NumberText.TryParse(_targetAmountText, out var target) || amount <= 0 || target <= 0)
            return;

        var price = Source!.Unit == AssetUnit.Try ? amount / target : target / amount;
        _syncing = true;
        _priceText = NumberText.ForInput(price, 4);
        _syncing = false;
        OnPropertyChanged(nameof(PriceText));
    }

    private Position Position(int assetId)
        => _ledger?.PositionsAt(SelectedDate).GetValueOrDefault(assetId) ?? new Position();

    private string BalanceText(AssetOption? asset)
    {
        if (asset?.Id is not int id || _ledger is null)
            return string.Empty;
        var balance = Position(id).Quantity;
        return $"O tarihteki bakiye: {DisplayNames.Quantity(balance, asset.Unit)}";
    }

    private static string Symbol(AssetOption? asset) => asset is null ? string.Empty : DisplayNames.Symbol(asset.Unit);

    private void RaiseLayout()
    {
        OnPropertyChanged(nameof(Title));
        OnPropertyChanged(nameof(TypeHint));
        OnPropertyChanged(nameof(ShowCrossUnit));
        OnPropertyChanged(nameof(ShowCostPrice));
        OnPropertyChanged(nameof(ShowCategoryRow));
        OnPropertyChanged(nameof(ShowSplitOption));
        OnPropertyChanged(nameof(ShowSplit));
        OnPropertyChanged(nameof(AmountLabel));
        OnPropertyChanged(nameof(AmountUnit));
        OnPropertyChanged(nameof(TargetLabel));
        OnPropertyChanged(nameof(TargetUnit));
        OnPropertyChanged(nameof(PriceLabel));
        OnPropertyChanged(nameof(CostPriceLabel));
        OnPropertyChanged(nameof(FeeLabel));
        RaiseHints();
    }

    private void RaiseHints()
    {
        if (!_syncing && WantedCategoryType != _loadedCategoryType)
            ReloadCategoryOptions();

        OnPropertyChanged(nameof(SourceBalanceText));
        OnPropertyChanged(nameof(TargetBalanceText));
        OnPropertyChanged(nameof(RevaluationText));
        OnPropertyChanged(nameof(CostPreviewText));
        OnPropertyChanged(nameof(MarketRateText));
        OnPropertyChanged(nameof(FeeSummaryText));
        OnPropertyChanged(nameof(SplitSummaryText));
    }
}
