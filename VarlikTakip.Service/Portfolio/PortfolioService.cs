using Microsoft.EntityFrameworkCore;
using VarlikTakip.Data.Context;
using VarlikTakip.Data.Entities;
using VarlikTakip.Data.Entities.Enums;

namespace VarlikTakip.Service.Portfolio;

/// <summary>
/// Ana ekran özeti, aylık rapor ve eğilim hesaplarını yapar.
/// </summary>
public interface IPortfolioService
{
    /// <summary>
    /// Tüm veriyi okuyup hesaplama motorunu kurar.
    /// </summary>
    Task<Ledger> LoadLedgerAsync(CancellationToken ct = default);

    /// <summary>
    /// Bugünkü toplam varlık, tür dağılımı ve bu ayın özeti.
    /// </summary>
    Task<DashboardSummary> GetDashboardAsync(CancellationToken ct = default);

    /// <summary>
    /// Verilen ayın raporu.
    /// </summary>
    Task<MonthlyReport> GetMonthlyReportAsync(int year, int month, CancellationToken ct = default);

    /// <summary>
    /// Son <paramref name="months"/> ayın varlık, gelir, gider ve getiri değerleri (eskiden yeniye).
    /// </summary>
    Task<List<TrendPoint>> GetTrendAsync(int months, CancellationToken ct = default);
}

/// <summary>
/// <see cref="IPortfolioService"/> uygulaması.
/// </summary>
public sealed class PortfolioService : IPortfolioService
{
    private readonly IDbContextFactory<VarlikDbContext> _factory;

    public PortfolioService(IDbContextFactory<VarlikDbContext> factory) => _factory = factory;

    public async Task<Ledger> LoadLedgerAsync(CancellationToken ct = default)
    {
        await using var db = await _factory.CreateDbContextAsync(ct);
        var data = await LoadAsync(db, ct);
        return data.Ledger;
    }

    public async Task<DashboardSummary> GetDashboardAsync(CancellationToken ct = default)
    {
        await using var db = await _factory.CreateDbContextAsync(ct);
        var data = await LoadAsync(db, ct);
        var ledger = data.Ledger;
        var today = Today;

        var positions = ledger.PositionsAt(today);
        var snapshots = data.Assets
            .Where(a => !a.IsArchived || positions[a.Id].Quantity != 0)
            .Select(a => Snapshot(ledger, a, positions[a.Id], today))
            .ToList();

        var netWorth = snapshots.Sum(s => s.ValueTry);
        var kinds = snapshots
            .GroupBy(s => s.Asset.Kind)
            .Select(g => new KindTotal(g.Key, g.Sum(s => s.ValueTry), netWorth != 0 ? Math.Round(g.Sum(s => s.ValueTry) / netWorth * 100m, 1) : 0))
            .Where(k => k.ValueTry != 0)
            .OrderByDescending(k => k.ValueTry)
            .ToList();

        var missing = snapshots
            .Where(s => s.RateMissing && s.Quantity != 0)
            .Select(s => s.Asset.Unit)
            .Distinct()
            .ToList();

        return new DashboardSummary
        {
            NetWorth = netWorth,
            Kinds = kinds,
            Assets = snapshots,
            CurrentMonth = BuildReport(data, today.Year, today.Month),
            MissingRates = missing,
            History = ledger.NetWorthSeries(today)
        };
    }

    public async Task<MonthlyReport> GetMonthlyReportAsync(int year, int month, CancellationToken ct = default)
    {
        await using var db = await _factory.CreateDbContextAsync(ct);
        var data = await LoadAsync(db, ct);
        return BuildReport(data, year, month);
    }

    public async Task<List<TrendPoint>> GetTrendAsync(int months, CancellationToken ct = default)
    {
        await using var db = await _factory.CreateDbContextAsync(ct);
        var data = await LoadAsync(db, ct);

        var first = new DateOnly(Today.Year, Today.Month, 1).AddMonths(-(months - 1));
        var result = new List<TrendPoint>();

        for (var i = 0; i < months; i++)
        {
            var m = first.AddMonths(i);
            var report = BuildReport(data, m.Year, m.Month, includeUpcoming: false);
            result.Add(new TrendPoint(m.Year, m.Month, report.EndNetWorth, report.Income, report.Expense, report.Returns));
        }

        return result;
    }

    private static DateOnly Today => DateOnly.FromDateTime(DateTime.Today);

    private static AssetSnapshot Snapshot(Ledger ledger, Asset asset, Position position, DateOnly date)
    {
        var rate = ledger.Rates.Get(asset.Unit, date);
        return new AssetSnapshot(asset, position.Quantity, rate, position.Quantity * rate, position.CostTry, rate == 0);
    }

