using StockFlow.Application.Abstractions;
using StockFlow.Application.Dtos;
using StockFlow.Domain.Entities;

namespace StockFlow.Application.Services;

/// <summary>Indicateurs du tableau de bord : valeur du stock, activité des dernières 24 h et chiffre d'affaires sur 7 jours.</summary>
public class DashboardService(IProductRepository products, IOrderRepository orders, TimeProvider clock)
{
    public async Task<DashboardDto> GetAsync(CancellationToken ct = default)
    {
        var now = clock.GetUtcNow().UtcDateTime;
        var firstDay = DateOnly.FromDateTime(now).AddDays(-6);
        var since = firstDay.ToDateTime(TimeOnly.MinValue, DateTimeKind.Utc);

        var stock = await products.GetStockSummaryAsync(ct);
        var recent = await orders.ListCreatedSinceAsync(since, ct);

        var last24h = recent.Where(o => o.CreatedAtUtc > now.AddHours(-24)).ToList();
        var confirmed24h = last24h.Where(o => o.Status == OrderStatus.Confirmed).ToList();

        // Jours UTC ; une commande annulée ne compte pas dans le chiffre d'affaires.
        var byDay = recent.Where(o => o.Status == OrderStatus.Confirmed)
            .GroupBy(o => DateOnly.FromDateTime(o.CreatedAtUtc))
            .ToDictionary(g => g.Key, g => (Count: g.Count(), Revenue: g.Sum(o => o.Total)));
        var days = Enumerable.Range(0, 7)
            .Select(i => firstDay.AddDays(i))
            .Select(d => byDay.TryGetValue(d, out var v) ? new DailyRevenueDto(d, v.Count, v.Revenue) : new DailyRevenueDto(d, 0, 0m))
            .ToList();

        return new DashboardDto(
            stock.ProductCount, stock.LowStockCount, stock.TotalUnits, stock.StockValue,
            confirmed24h.Count, confirmed24h.Sum(o => o.Total), last24h.Count(o => o.Status == OrderStatus.Cancelled),
            days);
    }
}
