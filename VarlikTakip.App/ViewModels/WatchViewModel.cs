using System.Collections.ObjectModel;
using System.Windows.Input;
using System.Windows.Threading;
using VarlikTakip.App.Services;
using VarlikTakip.Data.Entities;
using VarlikTakip.Data.Entities.Enums;
using VarlikTakip.Service.Common;
using VarlikTakip.Service.Watch;

namespace VarlikTakip.App.ViewModels;

/// <summary>
/// Takip sayfasındaki tek başlık. Aynı bildirim birden çok hisseyi ilgilendiriyorsa tek satırda gösterilir.
/// </summary>
public sealed class WatchRow
{
    public WatchRow(IReadOnlyList<WatchItem> same, bool isNew, bool showCodes, string dayText)
    {
        var item = same[0];
        Url = item.Url;
        Title = item.Title;
        IsNew = isNew;
        DayText = dayText;
        TimeText = item.PublishedAt.ToString("HH:mm", DisplayNames.Culture);

        var origin = item.Source == WatchSource.Kap && item.Publisher == item.Stock.Title ? item.Detail ?? item.Publisher : item.Publisher;
        var codes = showCodes ? string.Join(", ", same.Select(i => i.Stock.Code).Order(StringComparer.Ordinal)) : null;
        MetaText = string.Join(" · ", new[] { codes, origin }.Where(t => !string.IsNullOrEmpty(t)));
        Tip = string.Join("\n", new[] { item.Title, item.Detail, item.Publisher, "Tarayıcıda açmak için tıkla" }.Where(t => !string.IsNullOrEmpty(t)));
    }

    public string Url { get; }

    public string Title { get; }

    public string TimeText { get; }

    public string MetaText { get; }

    public string Tip { get; }

    public bool IsNew { get; }

    /// <summary>
    /// Günün ilk satırında gün başlığı, diğerlerinde boş.
    /// </summary>
    public string DayText { get; }

    public bool HasDay => DayText.Length > 0;
}

/// <summary>
/// Takip sayfası: izlenen hisselerin KAP bildirimleri ve haber başlıkları. Yalnızca bağlantı gösterir, yorum yapmaz.
/// </summary>
public sealed class WatchViewModel : ViewModelBase
{
    private const int MaxRows = 100;
    private const int MaxSuggestions = 6;

    private static readonly Option<int?> AllStocks = new(null, "Tümü");

    private readonly IWatchService _watch;
    private readonly IDialogService _dialogs;
    private readonly AppState _state;
    private readonly HashSet<int> _freshIds = new();
    private readonly DispatcherTimer _timer = new();

    private IReadOnlyList<WatchedStock> _stocks = [];
    private IReadOnlyList<Option<int?>> _filters = [AllStocks];
    private Option<int?> _filter = AllStocks;
    private string _query = string.Empty;
    private string _suggestHint = string.Empty;
    private string _checkedText = string.Empty;
    private string _warning = string.Empty;
    private string _badge = string.Empty;
    private int _running;
    private bool _isActive;

    public WatchViewModel(IWatchService watch, IDialogService dialogs, AppState state)
    {
        _watch = watch;
        _dialogs = dialogs;
        _state = state;

        AddCommand = new AsyncRelayCommand(AddAsync);
        PickCommand = new AsyncRelayCommand(p => p is StockInfo stock ? AddAsync(stock) : Task.CompletedTask);
        ClearQueryCommand = new RelayCommand(() => Query = string.Empty);
        CheckCommand = new AsyncRelayCommand(() => CheckAsync(announce: true));
        RemoveCommand = new AsyncRelayCommand(RemoveAsync);
        RenameCommand = new AsyncRelayCommand(RenameAsync);
        OpenCommand = new RelayCommand(p =>
        {
            if (p is WatchRow row)
                _dialogs.OpenLink(row.Url);
        });

        _timer.Tick += async (_, _) =>
        {
            if (_running == 0)
                await CheckAsync(announce: false);
        };
    }

