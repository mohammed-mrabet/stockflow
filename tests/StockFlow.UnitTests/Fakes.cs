using StockFlow.Application.Abstractions;
using StockFlow.Application.Idempotency;
using StockFlow.Application.Queries;
using StockFlow.Domain.Entities;

namespace StockFlow.UnitTests;

// Implémentations en mémoire des ports : les services sont testés sans base ni RabbitMQ.
// Les recherches réutilisent les mêmes méthodes Apply que les repositories EF Core.

public static class Paging
{
    public static PagedResult<T> Page<T>(IQueryable<T> filtered, PagedQuery query)
        => new(filtered.Skip(query.Skip).Take(query.SafePageSize).ToList(), query.SafePage, query.SafePageSize, filtered.Count());
}

public class InMemoryProducts : IProductRepository
{
    public List<Product> Items { get; } = [];
    public Task<Product?> GetByIdAsync(Guid id, CancellationToken ct = default) => Task.FromResult(Items.FirstOrDefault(p => p.Id == id));
    public Task<Product?> GetBySkuAsync(string sku, CancellationToken ct = default) => Task.FromResult(Items.FirstOrDefault(p => p.Sku == sku));
    public Task<IReadOnlyList<Product>> GetByIdsAsync(IEnumerable<Guid> ids, CancellationToken ct = default)
        => Task.FromResult<IReadOnlyList<Product>>(Items.Where(p => ids.Contains(p.Id)).ToList());
    public Task<PagedResult<Product>> SearchAsync(ProductQuery query, CancellationToken ct = default)
        => Task.FromResult(Paging.Page(query.Apply(Items.AsQueryable()), query));
    public Task<StockSummary> GetStockSummaryAsync(CancellationToken ct = default)
        => Task.FromResult(new StockSummary(Items.Count, Items.Count(p => p.NeedsRestock), Items.Sum(p => p.StockQuantity),
            Items.Sum(p => p.UnitPrice * p.StockQuantity)));
    public Task AddAsync(Product product, CancellationToken ct = default) { Items.Add(product); return Task.CompletedTask; }
}

public class InMemoryOrders : IOrderRepository
{
    public List<Order> Items { get; } = [];
    public Task<Order?> GetByIdAsync(Guid id, CancellationToken ct = default) => Task.FromResult(Items.FirstOrDefault(o => o.Id == id));
    public Task<PagedResult<Order>> SearchAsync(OrderQuery query, CancellationToken ct = default)
        => Task.FromResult(Paging.Page(query.Apply(Items.AsQueryable()), query));
    public Task<IReadOnlyList<Order>> ListCreatedSinceAsync(DateTime sinceUtc, CancellationToken ct = default)
        => Task.FromResult<IReadOnlyList<Order>>(Items.Where(o => o.CreatedAtUtc >= sinceUtc).ToList());
    public Task AddAsync(Order order, CancellationToken ct = default) { Items.Add(order); return Task.CompletedTask; }
}

public class InMemoryMovements : IStockMovementRepository
{
    public List<StockMovement> Items { get; } = [];
    public Task<PagedResult<StockMovement>> SearchAsync(StockMovementQuery query, CancellationToken ct = default)
        => Task.FromResult(Paging.Page(query.Apply(Items.AsQueryable()), query));
}

public class InMemoryIdempotency : IIdempotencyStore
{
    public List<IdempotencyRecord> Items { get; } = [];
    public Task<IdempotencyRecord?> FindAsync(string scope, string key, CancellationToken ct = default)
        => Task.FromResult(Items.FirstOrDefault(r => r.Scope == scope && r.Key == key));
    public Task AddAsync(IdempotencyRecord record, CancellationToken ct = default) { Items.Add(record); return Task.CompletedTask; }
}

/// <summary>Comme l'unité de travail EF Core : à chaque enregistrement, les mouvements en attente rejoignent le journal.</summary>
public class CountingUnitOfWork(InMemoryProducts? products = null, InMemoryMovements? movements = null, ICurrentUser? user = null) : IUnitOfWork
{
    public int Saves { get; private set; }
    public Task SaveChangesAsync(CancellationToken ct = default)
    {
        Saves++;
        foreach (var movement in products?.Items.SelectMany(p => p.DequeueMovements()) ?? [])
        {
            movement.AttributeTo(user?.Name);
            movements?.Items.Add(movement);
        }
        return Task.CompletedTask;
    }
}

public class RecordingPublisher : IEventPublisher
{
    public List<object> Published { get; } = [];
    public Task PublishAsync<T>(T message, CancellationToken ct = default) where T : class { Published.Add(message); return Task.CompletedTask; }
}

public class FixedUser(string? name) : ICurrentUser
{
    public string? Name { get; set; } = name;
}

public class FakeClock(DateTimeOffset now) : TimeProvider
{
    public DateTimeOffset Now { get; set; } = now;
    public override DateTimeOffset GetUtcNow() => Now;
}
