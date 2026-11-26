using MassTransit;
using Microsoft.EntityFrameworkCore;
using StockFlow.Application.Idempotency;
using StockFlow.Domain.Entities;

namespace StockFlow.Infrastructure.Persistence;

public class StockFlowDbContext(DbContextOptions<StockFlowDbContext> options) : DbContext(options)
{
    public DbSet<Product> Products => Set<Product>();
    public DbSet<Order> Orders => Set<Order>();
    public DbSet<StockMovement> StockMovements => Set<StockMovement>();
    public DbSet<IdempotencyRecord> IdempotencyKeys => Set<IdempotencyRecord>();

    protected override void OnModelCreating(ModelBuilder modelBuilder)
    {
        modelBuilder.Entity<Product>(b =>
        {
            b.ToTable("products");
            b.HasKey(p => p.Id);
            b.Property(p => p.Id).ValueGeneratedNever();
            b.Property(p => p.Sku).HasMaxLength(32).IsRequired();
            b.HasIndex(p => p.Sku).IsUnique();
            b.Property(p => p.Name).HasMaxLength(200).IsRequired();
            b.Property(p => p.UnitPrice).HasPrecision(12, 2);
            // Concurrence optimiste via la colonne système xmin de PostgreSQL :
            // si deux commandes modifient le même stock en même temps, la seconde échoue au lieu d'écraser la première.
            b.Property(p => p.Version).IsRowVersion();
        });

        modelBuilder.Entity<Order>(b =>
        {
            b.ToTable("orders");
            b.HasKey(o => o.Id);
            b.Property(o => o.Id).ValueGeneratedNever();
            b.Property(o => o.Reference).HasMaxLength(40).IsRequired();
            b.HasIndex(o => o.Reference).IsUnique();
            b.Property(o => o.CustomerEmail).HasMaxLength(200).IsRequired();
            b.Property(o => o.Status).HasConversion<string>().HasMaxLength(20);
            b.HasIndex(o => o.CreatedAtUtc);
            b.HasMany(o => o.Lines).WithOne().HasForeignKey(l => l.OrderId).OnDelete(DeleteBehavior.Cascade);
            b.Navigation(o => o.Lines).UsePropertyAccessMode(PropertyAccessMode.Field);
        });

        modelBuilder.Entity<OrderLine>(b =>
        {
            b.ToTable("order_lines");
            b.HasKey(l => l.Id);
            b.Property(l => l.Id).ValueGeneratedNever();
            b.Property(l => l.Sku).HasMaxLength(32);
            b.Property(l => l.ProductName).HasMaxLength(200);
            b.Property(l => l.UnitPrice).HasPrecision(12, 2);
        });

        modelBuilder.Entity<StockMovement>(b =>
        {
            b.ToTable("stock_movements");
            b.HasKey(m => m.Id);
            b.Property(m => m.Id).ValueGeneratedNever();
            b.Property(m => m.Sku).HasMaxLength(32);
            b.Property(m => m.Type).HasConversion<string>().HasMaxLength(20);
            b.Property(m => m.Reference).HasMaxLength(Product.MaxReferenceLength);
            b.Property(m => m.Reason).HasMaxLength(Product.MaxReasonLength);
            b.Property(m => m.PerformedBy).HasMaxLength(100);
            // Historique d'un produit (le plus récent d'abord) et journal global trié par date.
            b.HasIndex(m => new { m.ProductId, m.OccurredAtUtc });
            b.HasIndex(m => m.OccurredAtUtc);
            b.HasOne<Product>().WithMany().HasForeignKey(m => m.ProductId).OnDelete(DeleteBehavior.Restrict);
        });

        modelBuilder.Entity<IdempotencyRecord>(b =>
        {
            b.ToTable("idempotency_keys");
            // La clé primaire composite garantit qu'une clé n'est enregistrée qu'une fois par utilisateur,
            // même si deux requêtes identiques arrivent au même instant.
            b.HasKey(r => new { r.Scope, r.Key });
            b.Property(r => r.Scope).HasMaxLength(100);
            b.Property(r => r.Key).HasMaxLength(IdempotencyRecord.MaxKeyLength);
            b.Property(r => r.RequestHash).HasMaxLength(64);
            b.HasIndex(r => r.CreatedAtUtc);
        });

        // Tables de l'outbox MassTransit : les événements sont enregistrés dans la même transaction que la commande,
        // puis envoyés à RabbitMQ. Pas de commande sans événement, ni d'événement sans commande.
        modelBuilder.AddInboxStateEntity();
        modelBuilder.AddOutboxMessageEntity();
        modelBuilder.AddOutboxStateEntity();
    }
}