    public ObservableCollection<WatchRow> KapRows { get; } = new();

    public ObservableCollection<WatchRow> NewsRows { get; } = new();

    public ObservableCollection<StockInfo> Suggestions { get; } = new();

    public ICommand AddCommand { get; }

    public ICommand PickCommand { get; }

    public ICommand ClearQueryCommand { get; }

    public ICommand CheckCommand { get; }

    public ICommand RemoveCommand { get; }

    public ICommand RenameCommand { get; }

    public ICommand OpenCommand { get; }

    public IReadOnlyList<Option<int?>> Filters { get => _filters; private set => SetProperty(ref _filters, value); }

    public Option<int?> Filter
    {
        get => _filter;
        set
        {
            if (value is not null && SetProperty(ref _filter, value))
                OnFilterChanged();
        }
    }

    public bool HasStocks => _stocks.Count > 0;

    public bool IsEmpty => _stocks.Count == 0;

    public WatchedStock? Selected => _stocks.FirstOrDefault(s => s.Id == Filter.Value);

    public bool HasSelected => Selected is not null;

    public bool HasNoKap => KapRows.Count == 0;

    public bool HasNoNews => NewsRows.Count == 0;

    /// <summary>
    /// Hisse kodu ya da şirket adı.
    /// </summary>
    public string Query
    {
        get => _query;
        set
        {
            if (SetProperty(ref _query, value))
                _ = SuggestAsync();
        }
    }

    public string SuggestHint
    {
        get => _suggestHint;
        private set
        {
            if (SetProperty(ref _suggestHint, value))
                OnPropertyChanged(nameof(HasSuggestHint));
        }
    }

    public bool HasSuggestHint => SuggestHint.Length > 0;

    public bool IsSuggesting => Suggestions.Count > 0 || HasSuggestHint;

    public string CheckedText { get => _checkedText; private set => SetProperty(ref _checkedText, value); }

    /// <summary>
    /// Kaynağa ulaşılamadıysa gösterilen uyarı.
    /// </summary>
    public string Warning
    {
        get => _warning;
        private set
        {
            if (SetProperty(ref _warning, value))
                OnPropertyChanged(nameof(HasWarning));
        }
    }

    public bool HasWarning => Warning.Length > 0;

    /// <summary>
    /// Sol menüde görünen yeni başlık sayısı.
    /// </summary>
    public string Badge { get => _badge; private set => SetProperty(ref _badge, value); }

    /// <summary>
    /// Kayıtlı hisse ve başlıkları okur; internete çıkmaz.
    /// </summary>
    public async Task RefreshAsync()
    {
        await LoadStocksAsync();
        await LoadFeedAsync();
    }

    /// <summary>
    /// İlk kontrolü yapar ve program açık kaldıkça belirli aralıklarla yineler; 0 dakika kendiliğinden bakmayı kapatır.
    /// </summary>
    public async Task StartAsync(int minutes)
    {
        if (minutes <= 0)
            return;

        _timer.Interval = TimeSpan.FromMinutes(Math.Max(5, minutes));
        _timer.Start();
        await CheckAsync(announce: false);
    }

    /// <summary>
    /// Sayfa açılınca yeni başlıkları işaretli gösterir ve menüdeki sayıyı sıfırlar.
    /// </summary>
    public async Task SetActiveAsync(bool active)
    {
        if (_isActive == active)
            return;

        _isActive = active;
        _freshIds.Clear();
        if (!active)
            return;

        if (Badge.Length > 0 && SetProperty(ref _filter, AllStocks, nameof(Filter)))
            RaiseSelection();

        await RefreshAsync();
    }

    private async Task LoadStocksAsync()
    {
        _stocks = await _watch.GetStocksAsync();

        var filters = _stocks.Select(s => new Option<int?>(s.Id, s.Code)).Prepend(AllStocks).ToList();
        if (!filters.SequenceEqual(Filters))
        {
            var current = filters.FirstOrDefault(f => f == Filter) ?? AllStocks;
            Filters = filters;
            _filter = current;
        }

        RaiseSelection();
        UpdateCheckedText();
    }

