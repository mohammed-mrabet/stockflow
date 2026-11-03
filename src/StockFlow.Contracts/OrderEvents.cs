namespace StockFlow.Contracts;

// Messages échangés via RabbitMQ entre StockFlow (producteur) et NotifyHub (consommateur).
// Ce projet ne dépend de rien : les deux services partagent seulement ces contrats.

public record OrderPlaced(
    Guid OrderId,
    string Reference,
    string CustomerEmail,
    decimal Total,
    IReadOnlyList<OrderPlacedLine> Lines,
    DateTime PlacedAtUtc);

public record OrderPlacedLine(string Sku, string ProductName, int Quantity, decimal UnitPrice);

public record OrderCancelled(Guid OrderId, string Reference, string CustomerEmail, DateTime CancelledAtUtc);

public record LowStockDetected(Guid ProductId, string Sku, string ProductName, int StockQuantity, int ReorderThreshold);
