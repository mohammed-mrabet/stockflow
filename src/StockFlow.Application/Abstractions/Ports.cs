using StockFlow.Application.Idempotency;
using StockFlow.Application.Queries;
using StockFlow.Domain.Entities;

namespace StockFlow.Application.Abstractions;

// Ports de la couche Application : implémentés par l'infrastructure (EF Core, RabbitMQ).
// La logique métier ne connaît ni la base de données ni le broker de messages.

public interface IProductRepository
{
    Task<Product?> GetByIdAsync(Guid id, CancellationToken ct = default);
    Task<Product?> GetBySkuAsync(string sku, CancellationToken ct = default);
    Task<IReadOnlyList<Product>> GetByIdsAsync(IEnumerable<Guid> ids, CancellationToken ct = default);
    /// <summary>Recherche paginée : le filtrage et le tri sont définis par <see cref="ProductQuery.Apply"/>.</summary>
    Task<PagedResult<Product>> SearchAsync(ProductQuery query, CancellationToken ct = default);
    Task<StockSummary> GetStockSummaryAsync(CancellationToken ct = default);
    Task AddAsync(Product product, CancellationToken ct = default);
}

public interface IOrderRepository
{
    Task<Order?> GetByIdAsync(Guid id, CancellationToken ct = default);
    Task<PagedResult<Order>> SearchAsync(OrderQuery query, CancellationToken ct = default);
    /// <summary>Commandes (avec leurs lignes) créées depuis une date, pour les statistiques.</summary>
    Task<IReadOnlyList<Order>> ListCreatedSinceAsync(DateTime sinceUtc, CancellationToken ct = default);
    Task AddAsync(Order order, CancellationToken ct = default);
}

public interface IStockMovementRepository
{
    Task<PagedResult<StockMovement>> SearchAsync(StockMovementQuery query, CancellationToken ct = default);
}

public interface IIdempotencyStore
{
    Task<IdempotencyRecord?> FindAsync(string scope, string key, CancellationToken ct = default);
    /// <summary>Ajouté dans la même transaction que la commande.</summary>
    Task AddAsync(IdempotencyRecord record, CancellationToken ct = default);
}

public interface IUnitOfWork
{
    /// <summary>Enregistre toutes les modifications en une seule transaction, y compris les mouvements de stock.</summary>
    Task SaveChangesAsync(CancellationToken ct = default);
}

public interface IEventPublisher
{
    Task PublishAsync<T>(T message, CancellationToken ct = default) where T : class;
}

/// <summary>Utilisateur authentifié (nom tiré du jeton JWT), pour tracer l'auteur des mouvements.</summary>
public interface ICurrentUser
{
    string? Name { get; }
}

public record StockSummary(int ProductCount, int LowStockCount, int TotalUnits, decimal StockValue);
