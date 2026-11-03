using StockFlow.Domain.Exceptions;

namespace StockFlow.Domain.Entities;

public enum OrderStatus
{
    Confirmed,
    Cancelled,
}

public class Order
{
    private readonly List<OrderLine> _lines = [];

    public Guid Id { get; private set; } = Guid.NewGuid();
    public string Reference { get; private set; } = default!;
    public string CustomerEmail { get; private set; } = default!;
    public OrderStatus Status { get; private set; } = OrderStatus.Confirmed;
    public DateTime CreatedAtUtc { get; private set; } = DateTime.UtcNow;
    public DateTime? CancelledAtUtc { get; private set; }
    public IReadOnlyCollection<OrderLine> Lines => _lines.AsReadOnly();
    public decimal Total => _lines.Sum(l => l.Subtotal);

    private Order() { } // pour EF Core

    /// <summary>
    /// Crée une commande et réserve le stock de chaque produit.
    /// Si un seul produit manque, une exception est levée avant toute écriture en base :
    /// la commande est acceptée entièrement ou pas du tout.
    /// </summary>
    public static Order Place(string customerEmail, IEnumerable<(Product Product, int Quantity)> items)
    {
        if (string.IsNullOrWhiteSpace(customerEmail) || !customerEmail.Contains('@'))
            throw new DomainException("L'adresse e-mail du client est invalide.");

        var grouped = items
            .GroupBy(i => i.Product.Id)
            .Select(g => (Product: g.First().Product, Quantity: g.Sum(i => i.Quantity)))
            .ToList();
        if (grouped.Count == 0) throw new DomainException("Une commande doit contenir au moins un produit.");
        if (grouped.Any(i => i.Quantity <= 0)) throw new DomainException("Chaque quantité doit être positive.");

        // Vérification de tout le stock avant de modifier quoi que ce soit.
        foreach (var (product, quantity) in grouped)
        {
            if (quantity > product.StockQuantity)
                throw new InsufficientStockException(product.Sku, quantity, product.StockQuantity);
        }

        var order = new Order
        {
            CustomerEmail = customerEmail.Trim().ToLowerInvariant(),
            Reference = $"CMD-{DateTime.UtcNow:yyyyMMdd}-{Guid.NewGuid().ToString("N")[..6].ToUpperInvariant()}",
        };
        foreach (var (product, quantity) in grouped)
        {
            product.RemoveStock(quantity);
            order._lines.Add(new OrderLine(order.Id, product, quantity));
        }
        return order;
    }

    /// <summary>Annule la commande et remet les quantités en stock.</summary>
    public void Cancel(IReadOnlyDictionary<Guid, Product> products)
    {
        if (Status == OrderStatus.Cancelled) throw new DomainException("Cette commande est déjà annulée.");
        foreach (var line in _lines)
        {
            if (!products.TryGetValue(line.ProductId, out var product))
                throw new DomainException($"Produit {line.Sku} introuvable : annulation impossible.");
            product.AddStock(line.Quantity);
        }
        Status = OrderStatus.Cancelled;
        CancelledAtUtc = DateTime.UtcNow;
    }
}

public class OrderLine
{
    public Guid Id { get; private set; } = Guid.NewGuid();
    public Guid OrderId { get; private set; }
    public Guid ProductId { get; private set; }
    public string Sku { get; private set; } = default!;
    public string ProductName { get; private set; } = default!;
    /// <summary>Prix figé au moment de la commande : un changement de prix ultérieur ne la modifie pas.</summary>
    public decimal UnitPrice { get; private set; }
    public int Quantity { get; private set; }
    public decimal Subtotal => UnitPrice * Quantity;

    private OrderLine() { }

    internal OrderLine(Guid orderId, Product product, int quantity)
    {
        OrderId = orderId;
        ProductId = product.Id;
        Sku = product.Sku;
        ProductName = product.Name;
        UnitPrice = product.UnitPrice;
        Quantity = quantity;
    }
}