    private static MonthlyReport BuildReport(LoadedData data, int year, int month, bool includeUpcoming = true)
    {
        var ledger = data.Ledger;
        var from = new DateOnly(year, month, 1);
        var monthEnd = from.AddMonths(1).AddDays(-1);
        var to = monthEnd > Today && from <= Today ? Today : monthEnd;
        var before = from.AddDays(-1);

        var startPositions = ledger.PositionsAt(before);
        var endPositions = ledger.PositionsAt(to);
        var flows = ledger.FlowsBetween(from, to);

        var returnLines = data.Assets
            .Select(a => new AssetReturnLine(
                a,
                ledger.ValueTry(a, startPositions[a.Id], before),
                flows.GetValueOrDefault(a.Id),
                ledger.ValueTry(a, endPositions[a.Id], to)))
            .Where(r => r.StartValue != 0 || r.EndValue != 0 || r.NetFlow != 0)
            .ToList();

        var inMonth = ledger.Movements.Where(m => m.Date >= from && m.Date <= to).ToList();

        var incomeLines = Lines(
            inMonth.Where(m => m.Type == MovementType.Income).Select(m => (m.CategoryId, ledger.MovementValueTry(m))),
            data.Categories, "Kategorisiz");
        var expenseLines = Lines(
            inMonth.Where(m => m.Type == MovementType.Expense).Select(m => (m.CategoryId, ledger.MovementValueTry(m))),
            data.Categories, "Kategorisiz");
        var feeLines = Lines(
            inMonth.Where(m => m.Type == MovementType.Transfer && m.Fee is > 0).Select(m => (m.CategoryId, ledger.FeeValueTry(m))),
            data.Categories, "İşlem ücreti");
        expenseLines = Merge(expenseLines, feeLines);

        foreach (var c in data.Categories.Values.Where(c => c.Type == CategoryType.Expense && c.MonthlyBudget is > 0 && !c.IsArchived))
        {
            if (expenseLines.All(l => l.CategoryId != c.Id))
                expenseLines.Add(new CategoryLine(c.Id, c.Name, 0, 0, c.MonthlyBudget));
        }

        return new MonthlyReport
        {
            Year = year,
            Month = month,
            From = from,
            To = to,
            StartNetWorth = returnLines.Sum(r => r.StartValue),
            EndNetWorth = returnLines.Sum(r => r.EndValue),
            Income = incomeLines.Sum(l => l.AmountTry),
            Expense = expenseLines.Sum(l => l.AmountTry),
            Openings = inMonth.Where(m => m.Type == MovementType.Opening).Sum(ledger.MovementValueTry),
            Returns = returnLines.Sum(r => r.Return),
            IncomeLines = incomeLines.OrderByDescending(l => l.AmountTry).ToList(),
            ExpenseLines = expenseLines.OrderByDescending(l => l.AmountTry).ThenBy(l => l.Name).ToList(),
            ReturnLines = returnLines.OrderByDescending(r => Math.Abs(r.Return)).ToList(),
            Upcoming = includeUpcoming ? Upcoming(data, year, month) : []
        };
    }

    private static List<CategoryLine> Lines(IEnumerable<(int? CategoryId, decimal ValueTry)> items, IReadOnlyDictionary<int, Category> categories, string uncategorized)
    {
        return items
            .GroupBy(i => i.CategoryId)
            .Select(g =>
            {
                var category = g.Key is int id ? categories.GetValueOrDefault(id) : null;
                return new CategoryLine(
                    g.Key,
                    category?.Name ?? uncategorized,
                    g.Sum(i => i.ValueTry),
                    g.Count(),
                    category?.MonthlyBudget);
            })
            .ToList();
    }

    private static List<CategoryLine> Merge(List<CategoryLine> lines, List<CategoryLine> fees)
    {
        foreach (var fee in fees)
        {
            var index = fee.CategoryId is null ? -1 : lines.FindIndex(l => l.CategoryId == fee.CategoryId);
            if (index < 0)
                lines.Add(fee);
            else
                lines[index] = lines[index] with { AmountTry = lines[index].AmountTry + fee.AmountTry, Count = lines[index].Count + fee.Count };
        }

        return lines;
    }

    private static List<UpcomingPayment> Upcoming(LoadedData data, int year, int month)
    {
        var from = new DateOnly(year, month, 1);
        var to = from.AddMonths(1).AddDays(-1);

        return data.Templates
            .Where(t => t.IsActive)
            .Select(t =>
            {
                var paid = data.Ledger.Movements
                    .Where(m => m.TemplateId == t.Id && m.Date >= from && m.Date <= to)
                    .ToList();
                var due = new DateOnly(year, month, Math.Min(t.DayOfMonth, to.Day));
                return new UpcomingPayment(t, due, paid.Count > 0, paid.Count > 0 ? paid.Sum(data.Ledger.MovementValueTry) : null);
            })
            .OrderBy(u => u.IsPaid).ThenBy(u => u.DueDate)
            .ToList();
    }

    private static async Task<LoadedData> LoadAsync(VarlikDbContext db, CancellationToken ct)
    {
        var assets = await db.Assets.AsNoTracking().OrderBy(a => a.SortOrder).ThenBy(a => a.Kind).ThenBy(a => a.Name).ToListAsync(ct);
        var movements = await db.Movements.AsNoTracking().ToListAsync(ct);
        var rates = await db.Rates.AsNoTracking().ToListAsync(ct);
        var categories = await db.Categories.AsNoTracking().ToDictionaryAsync(c => c.Id, ct);
        var templates = await db.RecurringTemplates.AsNoTracking()
            .Include(t => t.Asset).Include(t => t.Category)
            .ToListAsync(ct);

        var assetMap = assets.ToDictionary(a => a.Id);
        var table = RateTable.Build(rates, movements, assetMap);
        var ledger = new Ledger(assets, movements, table);

        return new LoadedData(assets, categories, templates, ledger);
    }

    private sealed record LoadedData(
        List<Asset> Assets,
        Dictionary<int, Category> Categories,
        List<RecurringTemplate> Templates,
        Ledger Ledger);
}
