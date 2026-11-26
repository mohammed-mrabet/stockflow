using MassTransit;
using Microsoft.EntityFrameworkCore;
using NotifyHub.Consumers;
using NotifyHub.Data;
using StockFlow.ServiceDefaults;

var builder = WebApplication.CreateBuilder(args);

// Traces : le span « consume OrderPlaced » est rattaché à la trace de la requête HTTP qui a créé la commande
// (MassTransit transmet le contexte W3C dans les en-têtes du message RabbitMQ).
builder.AddObservability("notifyhub", NotifyHubTelemetry.Name);

builder.Services.AddDbContext<NotificationsDbContext>(o =>
    o.UseSqlServer(builder.Configuration.GetConnectionString("Notifications"), sql => sql.EnableRetryOnFailure(5)));
builder.Services.AddScoped<IEmailSender, LoggingEmailSender>();
builder.Services.AddScoped<NotificationWriter>();
builder.Services.AddHealthChecks();

builder.Services.AddMassTransit(x =>
{
    x.SetKebabCaseEndpointNameFormatter(); // files RabbitMQ : order-placed, order-cancelled, low-stock-detected
    x.AddConsumer<OrderPlacedConsumer>();
    x.AddConsumer<OrderCancelledConsumer>();
    x.AddConsumer<LowStockDetectedConsumer>();

    // Reprises : 3 nouvelles tentatives espacées (1 s, 5 s, 15 s). En cas d'échec définitif,
    // MassTransit déplace le message dans la file « …_error » au lieu de le perdre.
    x.AddConfigureEndpointsCallback((_, _, cfg) =>
        cfg.UseMessageRetry(r => r.Intervals(TimeSpan.FromSeconds(1), TimeSpan.FromSeconds(5), TimeSpan.FromSeconds(15))));

    x.UsingRabbitMq((context, cfg) =>
    {
        cfg.Host(builder.Configuration["RabbitMq:Host"] ?? "localhost", "/", h =>
        {
            h.Username(builder.Configuration["RabbitMq:Username"] ?? "guest");
            h.Password(builder.Configuration["RabbitMq:Password"] ?? "guest");
        });
        cfg.ConfigureEndpoints(context);
    });
});

var app = builder.Build();

app.MapHealthChecks("/health");
app.MapObservabilityEndpoints();
app.MapGet("/notifications", async (NotificationsDbContext db, int? take, string? type) =>
{
    var query = db.Notifications.AsNoTracking();
    if (!string.IsNullOrWhiteSpace(type)) query = query.Where(n => n.Type == type);
    return await query
        .OrderByDescending(n => n.CreatedAtUtc)
        .Take(Math.Clamp(take ?? 50, 1, 200))
        .ToListAsync();
});

// SQL Server met une vingtaine de secondes à démarrer dans Docker : création du schéma avec plusieurs tentatives.
using (var scope = app.Services.CreateScope())
{
    var db = scope.ServiceProvider.GetRequiredService<NotificationsDbContext>();
    var logger = scope.ServiceProvider.GetRequiredService<ILogger<Program>>();
    for (var attempt = 1; ; attempt++)
    {
        try
        {
            await db.Database.EnsureCreatedAsync();
            break;
        }
        catch (Exception ex) when (attempt < 20)
        {
            logger.LogWarning("SQL Server indisponible (tentative {Attempt}/20) : {Message}", attempt, ex.Message);
            await Task.Delay(TimeSpan.FromSeconds(3));
        }
    }
}

app.Run();
