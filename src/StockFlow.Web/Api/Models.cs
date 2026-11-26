namespace StockFlow.Web.Api;

// Contrats JSON de l'API StockFlow, côté client. Le back-office ne dépend pas des projets du serveur.

public record PagedResult<T>(IReadOnlyList<T> Items, int Page, int PageSize, int TotalCount)
{
    public int TotalPages => TotalCount == 0 ? 0 : (int)Math.Ceiling(TotalCount / (double)PageSize);
    public static PagedResult<T> Empty { get; } = new([], 1, 20, 0);
}

public record LoginResponse(string AccessToken, DateTime ExpiresAtUtc, string Role);

public record Product(Guid Id, string Sku, string Name, decimal UnitPrice, int StockQuantity, int ReorderThreshold, bool NeedsRestock);

public record CreateProduct(string Sku, string Name, decimal UnitPrice, int StockQuantity, int ReorderThreshold);

public record StockMovement(Guid Id, Guid ProductId, string Sku, string Type, int Quantity, int StockAfter,
    string? Reference, string? Reason, string? PerformedBy, DateTime OccurredAtUtc);

public record OrderLine(Guid ProductId, string Sku, string ProductName, decimal UnitPrice, int Quantity, decimal Subtotal);

public record Order(Guid Id, string Reference, string CustomerEmail, string Status, decimal Total, DateTime CreatedAtUtc,
    DateTime? CancelledAtUtc, IReadOnlyList<OrderLine> Lines);

public record PlaceOrder(string CustomerEmail, IReadOnlyList<PlaceOrderItem> Items);

public record PlaceOrderItem(Guid ProductId, int Quantity);

public record PlacedOrder(Order Order, bool Replayed);

public record DailyRevenue(DateOnly Day, int Orders, decimal Revenue);

public record Dashboard(int ProductCount, int LowStockCount, int TotalUnits, decimal StockValue,
    int OrdersLast24h, decimal RevenueLast24h, int CancelledLast24h, IReadOnlyList<DailyRevenue> Last7Days);

public record Notification(Guid Id, Guid MessageId, string Type, string Recipient, string Subject, string Body, DateTime CreatedAtUtc);

/// <summary>Erreur renvoyée par l'API au format ProblemDetails, prête à afficher.</summary>
public class ApiException(int status, string title, string? detail, IDictionary<string, string[]>? errors = null)
    : Exception(detail ?? title)
{
    public int Status { get; } = status;
    public string Title { get; } = title;
    public string? Detail { get; } = detail;
    public IDictionary<string, string[]> Errors { get; } = errors ?? new Dictionary<string, string[]>();

    public string UserMessage => Errors.Count == 0
        ? (Detail is null ? Title : $"{Title} : {Detail}")
        : $"{Title} {string.Join(" ", Errors.Values.SelectMany(v => v))}";
}

/// <summary>Le jeton JWT a expiré ou a été refusé : l'utilisateur doit se reconnecter.</summary>
public class SessionExpiredException() : Exception("Votre session a expiré.");
