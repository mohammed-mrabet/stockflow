using Microsoft.EntityFrameworkCore;
using StockFlow.Application.Abstractions;
using StockFlow.Domain.Entities;
using StockFlow.Infrastructure.Persistence;

namespace StockFlow.Infrastructure.Repositories;

public class ProductRepository(StockFlowDbContext db) : IProductRepository
{
    public Task<Product?> GetByIdAsync(Guid id, CancellationToken ct = default) => db.Products.FirstOrDefaultAsync(p => p.Id == id, ct);

    public Task<Product?> GetBySkuAsync(string sku, CancellationToken ct = default) => db.Products.FirstOrDefaultAsync(p => p.Sku == sku, ct);

    public async Task<IReadOnlyList<Product>> GetByIdsAsync(IEnumerable<Guid> ids, CancellationToken ct = default)
    {
        var list = ids.Distinct().ToList();
        return await db.Products.Where(p => list.Contains(p.Id)).ToListAsync(ct);
    }

    public async Task<IReadOnlyList<Product>> ListAsync(bool onlyLowStock, CancellationToken ct = default)
    {
        var query = db.Products.AsNoTracking();
        if (onlyLowStock) query = query.Where(p => p.StockQuantity <= p.ReorderThreshold);
        return await query.OrderBy(p => p.Sku).ToListAsync(ct);
    }

    public async Task AddAsync(Product product, CancellationToken ct = default) => await db.Products.AddAsync(product, ct);
}

public class OrderRepository(StockFlowDbContext db) : IOrderRepository
{
    public Task<Order?> GetByIdAsync(Guid id, CancellationToken ct = default)
        => db.Orders.Include(o => o.Lines).FirstOrDefaultAsync(o => o.Id == id, ct);

    public async Task<IReadOnlyList<Order>> ListAsync(int skip, int take, CancellationToken ct = default)
        => await db.Orders.AsNoTracking().Include(o => o.Lines)
            .OrderByDescending(o => o.CreatedAtUtc).Skip(skip).Take(take).ToListAsync(ct);

    public async Task AddAsync(Order order, CancellationToken ct = default) => await db.Orders.AddAsync(order, ct);
}