    private async Task LoadFeedAsync()
    {
        var stockId = Filter.Value;
        var feed = await _watch.GetFeedAsync(stockId, MaxRows);

        if (stockId != Filter.Value)
            return;

        if (_isActive)
        {
            _freshIds.UnionWith(feed.Kap.Concat(feed.News).Where(i => i.IsNew).Select(i => i.Id));
            await _watch.MarkSeenAsync(stockId, feed.LastId);
        }

        DashboardViewModel.Replace(KapRows, BuildRows(feed.Kap, stockId is null));
        DashboardViewModel.Replace(NewsRows, BuildRows(feed.News, stockId is null));
        OnPropertyChanged(nameof(HasNoKap));
        OnPropertyChanged(nameof(HasNoNews));

        var count = await _watch.CountNewAsync();
        Badge = count == 0 ? string.Empty : count > 99 ? "99+" : count.ToString(DisplayNames.Culture);
    }

    private IEnumerable<WatchRow> BuildRows(IReadOnlyList<WatchItem> items, bool showCodes)
    {
        DateTime? day = null;
        foreach (var same in items.GroupBy(i => i.ExternalId).Select(g => g.ToList()))
        {
            var date = same[0].PublishedAt.Date;
            yield return new WatchRow(same, same.Any(i => _freshIds.Contains(i.Id)), showCodes, date == day ? string.Empty : DayName(date));
            day = date;
        }
    }

    private static string DayName(DateTime date)
        => date == DateTime.Today ? "Bugün"
            : date == DateTime.Today.AddDays(-1) ? "Dün"
            : date.ToString(date.Year == DateTime.Today.Year ? "d MMMM dddd" : "d MMMM yyyy", DisplayNames.Culture);

    private async Task CheckAsync(bool announce)
    {
        if (!HasStocks)
            return;

        _running++;
        CheckedText = "KAP ve haberlere bakılıyor…";
        try
        {
            var result = await Task.Run(() => _watch.RefreshAsync());

            Warning = result.Failed.Count == 0 ? string.Empty
                : (result.Failed.Count > 1 ? "KAP'a ve haberlere" : result.Failed[0] == WatchSource.Kap ? "KAP'a" : "Haberlere")
                  + " şu an ulaşılamıyor; önceden alınan başlıklar gösteriliyor.";

            await LoadStocksAsync();
            if (result.Added > 0)
                await LoadFeedAsync();

            if (result.Fresh.Count > 0)
                _state.Status = Summary(result.Fresh);
            else if (announce && result.Failed.Count == 0)
                _state.Status = "Takip: yeni bir şey yok.";
        }
        catch (Exception ex)
        {
            Warning = "Takip güncellenemedi: " + ex.Message;
        }
        finally
        {
            _running--;
            UpdateCheckedText();
        }
    }

    private static string Summary(IReadOnlyList<WatchNews> fresh)
    {
        int kap = fresh.Sum(f => f.Kap), news = fresh.Sum(f => f.News);
        var parts = new[] { kap > 0 ? $"{kap} KAP bildirimi" : null, news > 0 ? $"{news} haber" : null }.Where(p => p is not null);
        return $"Takip: {string.Join(", ", fresh.Take(3).Select(f => f.Code))}{(fresh.Count > 3 ? "…" : string.Empty)} için {string.Join(", ", parts)} geldi.";
    }

    private void UpdateCheckedText()
    {
        if (_running > 0)
            return;

        var last = _stocks.SelectMany(s => new[] { s.KapCheckedAt, s.NewsCheckedAt }).Where(d => d is not null).Min();
        CheckedText = last is null ? "Henüz bakılmadı."
            : "Son kontrol " + last.Value.ToString(last.Value.Date == DateTime.Today ? "HH:mm" : "d MMMM HH:mm", DisplayNames.Culture)
              + (_timer.IsEnabled ? $", {_timer.Interval.TotalMinutes:0} dakikada bir yenilenir." : ".");
    }

