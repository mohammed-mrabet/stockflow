using Microsoft.EntityFrameworkCore;
using StockFlow.Application.Abstractions;
using StockFlow.Application.Idempotency;
using StockFlow.Application.Queries;
using StockFlow.Domain.Entities;
using StockFlow.Infrastructure.Persistence;

namespace StockFlow.Infrastructure.Repositories;

internal static class PagingExtensions
{
    /// <summary>Deux requêtes SQL : COUNT(*) pour le total, puis LIMIT/OFFSET pour la page.</summary>
    public static async Task<PagedResult<T>> ToPageAsync<T>(this IQueryable<T> filtered, PagedQuery query, CancellationToken ct)
    {
        var total = await filtered.CountAsync(ct);
        var items = await filtered.Skip(query.Skip).Take(query.SafePageSize).ToListAsync(ct);
        return new PagedResult<T>(items, query.SafePage, query.SafePageSize, total);
    }
}

public class ProductRepository(StockFlowDbContext db) : IProductRepository
{
    public Task<Product?> GetByIdAsync(Guid id, CancellationToken ct = default) => db.Products.FirstOrDefaultAsync(p => p.Id == id, ct);

    public Task<Product?> GetBySkuAsync(string sku, CancellationToken ct = default) => db.Products.FirstOrDefaultAsync(p => p.Sku == sku, ct);

    public async Task<IReadOnlyList<Product>> GetByIdsAsync(IEnumerable<Guid> ids, CancellationToken ct = default)
    {
        var list = ids.Distinct().ToList();
        return await db.Products.Where(p => list.Contains(p.Id)).ToListAsync(ct);
    }

    public Task<PagedResult<Product>> SearchAsync(ProductQuery query, CancellationToken ct = default)
        => query.Apply(db.Products.AsNoTracking()).ToPageAsync(query, ct);

    public async Task<StockSummary> GetStockSummaryAsync(CancellationToken ct = default)
    {
        // Agrégats calculés par PostgreSQL (COUNT, SUM) : aucune ligne produit n'est chargée en mémoire.
        var count = await db.Products.CountAsync(ct);
        var lowStock = await db.Products.CountAsync(p => p.StockQuantity <= p.ReorderThreshold, ct);
        var units = await db.Products.SumAsync(p => p.StockQuantity, ct);
        var value = await db.Products.SumAsync(p => p.UnitPrice * p.StockQuantity, ct);
        return new StockSummary(count, lowStock, units, value);
    }

    public async Task AddAsync(Product product, CancellationToken ct = default) => await db.Products.AddAsync(product, ct);
}

public class OrderRepository(StockFlowDbContext db) : IOrderRepository
{
    public Task<Order?> GetByIdAsync(Guid id, CancellationToken ct = default)
        => db.Orders.Include(o => o.Lines).FirstOrDefaultAsync(o => o.Id == id, ct);

    public Task<PagedResult<Order>> SearchAsync(OrderQuery query, CancellationToken ct = default)
        => query.Apply(db.Orders.AsNoTracking().Include(o => o.Lines).AsSplitQuery()).ToPageAsync(query, ct);

    public async Task<IReadOnlyList<Order>> ListCreatedSinceAsync(DateTime sinceUtc, CancellationToken ct = default)
        => await db.Orders.AsNoTracking().Include(o => o.Lines).Where(o => o.CreatedAtUtc >= sinceUtc).ToListAsync(ct);

    public async Task AddAsync(Order order, CancellationToken ct = default) => await db.Orders.AddAsync(order, ct);
}

public class StockMovementRepository(StockFlowDbContext db) : IStockMovementRepository
{
    public Task<PagedResult<StockMovement>> SearchAsync(StockMovementQuery query, CancellationToken ct = default)
        => query.Apply(db.StockMovements.AsNoTracking()).ToPageAsync(query, ct);
}

public class IdempotencyStore(StockFlowDbContext db) : IIdempotencyStore
{
    public Task<IdempotencyRecord?> FindAsync(string scope, string key, CancellationToken ct = default)
        => db.IdempotencyKeys.AsNoTracking().FirstOrDefaultAsync(r => r.Scope == scope && r.Key == key, ct);

    public async Task AddAsync(IdempotencyRecord record, CancellationToken ct = default) => await db.IdempotencyKeys.AddAsync(record, ct);
}
