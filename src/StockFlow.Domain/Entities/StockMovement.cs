namespace StockFlow.Domain.Entities;

public enum StockMovementType
{
    /// <summary>Stock saisi à la création du produit.</summary>
    InitialStock,
    /// <summary>Réception de marchandise (bon de livraison fournisseur).</summary>
    Restock,
    /// <summary>Sortie liée à une commande.</summary>
    Sale,
    /// <summary>Retour en stock après l'annulation d'une commande.</summary>
    Cancellation,
    /// <summary>Correction après un inventaire physique (casse, perte, erreur de saisie).</summary>
    Adjustment,
}

/// <summary>
/// Ligne du journal des stocks. Chaque variation du stock d'un produit crée un mouvement :
/// le stock actuel peut donc toujours être expliqué (« d'où viennent ces 12 unités ? »).
/// Un mouvement n'est jamais modifié ni supprimé.
/// </summary>
public class StockMovement
{
    public Guid Id { get; private set; } = Guid.NewGuid();
    public Guid ProductId { get; private set; }
    public string Sku { get; private set; } = default!;
    public StockMovementType Type { get; private set; }
    /// <summary>Variation signée : +10 pour une réception, -2 pour une vente.</summary>
    public int Quantity { get; private set; }
    /// <summary>Stock du produit juste après ce mouvement.</summary>
    public int StockAfter { get; private set; }
    /// <summary>Référence de la commande ou du bon de livraison.</summary>
    public string? Reference { get; private set; }
    /// <summary>Motif obligatoire pour une correction d'inventaire.</summary>
    public string? Reason { get; private set; }
    /// <summary>Utilisateur à l'origine du mouvement (renseigné à l'enregistrement).</summary>
    public string? PerformedBy { get; private set; }
    public DateTime OccurredAtUtc { get; private set; }

    private StockMovement() { } // pour EF Core

    internal StockMovement(Product product, StockMovementType type, int quantity, string? reference, string? reason)
    {
        ProductId = product.Id;
        Sku = product.Sku;
        Type = type;
        Quantity = quantity;
        StockAfter = product.StockQuantity;
        Reference = string.IsNullOrWhiteSpace(reference) ? null : reference.Trim();
        Reason = string.IsNullOrWhiteSpace(reason) ? null : reason.Trim();
        OccurredAtUtc = DateTime.UtcNow;
    }

    /// <summary>Renseigne l'auteur une seule fois : un mouvement enregistré ne change plus d'auteur.</summary>
    public void AttributeTo(string? user)
    {
        if (PerformedBy is null && !string.IsNullOrWhiteSpace(user)) PerformedBy = user.Trim();
    }
}
