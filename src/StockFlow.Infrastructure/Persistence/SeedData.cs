using Microsoft.EntityFrameworkCore;
using StockFlow.Domain.Entities;

namespace StockFlow.Infrastructure.Persistence;

public static class SeedData
{
    /// <summary>Catalogue de démonstration, ajouté seulement si la base est vide.</summary>
    public static async Task SeedAsync(StockFlowDbContext db, CancellationToken ct = default)
    {
        if (await db.Products.AnyAsync(ct)) return;
        db.Products.AddRange(
            new Product("CLV-001", "Clavier mécanique AZERTY", 690m, 25),
            new Product("SOU-001", "Souris sans fil", 180m, 40),
            new Product("ECR-024", "Écran 24 pouces Full HD", 1450m, 12, reorderThreshold: 3),
            new Product("CAS-010", "Casque audio USB", 320m, 6),
            new Product("SSD-512", "Disque SSD 512 Go", 590m, 4, reorderThreshold: 5));
        await db.SaveChangesAsync(ct);
    }
}
