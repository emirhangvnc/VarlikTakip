using System.Collections.ObjectModel;
using System.Windows.Input;
using VarlikTakip.App.Services;
using VarlikTakip.Data.Entities;
using VarlikTakip.Data.Entities.Enums;
using VarlikTakip.Service.Assets;
using VarlikTakip.Service.Categories;
using VarlikTakip.Service.Common;
using VarlikTakip.Service.Templates;

namespace VarlikTakip.App.ViewModels;

/// <summary>
/// Kategori listesindeki satır.
/// </summary>
public sealed class CategoryRow
{
    public CategoryRow(Category c)
    {
        Category = c;
        BudgetText = c.MonthlyBudget is decimal b ? DisplayNames.Money(b) : string.Empty;
    }

    public Category Category { get; }

    public string Name => Category.Name + (Category.IsArchived ? "  (arşiv)" : string.Empty);

    public bool IsArchived => Category.IsArchived;

    public string TypeName => DisplayNames.CategoryType(Category.Type);

    public string BudgetText { get; }
}

/// <summary>
/// Şablon listesindeki satır.
/// </summary>
public sealed class TemplateRow
{
    public TemplateRow(RecurringTemplate t)
    {
        Template = t;
        AmountText = DisplayNames.Money(t.Amount);
    }

    public RecurringTemplate Template { get; }

    public string Name => Template.Name;

    public string AmountText { get; }

    public string DetailText => string.Join("  ·  ",
        new[] { Template.IsActive ? null : "Pasif", Template.Category?.Name, Template.Asset?.Name }.Where(x => !string.IsNullOrEmpty(x)));
}

/// <summary>
/// Kategoriler ve şablonlar sekmesi.
/// </summary>
public sealed class CategoriesViewModel : ViewModelBase
{
    private readonly ICategoryService _categories;
    private readonly ITemplateService _templates;
    private readonly IAssetService _assets;
    private readonly IDialogService _dialogs;
    private readonly AppState _state;

    private int _editingCategoryId;
    private bool _editingCategoryArchived;
    private string _categoryName = string.Empty;
    private Option<CategoryType> _categoryType = Choices.CategoryTypes[0];
    private string _categoryBudget = string.Empty;
    private bool _showArchived;

    private int _editingTemplateId;
    private string _templateName = string.Empty;
    private string _templateAmount = string.Empty;
    private string _templateDay = "1";
    private AssetOption? _templateAsset = AssetOption.None;
    private CategoryOption? _templateCategory = CategoryOption.None;
    private bool _templateActive = true;

    public CategoriesViewModel(ICategoryService categories, ITemplateService templates, IAssetService assets, IDialogService dialogs, AppState state)
    {
        _categories = categories;
        _templates = templates;
        _assets = assets;
        _dialogs = dialogs;
        _state = state;

        SaveCategoryCommand = new AsyncRelayCommand(SaveCategoryAsync);
        EditCategoryCommand = new RelayCommand(p => EditCategory(p as CategoryRow));
        DeleteCategoryCommand = new AsyncRelayCommand(p => DeleteCategoryAsync(p as CategoryRow));
        RestoreCategoryCommand = new AsyncRelayCommand(p => RestoreCategoryAsync(p as CategoryRow));
        CancelCategoryCommand = new RelayCommand(ResetCategoryForm);

        SaveTemplateCommand = new AsyncRelayCommand(SaveTemplateAsync);
        EditTemplateCommand = new RelayCommand(p => EditTemplate(p as TemplateRow));
        DeleteTemplateCommand = new AsyncRelayCommand(p => DeleteTemplateAsync(p as TemplateRow));
        CancelTemplateCommand = new RelayCommand(ResetTemplateForm);
    }

    public ObservableCollection<CategoryRow> Categories { get; } = new();

    public ObservableCollection<TemplateRow> Templates { get; } = new();

    public ObservableCollection<AssetOption> AssetOptions { get; } = new();

    public ObservableCollection<CategoryOption> ExpenseCategoryOptions { get; } = new();

    public IReadOnlyList<Option<CategoryType>> CategoryTypes => Choices.CategoryTypes;

    public ICommand SaveCategoryCommand { get; }

    public ICommand EditCategoryCommand { get; }

    public ICommand DeleteCategoryCommand { get; }

    public ICommand RestoreCategoryCommand { get; }

    public ICommand CancelCategoryCommand { get; }

    public ICommand SaveTemplateCommand { get; }

    public ICommand EditTemplateCommand { get; }

    public ICommand DeleteTemplateCommand { get; }

    public ICommand CancelTemplateCommand { get; }

