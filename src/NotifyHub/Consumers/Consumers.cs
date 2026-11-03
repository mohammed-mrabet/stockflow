using System.Globalization;
using MassTransit;
using StockFlow.Contracts;

namespace NotifyHub.Consumers;

public class OrderPlacedConsumer(NotificationWriter writer) : IConsumer<OrderPlaced>
{
    private static readonly CultureInfo Fr = CultureInfo.GetCultureInfo("fr-FR");

    public Task Consume(ConsumeContext<OrderPlaced> context)
    {
        var m = context.Message;
        var lines = string.Join("\n", m.Lines.Select(l => $"- {l.Quantity} × {l.ProductName} ({l.UnitPrice.ToString("N2", Fr)} DH)"));
        return writer.WriteAsync(context.MessageId, "OrderPlaced", m.CustomerEmail,
            $"Confirmation de votre commande {m.Reference}",
            $"Bonjour,\n\nNous avons bien reçu votre commande {m.Reference} :\n{lines}\n\nTotal : {m.Total.ToString("N2", Fr)} DH.",
            context.CancellationToken);
    }
}

public class OrderCancelledConsumer(NotificationWriter writer) : IConsumer<OrderCancelled>
{
    public Task Consume(ConsumeContext<OrderCancelled> context)
    {
        var m = context.Message;
        return writer.WriteAsync(context.MessageId, "OrderCancelled", m.CustomerEmail,
            $"Annulation de votre commande {m.Reference}",
            $"Bonjour,\n\nVotre commande {m.Reference} a bien été annulée.", context.CancellationToken);
    }
}

public class LowStockDetectedConsumer(NotificationWriter writer, IConfiguration config) : IConsumer<LowStockDetected>
{
    public Task Consume(ConsumeContext<LowStockDetected> context)
    {
        var m = context.Message;
        return writer.WriteAsync(context.MessageId, "LowStock", config["Notifications:StockManagerEmail"] ?? "stock@stockflow.local",
            $"Stock bas : {m.Sku}",
            $"Le produit {m.ProductName} ({m.Sku}) n'a plus que {m.StockQuantity} unité(s) (seuil : {m.ReorderThreshold}).",
            context.CancellationToken);
    }
}