    private async void OnFilterChanged()
    {
        RaiseSelection();
        await LoadFeedAsync();
    }

    private void RaiseSelection()
    {
        OnPropertyChanged(nameof(Filter));
        OnPropertyChanged(nameof(Selected));
        OnPropertyChanged(nameof(HasSelected));
        OnPropertyChanged(nameof(HasStocks));
        OnPropertyChanged(nameof(IsEmpty));
    }

    private async Task SuggestAsync()
    {
        var text = Query.Trim();
        if (text.Length == 0)
        {
            ShowSuggestions([], string.Empty);
            return;
        }

        if (Suggestions.Count == 0)
            ShowSuggestions([], "Şirket listesine bakılıyor…");

        var (found, error) = await FindAsync(text);
        if (text == Query.Trim())
            ShowSuggestions(found, error ?? (found.Count == 0 ? "KAP'ta böyle bir hisse yok." : string.Empty));
    }

    private async Task<(IReadOnlyList<StockInfo> Found, string? Error)> FindAsync(string text)
    {
        try
        {
            return (await Task.Run(() => _watch.SearchAsync(text, MaxSuggestions)), null);
        }
        catch (Exception)
        {
            return ([], "KAP'a ulaşılamadı, şirket listesi alınamadı. İnternet bağlantını kontrol et.");
        }
    }

    private void ShowSuggestions(IReadOnlyList<StockInfo> found, string hint)
    {
        DashboardViewModel.Replace(Suggestions, found);
        SuggestHint = hint;
        OnPropertyChanged(nameof(IsSuggesting));
    }

    private async Task AddAsync()
    {
        var text = Query.Trim();
        if (text.Length == 0)
            return;

        var (found, error) = await FindAsync(text);
        var match = found.FirstOrDefault(s => s.Code == CompanyNames.Fold(text)) ?? (found.Count == 1 ? found[0] : null);

        if (match is not null)
            await AddAsync(match);
        else
            ShowSuggestions(found, error ?? (found.Count == 0 ? "KAP'ta böyle bir hisse yok." : "Listeden birini seç."));
    }

    private async Task AddAsync(StockInfo stock)
    {
        WatchedStock added;
        try
        {
            added = await _watch.AddAsync(stock);
        }
        catch (InvalidOperationException ex)
        {
            ShowSuggestions([], ex.Message);
            return;
        }

        Query = string.Empty;
        await LoadStocksAsync();
        Filter = Filters.First(f => f.Value == added.Id);
        _state.Status = $"{added.Code} takibe alındı.";
        await CheckAsync(announce: false);
    }

    private async Task RemoveAsync()
    {
        if (Selected is not { } stock)
            return;

        if (!_dialogs.Confirm($"{stock.Code} takipten çıkarılsın mı?\n\nBiriken başlıkları da listeden silinir. Varlıklarına ve hareketlerine dokunulmaz."))
            return;

        await _watch.RemoveAsync(stock.Id);
        _state.Status = $"{stock.Code} takipten çıkarıldı.";
        await RefreshAsync();
    }

    private async Task RenameAsync()
    {
        if (Selected is not { } stock)
            return;

        var name = _dialogs.Prompt("Haberlerde aranan ad", $"{stock.Code} kodunun yanında başlıklarda aranır; birden çoksa virgülle ayır.", stock.NewsName);
        if (string.IsNullOrWhiteSpace(name))
            return;

        try
        {
            await _watch.SetNewsNameAsync(stock.Id, name);
        }
        catch (InvalidOperationException ex)
        {
            _dialogs.Error(ex.Message);
            return;
        }

        await RefreshAsync();
        await CheckAsync(announce: false);
    }
}
