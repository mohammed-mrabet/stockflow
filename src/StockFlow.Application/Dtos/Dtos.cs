using StockFlow.Domain.Entities;

namespace StockFlow.Application.Dtos;

public record CreateProductRequest(string Sku, string Name, decimal UnitPrice, int StockQuantity, int ReorderThreshold = 5);

/// <summary>Réception de marchandise ; la référence (bon de livraison) est facultative.</summary>
public record AdjustStockRequest(int Quantity, string? Reference = null);

/// <summary>Inventaire physique : quantité comptée en rayon et motif de l'écart.</summary>
public record InventoryCountRequest(int CountedQuantity, string Reason);

public record ProductDto(Guid Id, string Sku, string Name, decimal UnitPrice, int StockQuantity, int ReorderThreshold, bool NeedsRestock)
{
    public static ProductDto From(Product p) => new(p.Id, p.Sku, p.Name, p.UnitPrice, p.StockQuantity, p.ReorderThreshold, p.NeedsRestock);
}

public record StockMovementDto(Guid Id, Guid ProductId, string Sku, string Type, int Quantity, int StockAfter,
    string? Reference, string? Reason, string? PerformedBy, DateTime OccurredAtUtc)
{
    public static StockMovementDto From(StockMovement m) => new(
        m.Id, m.ProductId, m.Sku, m.Type.ToString(), m.Quantity, m.StockAfter, m.Reference, m.Reason, m.PerformedBy, m.OccurredAtUtc);
}

public record PlaceOrderRequest(string CustomerEmail, IReadOnlyList<PlaceOrderItem> Items);

public record PlaceOrderItem(Guid ProductId, int Quantity);

public record OrderLineDto(Guid ProductId, string Sku, string ProductName, decimal UnitPrice, int Quantity, decimal Subtotal);

public record OrderDto(Guid Id, string Reference, string CustomerEmail, string Status, decimal Total, DateTime CreatedAtUtc,
    DateTime? CancelledAtUtc, IReadOnlyList<OrderLineDto> Lines)
{
    public static OrderDto From(Order o) => new(
        o.Id, o.Reference, o.CustomerEmail, o.Status.ToString(), o.Total, o.CreatedAtUtc, o.CancelledAtUtc,
        o.Lines.Select(l => new OrderLineDto(l.ProductId, l.Sku, l.ProductName, l.UnitPrice, l.Quantity, l.Subtotal)).ToList());
}

/// <summary>Résultat d'une prise de commande : <see cref="Replayed"/> indique une requête rejouée (même clé d'idempotence).</summary>
public record PlaceOrderResult(OrderDto Order, bool Replayed);

public record DailyRevenueDto(DateOnly Day, int Orders, decimal Revenue);

public record DashboardDto(
    int ProductCount, int LowStockCount, int TotalUnits, decimal StockValue,
    int OrdersLast24h, decimal RevenueLast24h, int CancelledLast24h,
    IReadOnlyList<DailyRevenueDto> Last7Days);
