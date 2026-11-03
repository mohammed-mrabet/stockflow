using StockFlow.Domain.Entities;

namespace StockFlow.Application.Abstractions;

// Ports de la couche Application : implémentés par l'infrastructure (EF Core, RabbitMQ).
// La logique métier ne connaît ni la base de données ni le broker de messages.

public interface IProductRepository
{
    Task<Product?> GetByIdAsync(Guid id, CancellationToken ct = default);
    Task<Product?> GetBySkuAsync(string sku, CancellationToken ct = default);
    Task<IReadOnlyList<Product>> GetByIdsAsync(IEnumerable<Guid> ids, CancellationToken ct = default);
    Task<IReadOnlyList<Product>> ListAsync(bool onlyLowStock, CancellationToken ct = default);
    Task AddAsync(Product product, CancellationToken ct = default);
}

public interface IOrderRepository
{
    Task<Order?> GetByIdAsync(Guid id, CancellationToken ct = default);
    Task<IReadOnlyList<Order>> ListAsync(int skip, int take, CancellationToken ct = default);
    Task AddAsync(Order order, CancellationToken ct = default);
}

public interface IUnitOfWork
{
    /// <summary>Enregistre toutes les modifications en une seule transaction.</summary>
    Task SaveChangesAsync(CancellationToken ct = default);
}

public interface IEventPublisher
{
    Task PublishAsync<T>(T message, CancellationToken ct = default) where T : class;
}
