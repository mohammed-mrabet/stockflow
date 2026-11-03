using StockFlow.Application.Abstractions;
using StockFlow.Domain.Entities;

namespace StockFlow.UnitTests;

// Implémentations en mémoire des ports : les services sont testés sans base ni RabbitMQ.

public class InMemoryProducts : IProductRepository
{
    public List<Product> Items { get; } = [];
    public Task<Product?> GetByIdAsync(Guid id, CancellationToken ct = default) => Task.FromResult(Items.FirstOrDefault(p => p.Id == id));
    public Task<Product?> GetBySkuAsync(string sku, CancellationToken ct = default) => Task.FromResult(Items.FirstOrDefault(p => p.Sku == sku));
    public Task<IReadOnlyList<Product>> GetByIdsAsync(IEnumerable<Guid> ids, CancellationToken ct = default)
        => Task.FromResult<IReadOnlyList<Product>>(Items.Where(p => ids.Contains(p.Id)).ToList());
    public Task<IReadOnlyList<Product>> ListAsync(bool onlyLowStock, CancellationToken ct = default)
        => Task.FromResult<IReadOnlyList<Product>>(Items.Where(p => !onlyLowStock || p.NeedsRestock).ToList());
    public Task AddAsync(Product product, CancellationToken ct = default) { Items.Add(product); return Task.CompletedTask; }
}

public class InMemoryOrders : IOrderRepository
{
    public List<Order> Items { get; } = [];
    public Task<Order?> GetByIdAsync(Guid id, CancellationToken ct = default) => Task.FromResult(Items.FirstOrDefault(o => o.Id == id));
    public Task<IReadOnlyList<Order>> ListAsync(int skip, int take, CancellationToken ct = default)
        => Task.FromResult<IReadOnlyList<Order>>(Items.Skip(skip).Take(take).ToList());
    public Task AddAsync(Order order, CancellationToken ct = default) { Items.Add(order); return Task.CompletedTask; }
}

public class CountingUnitOfWork : IUnitOfWork
{
    public int Saves { get; private set; }
    public Task SaveChangesAsync(CancellationToken ct = default) { Saves++; return Task.CompletedTask; }
}

public class RecordingPublisher : IEventPublisher
{
    public List<object> Published { get; } = [];
    public Task PublishAsync<T>(T message, CancellationToken ct = default) where T : class { Published.Add(message); return Task.CompletedTask; }
}
