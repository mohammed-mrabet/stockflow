using Microsoft.EntityFrameworkCore;
using NotifyHub.Data;

namespace NotifyHub.Consumers;

public interface IEmailSender
{
    Task SendAsync(string to, string subject, string body, CancellationToken ct);
}

/// <summary>Envoi simulé : le message est journalisé au lieu d'être envoyé (remplaçable par SMTP ou SendGrid).
/// Les adresses en « @invalid.test » provoquent une erreur, pour démontrer les reprises et la file d'erreur.</summary>
public class LoggingEmailSender(ILogger<LoggingEmailSender> logger) : IEmailSender
{
    public Task SendAsync(string to, string subject, string body, CancellationToken ct)
    {
        if (to.EndsWith("@invalid.test", StringComparison.OrdinalIgnoreCase))
            throw new InvalidOperationException($"Serveur de messagerie : destinataire {to} refusé.");
        logger.LogInformation("📧 E-mail à {To} : {Subject}", to, subject);
        return Task.CompletedTask;
    }
}

/// <summary>Enregistre la notification puis l'envoie, en ignorant un message déjà traité (idempotence).</summary>
public class NotificationWriter(NotificationsDbContext db, IEmailSender email, ILogger<NotificationWriter> logger)
{
    public async Task WriteAsync(Guid? messageId, string type, string recipient, string subject, string body, CancellationToken ct)
    {
        var id = messageId ?? Guid.NewGuid();
        if (await db.Notifications.AnyAsync(n => n.MessageId == id, ct))
        {
            logger.LogInformation("Message {MessageId} déjà traité : ignoré", id);
            return;
        }

        await email.SendAsync(recipient, subject, body, ct);
        db.Notifications.Add(new Notification { MessageId = id, Type = type, Recipient = recipient, Subject = subject, Body = body });
        await db.SaveChangesAsync(ct);
    }
}