    public bool ShowArchived
    {
        get => _showArchived;
        set
        {
            if (SetProperty(ref _showArchived, value))
                _ = RefreshAsync();
        }
    }

    public string CategoryName { get => _categoryName; set => SetProperty(ref _categoryName, value); }

    public Option<CategoryType> CategoryType { get => _categoryType; set => SetProperty(ref _categoryType, value); }

    public string CategoryBudget { get => _categoryBudget; set => SetProperty(ref _categoryBudget, value); }

    public string CategoryFormTitle => _editingCategoryId == 0 ? "Yeni kategori" : "Kategoriyi düzenle";

    public string CategorySaveText => _editingCategoryId == 0 ? "Ekle" : "Kaydet";

    public bool IsEditingCategory => _editingCategoryId != 0;

    public string TemplateName { get => _templateName; set => SetProperty(ref _templateName, value); }

    public string TemplateAmount { get => _templateAmount; set => SetProperty(ref _templateAmount, value); }

    public string TemplateDay { get => _templateDay; set => SetProperty(ref _templateDay, value); }

    public AssetOption? TemplateAsset { get => _templateAsset; set => SetProperty(ref _templateAsset, value); }

    public CategoryOption? TemplateCategory { get => _templateCategory; set => SetProperty(ref _templateCategory, value); }

    public bool TemplateActive { get => _templateActive; set => SetProperty(ref _templateActive, value); }

    public string TemplateFormTitle => _editingTemplateId == 0 ? "Yeni şablon" : "Şablonu düzenle";

    public string TemplateSaveText => _editingTemplateId == 0 ? "Ekle" : "Kaydet";

    public bool IsEditingTemplate => _editingTemplateId != 0;

    /// <summary>
    /// Kategorileri, şablonları ve seçenek listelerini yeniden yükler.
    /// </summary>
    public async Task RefreshAsync()
    {
        var categories = await _categories.GetAllAsync(ShowArchived);
        DashboardViewModel.Replace(Categories, categories.Select(c => new CategoryRow(c)));

        var templates = await _templates.GetAllAsync();
        DashboardViewModel.Replace(Templates, templates.Select(t => new TemplateRow(t)));

        var assetId = TemplateAsset?.Id;
        var categoryId = TemplateCategory?.Id;

        AssetOptions.Clear();
        AssetOptions.Add(AssetOption.None);
        foreach (var a in await _assets.GetAllAsync())
            AssetOptions.Add(AssetOption.From(a));

        ExpenseCategoryOptions.Clear();
        ExpenseCategoryOptions.Add(CategoryOption.None);
        foreach (var c in categories.Where(c => c.Type == Data.Entities.Enums.CategoryType.Expense && !c.IsArchived))
            ExpenseCategoryOptions.Add(new CategoryOption(c.Id, c.Name, c.Type));

        TemplateAsset = AssetOptions.FirstOrDefault(o => o.Id == assetId) ?? AssetOption.None;
        TemplateCategory = ExpenseCategoryOptions.FirstOrDefault(o => o.Id == categoryId) ?? CategoryOption.None;
    }

    private async Task SaveCategoryAsync()
    {
        try
        {
            var budget = NumberText.ParseOptional(CategoryBudget, "Aylık bütçe");
            await _categories.SaveAsync(new Category
            {
                Id = _editingCategoryId,
                Name = CategoryName,
                Type = CategoryType.Value,
                MonthlyBudget = budget,
                IsArchived = _editingCategoryArchived
            });
            _state.Status = $"\"{CategoryName.Trim()}\" kategorisi kaydedildi.";
            ResetCategoryForm();
            await _state.NotifyDataChangedAsync();
        }
        catch (InvalidOperationException ex)
        {
            _dialogs.Error(ex.Message);
        }
    }

    private void EditCategory(CategoryRow? row)
    {
        if (row is null)
            return;

        _editingCategoryId = row.Category.Id;
        _editingCategoryArchived = row.Category.IsArchived;
        CategoryName = row.Category.Name;
        CategoryType = Choices.CategoryTypes.First(t => t.Value == row.Category.Type);
        CategoryBudget = NumberText.ForInput(row.Category.MonthlyBudget, 2);
        RaiseCategoryForm();
    }

