using Microsoft.EntityFrameworkCore;

namespace NotifyHub.Data;

public class Notification
{
    public Guid Id { get; set; } = Guid.NewGuid();
    /// <summary>Identifiant du message RabbitMQ : garantit qu'un message reçu deux fois ne crée qu'une notification.</summary>
    public Guid MessageId { get; set; }
    public string Type { get; set; } = "";
    public string Recipient { get; set; } = "";
    public string Subject { get; set; } = "";
    public string Body { get; set; } = "";
    public DateTime CreatedAtUtc { get; set; } = DateTime.UtcNow;
}

public class NotificationsDbContext(DbContextOptions<NotificationsDbContext> options) : DbContext(options)
{
    public DbSet<Notification> Notifications => Set<Notification>();

    protected override void OnModelCreating(ModelBuilder modelBuilder)
    {
        modelBuilder.Entity<Notification>(b =>
        {
            b.ToTable("notifications");
            b.HasKey(n => n.Id);
            b.HasIndex(n => n.MessageId).IsUnique();
            b.Property(n => n.Type).HasMaxLength(50);
            b.Property(n => n.Recipient).HasMaxLength(200);
            b.Property(n => n.Subject).HasMaxLength(300);
            b.HasIndex(n => n.CreatedAtUtc);
        });
    }
}
