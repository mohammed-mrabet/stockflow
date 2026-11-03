using StockFlow.Domain.Exceptions;

namespace StockFlow.Domain.Entities;

public class Product
{
    public Guid Id { get; private set; } = Guid.NewGuid();
    public string Sku { get; private set; } = default!;
    public string Name { get; private set; } = default!;
    public decimal UnitPrice { get; private set; }
    public int StockQuantity { get; private set; }
    /// <summary>En dessous de ce seuil, le produit est signalé « à réapprovisionner ».</summary>
    public int ReorderThreshold { get; private set; }

    /// <summary>Jeton de concurrence optimiste : deux commandes simultanées ne peuvent pas vendre le même stock.</summary>
    public uint Version { get; private set; }

    private Product() { } // pour EF Core

    public Product(string sku, string name, decimal unitPrice, int stockQuantity, int reorderThreshold = 5)
    {
        if (string.IsNullOrWhiteSpace(sku)) throw new DomainException("La référence (SKU) est obligatoire.");
        if (string.IsNullOrWhiteSpace(name)) throw new DomainException("Le nom du produit est obligatoire.");
        if (unitPrice <= 0) throw new DomainException("Le prix doit être strictement positif.");
        if (stockQuantity < 0) throw new DomainException("Le stock initial ne peut pas être négatif.");
        if (reorderThreshold < 0) throw new DomainException("Le seuil de réapprovisionnement ne peut pas être négatif.");

        Sku = sku.Trim().ToUpperInvariant();
        Name = name.Trim();
        UnitPrice = unitPrice;
        StockQuantity = stockQuantity;
        ReorderThreshold = reorderThreshold;
    }

    public bool NeedsRestock => StockQuantity <= ReorderThreshold;

    public void UpdatePrice(decimal unitPrice)
    {
        if (unitPrice <= 0) throw new DomainException("Le prix doit être strictement positif.");
        UnitPrice = unitPrice;
    }

    public void AddStock(int quantity)
    {
        if (quantity <= 0) throw new DomainException("La quantité ajoutée doit être positive.");
        StockQuantity += quantity;
    }

    public void RemoveStock(int quantity)
    {
        if (quantity <= 0) throw new DomainException("La quantité retirée doit être positive.");
        if (quantity > StockQuantity) throw new InsufficientStockException(Sku, quantity, StockQuantity);
        StockQuantity -= quantity;
    }
}
