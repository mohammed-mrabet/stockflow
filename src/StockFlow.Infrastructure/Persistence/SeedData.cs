using Microsoft.EntityFrameworkCore;
using StockFlow.Domain.Entities;

namespace StockFlow.Infrastructure.Persistence;

public static class SeedData
{
    /// <summary>Catalogue de démonstration, ajouté seulement si la base est vide.</summary>
    public static async Task SeedAsync(StockFlowDbContext db, CancellationToken ct = default)
    {
        if (await db.Products.AnyAsync(ct)) return;
        Product[] products =
        [
            new("CLV-001", "Clavier mécanique AZERTY", 690m, 25),
            new("SOU-001", "Souris sans fil", 180m, 40),
            new("ECR-024", "Écran 24 pouces Full HD", 1450m, 12, reorderThreshold: 3),
            new("CAS-010", "Casque audio USB", 320m, 6),
            new("SSD-512", "Disque SSD 512 Go", 590m, 4, reorderThreshold: 5),
            new("HUB-007", "Hub USB-C 7 ports", 260m, 18),
            new("WEB-HD1", "Webcam Full HD", 410m, 9, reorderThreshold: 4),
            new("CBL-HDM", "Câble HDMI 2 m", 60m, 75, reorderThreshold: 20),
        ];
        db.Products.AddRange(products);
        foreach (var movement in products.SelectMany(p => p.DequeueMovements()))
        {
            movement.AttributeTo("données de démonstration");
            db.StockMovements.Add(movement);
        }
        await db.SaveChangesAsync(ct);
    }
}
