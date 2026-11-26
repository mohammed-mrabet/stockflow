using System.Diagnostics;
using System.Diagnostics.Metrics;
using Microsoft.EntityFrameworkCore;
using NotifyHub.Data;

namespace NotifyHub.Consumers;

/// <summary>Métriques exposées à Prometheus : notifications envoyées, doublons ignorés, échecs d'envoi.</summary>
public static class NotifyHubTelemetry
{
    public const string Name = "NotifyHub";
    public static readonly ActivitySource Source = new(Name);
    private static readonly Meter Meter = new(Name);
    public static readonly Counter<long> Sent = Meter.CreateCounter<long>("notifyhub.notifications.sent", description: "Notifications envoyées, par type");
    public static readonly Counter<long> Duplicates = Meter.CreateCounter<long>("notifyhub.notifications.duplicates", description: "Messages reçus deux fois et ignorés");
    public static readonly Counter<long> Failures = Meter.CreateCounter<long>("notifyhub.email.failures", description: "Échecs d'envoi (avant nouvelle tentative)");
}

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
        using var activity = NotifyHubTelemetry.Source.StartActivity("SendNotification");
        activity?.SetTag("notification.type", type);
        var typeTag = new KeyValuePair<string, object?>("type", type);

        var id = messageId ?? Guid.NewGuid();
        if (await db.Notifications.AnyAsync(n => n.MessageId == id, ct))
        {
            logger.LogInformation("Message {MessageId} déjà traité : ignoré", id);
            NotifyHubTelemetry.Duplicates.Add(1, typeTag);
            activity?.SetTag("notification.duplicate", true);
            return;
        }

        try
        {
            await email.SendAsync(recipient, subject, body, ct);
        }
        catch (Exception ex)
        {
            NotifyHubTelemetry.Failures.Add(1, typeTag);
            activity?.SetStatus(ActivityStatusCode.Error, ex.Message);
            throw; // MassTransit réessaie, puis place le message dans la file _error
        }

        db.Notifications.Add(new Notification { MessageId = id, Type = type, Recipient = recipient, Subject = subject, Body = body });
        await db.SaveChangesAsync(ct);
        NotifyHubTelemetry.Sent.Add(1, typeTag);
    }
}
