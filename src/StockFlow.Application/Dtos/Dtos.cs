using StockFlow.Domain.Entities;

namespace StockFlow.Application.Dtos;

public record CreateProductRequest(string Sku, string Name, decimal UnitPrice, int StockQuantity, int ReorderThreshold = 5);

public record AdjustStockRequest(int Quantity);

public record ProductDto(Guid Id, string Sku, string Name, decimal UnitPrice, int StockQuantity, int ReorderThreshold, bool NeedsRestock)
{
    public static ProductDto From(Product p) => new(p.Id, p.Sku, p.Name, p.UnitPrice, p.StockQuantity, p.ReorderThreshold, p.NeedsRestock);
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