    private async Task DeleteCategoryAsync(CategoryRow? row)
    {
        if (row is null)
            return;

        var name = row.Category.Name;

        if (row.Category.IsArchived)
        {
            if (!_dialogs.Confirm($"\"{name}\" kategorisi kalıcı olarak silinsin mi?\n\nHareketler silinmez; bu kategorideki hareketler ve şablonlar \"Kategorisiz\" olur. Geri alınamaz."))
                return;

            var affected = await _categories.DeletePermanentlyAsync(row.Category.Id);
            _state.Status = affected > 0 ? $"Kategori silindi; {affected} hareket kategorisiz kaldı." : "Kategori silindi.";
            await _state.NotifyDataChangedAsync();
            return;
        }

        if (!_dialogs.Confirm($"\"{name}\" kategorisi silinsin mi?\n\nKullanılmış kategoriler önce arşive alınır; eski hareketler kategorisini korur. Tamamen silmek için arşivdeyken tekrar Sil'e bas."))
            return;

        var deleted = await _categories.DeleteOrArchiveAsync(row.Category.Id);
        _state.Status = deleted ? "Kategori silindi." : "Kategori kullanıldığı için arşive alındı.";
        await _state.NotifyDataChangedAsync();
    }

    private async Task RestoreCategoryAsync(CategoryRow? row)
    {
        if (row is null)
            return;

        var c = row.Category;
        await _categories.SaveAsync(new Category { Id = c.Id, Name = c.Name, Type = c.Type, MonthlyBudget = c.MonthlyBudget });
        if (_editingCategoryId == c.Id)
            _editingCategoryArchived = false;
        _state.Status = $"\"{c.Name}\" kategorisi arşivden çıkarıldı.";
        await _state.NotifyDataChangedAsync();
    }

    private void ResetCategoryForm()
    {
        _editingCategoryId = 0;
        _editingCategoryArchived = false;
        CategoryName = string.Empty;
        CategoryBudget = string.Empty;
        RaiseCategoryForm();
    }

    private void RaiseCategoryForm()
    {
        OnPropertyChanged(nameof(CategoryFormTitle));
        OnPropertyChanged(nameof(CategorySaveText));
        OnPropertyChanged(nameof(IsEditingCategory));
    }

    private async Task SaveTemplateAsync()
    {
        try
        {
            var amount = NumberText.ParseOptional(TemplateAmount, "Tutar") ?? 0;
            if (!int.TryParse(TemplateDay, out var day) || day is < 1 or > 31)
                throw new InvalidOperationException("Gün 1 ile 31 arasında olmalı.");

            await _templates.SaveAsync(new RecurringTemplate
            {
                Id = _editingTemplateId,
                Name = TemplateName,
                Amount = amount,
                DayOfMonth = day,
                AssetId = TemplateAsset?.Id,
                CategoryId = TemplateCategory?.Id,
                IsActive = TemplateActive
            });
            _state.Status = $"\"{TemplateName.Trim()}\" şablonu kaydedildi.";
            ResetTemplateForm();
            await _state.NotifyDataChangedAsync();
        }
        catch (InvalidOperationException ex)
        {
            _dialogs.Error(ex.Message);
        }
    }

    private void EditTemplate(TemplateRow? row)
    {
        if (row is null)
            return;

        var t = row.Template;
        _editingTemplateId = t.Id;
        TemplateName = t.Name;
        TemplateAmount = NumberText.ForInput(t.Amount, 2);
        TemplateDay = t.DayOfMonth.ToString();
        TemplateAsset = AssetOptions.FirstOrDefault(o => o.Id == t.AssetId) ?? AssetOption.None;
        TemplateCategory = ExpenseCategoryOptions.FirstOrDefault(o => o.Id == t.CategoryId) ?? CategoryOption.None;
        TemplateActive = t.IsActive;
        RaiseTemplateForm();
    }

    private async Task DeleteTemplateAsync(TemplateRow? row)
    {
        if (row is null)
            return;

        if (!_dialogs.Confirm($"\"{row.Name}\" şablonu silinsin mi?\n\nBu şablonla girilmiş eski giderler silinmez."))
            return;

        await _templates.DeleteAsync(row.Template.Id);
        _state.Status = "Şablon silindi.";
        await _state.NotifyDataChangedAsync();
    }

    private void ResetTemplateForm()
    {
        _editingTemplateId = 0;
        TemplateName = string.Empty;
        TemplateAmount = string.Empty;
        TemplateDay = "1";
        TemplateAsset = AssetOption.None;
        TemplateCategory = CategoryOption.None;
        TemplateActive = true;
        RaiseTemplateForm();
    }

    private void RaiseTemplateForm()
    {
        OnPropertyChanged(nameof(TemplateFormTitle));
        OnPropertyChanged(nameof(TemplateSaveText));
        OnPropertyChanged(nameof(IsEditingTemplate));
    }
}
