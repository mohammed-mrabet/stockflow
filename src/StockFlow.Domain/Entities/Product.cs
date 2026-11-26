using StockFlow.Domain.Exceptions;

namespace StockFlow.Domain.Entities;

public class Product
{
    public const int MaxReferenceLength = 60;
    public const int MaxReasonLength = 300;

    // Mouvements créés depuis le chargement du produit, pas encore enregistrés dans le journal.
    private readonly List<StockMovement> _pendingMovements = [];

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
        if (stockQuantity > 0) Record(StockMovementType.InitialStock, stockQuantity, null, null);
    }

    public bool NeedsRestock => StockQuantity <= ReorderThreshold;

    public void UpdatePrice(decimal unitPrice)
    {
        if (unitPrice <= 0) throw new DomainException("Le prix doit être strictement positif.");
        UnitPrice = unitPrice;
    }

    /// <summary>Réception de marchandise, avec la référence facultative du bon de livraison.</summary>
    public void Restock(int quantity, string? deliveryReference = null)
    {
        if (quantity <= 0) throw new DomainException("La quantité ajoutée doit être positive.");
        CheckLength(deliveryReference, MaxReferenceLength, "La référence");
        StockQuantity += quantity;
        Record(StockMovementType.Restock, quantity, deliveryReference, null);
    }

    /// <summary>Sortie de stock pour une commande. Le stock ne devient jamais négatif.</summary>
    public void Reserve(int quantity, string orderReference)
    {
        if (quantity <= 0) throw new DomainException("La quantité retirée doit être positive.");
        if (quantity > StockQuantity) throw new InsufficientStockException(Sku, quantity, StockQuantity);
        StockQuantity -= quantity;
        Record(StockMovementType.Sale, -quantity, orderReference, null);
    }

    /// <summary>Remise en stock des quantités d'une commande annulée.</summary>
    public void Release(int quantity, string orderReference)
    {
        if (quantity <= 0) throw new DomainException("La quantité remise en stock doit être positive.");
        StockQuantity += quantity;
        Record(StockMovementType.Cancellation, quantity, orderReference, null);
    }

    /// <summary>
    /// Inventaire physique : le stock compté remplace le stock théorique.
    /// L'écart est tracé avec un motif obligatoire (casse, vol, erreur de saisie…).
    /// </summary>
    public void CorrectStock(int countedQuantity, string reason)
    {
        if (countedQuantity < 0) throw new DomainException("Le stock compté ne peut pas être négatif.");
        if (string.IsNullOrWhiteSpace(reason)) throw new DomainException("Le motif de la correction est obligatoire.");
        CheckLength(reason, MaxReasonLength, "Le motif");
        var delta = countedQuantity - StockQuantity;
        if (delta == 0) throw new DomainException("Le stock compté est identique au stock actuel : aucune correction à enregistrer.");
        StockQuantity = countedQuantity;
        Record(StockMovementType.Adjustment, delta, null, reason);
    }

    /// <summary>Retourne les mouvements à enregistrer et vide la liste (appelé par l'unité de travail).</summary>
    public IReadOnlyList<StockMovement> DequeueMovements()
    {
        var movements = _pendingMovements.ToList();
        _pendingMovements.Clear();
        return movements;
    }

    private void Record(StockMovementType type, int quantity, string? reference, string? reason)
        => _pendingMovements.Add(new StockMovement(this, type, quantity, reference, reason));

    private static void CheckLength(string? value, int max, string label)
    {
        if (value is not null && value.Trim().Length > max)
            throw new DomainException($"{label} ne doit pas dépasser {max} caractères.");
    }
}
