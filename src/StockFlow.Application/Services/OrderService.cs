using StockFlow.Application.Abstractions;
using StockFlow.Application.Dtos;
using StockFlow.Application.Idempotency;
using StockFlow.Application.Queries;
using StockFlow.Contracts;
using StockFlow.Domain.Entities;
using StockFlow.Domain.Exceptions;

namespace StockFlow.Application.Services;

public class OrderService(
    IOrderRepository orders,
    IProductRepository products,
    IIdempotencyStore idempotency,
    IUnitOfWork unitOfWork,
    IEventPublisher events,
    ICurrentUser currentUser,
    TimeProvider clock)
{
    /// <summary>
    /// Passe une commande. Avec une clé d'idempotence, renvoyer la même requête ne crée pas une seconde commande :
    /// la commande déjà créée est renvoyée (<see cref="PlaceOrderResult.Replayed"/> = true).
    /// </summary>
    public async Task<PlaceOrderResult> PlaceAsync(PlaceOrderRequest request, string? idempotencyKey = null, CancellationToken ct = default)
    {
        using var activity = StockFlowTelemetry.Source.StartActivity("PlaceOrder");
        activity?.SetTag("order.lines", request.Items?.Count ?? 0);

        if (request.Items is null || request.Items.Count == 0)
            throw Rejected("validation", new ValidationException(new Dictionary<string, string[]> { ["items"] = ["La commande doit contenir au moins un produit."] }));

        var key = NormalizeKey(idempotencyKey);
        var scope = currentUser.Name ?? "anonyme";
        var requestHash = key is null ? null : IdempotencyRecord.HashOf(request);
        if (key is not null)
        {
            activity?.SetTag("idempotency.key_present", true);
            var existing = await idempotency.FindAsync(scope, key, ct);
            if (existing is not null)
            {
                if (existing.RequestHash != requestHash)
                    throw Rejected("idempotency_key_reused", new IdempotencyKeyReuseException(
                        "Cette clé d'idempotence a déjà servi pour une commande différente. Générez une nouvelle clé pour une nouvelle commande."));

                var previous = await orders.GetByIdAsync(existing.OrderId, ct)
                    ?? throw new NotFoundException("La commande associée à cette clé d'idempotence est introuvable.");
                StockFlowTelemetry.IdempotentReplays.Add(1);
                activity?.SetTag("idempotency.replayed", true);
                activity?.SetTag("order.reference", previous.Reference);
                return new PlaceOrderResult(OrderDto.From(previous), Replayed: true);
            }
        }

        var found = (await products.GetByIdsAsync(request.Items.Select(i => i.ProductId).Distinct(), ct)).ToDictionary(p => p.Id);
        var missing = request.Items.Select(i => i.ProductId).Where(id => !found.ContainsKey(id)).Distinct().ToList();
        if (missing.Count > 0) throw Rejected("unknown_product", new NotFoundException($"Produit(s) introuvable(s) : {string.Join(", ", missing)}."));

        // Règles métier dans le domaine : stock suffisant pour toutes les lignes, sinon rien n'est réservé.
        Order order;
        try
        {
            order = Order.Place(request.CustomerEmail, request.Items.Select(i => (found[i.ProductId], i.Quantity)));
        }
        catch (InsufficientStockException ex) { throw Rejected("insufficient_stock", ex); }
        catch (DomainException ex) { throw Rejected("business_rule", ex); }

        await orders.AddAsync(order, ct);
        if (key is not null)
            await idempotency.AddAsync(new IdempotencyRecord(scope, key, requestHash!, order.Id, clock.GetUtcNow().UtcDateTime), ct);

        // Les événements sont publiés avec l'enregistrement : avec l'outbox de MassTransit,
        // ils ne partent vers RabbitMQ que si la transaction en base réussit.
        await events.PublishAsync(new OrderPlaced(
            order.Id, order.Reference, order.CustomerEmail, order.Total,
            order.Lines.Select(l => new OrderPlacedLine(l.Sku, l.ProductName, l.Quantity, l.UnitPrice)).ToList(),
            order.CreatedAtUtc), ct);

        foreach (var product in found.Values.Where(p => p.NeedsRestock))
        {
            await events.PublishAsync(new LowStockDetected(product.Id, product.Sku, product.Name, product.StockQuantity, product.ReorderThreshold), ct);
        }

        await unitOfWork.SaveChangesAsync(ct);

        StockFlowTelemetry.OrdersPlaced.Add(1);
        StockFlowTelemetry.OrderValue.Record((double)order.Total);
        activity?.SetTag("order.reference", order.Reference);
        return new PlaceOrderResult(OrderDto.From(order), Replayed: false);
    }

    public async Task<OrderDto> GetAsync(Guid id, CancellationToken ct = default)
        => OrderDto.From(await orders.GetByIdAsync(id, ct) ?? throw new NotFoundException("Commande introuvable."));

    public async Task<PagedResult<OrderDto>> SearchAsync(OrderQuery query, CancellationToken ct = default)
        => (await orders.SearchAsync(query, ct)).Map(OrderDto.From);

    public async Task<OrderDto> CancelAsync(Guid id, CancellationToken ct = default)
    {
        using var activity = StockFlowTelemetry.Source.StartActivity("CancelOrder");
        var order = await orders.GetByIdAsync(id, ct) ?? throw new NotFoundException("Commande introuvable.");
        activity?.SetTag("order.reference", order.Reference);
        var related = (await products.GetByIdsAsync(order.Lines.Select(l => l.ProductId), ct)).ToDictionary(p => p.Id);
        order.Cancel(related);
        await events.PublishAsync(new OrderCancelled(order.Id, order.Reference, order.CustomerEmail, order.CancelledAtUtc!.Value), ct);
        await unitOfWork.SaveChangesAsync(ct);
        StockFlowTelemetry.OrdersCancelled.Add(1);
        return OrderDto.From(order);
    }

    private static string? NormalizeKey(string? key)
    {
        if (string.IsNullOrWhiteSpace(key)) return null;
        key = key.Trim();
        if (key.Length > IdempotencyRecord.MaxKeyLength || key.Any(char.IsControl))
            throw new ValidationException(new Dictionary<string, string[]>
            {
                ["Idempotency-Key"] = [$"La clé d'idempotence doit contenir au plus {IdempotencyRecord.MaxKeyLength} caractères imprimables."],
            });
        return key;
    }

    private static Exception Rejected(string reason, Exception exception)
    {
        StockFlowTelemetry.OrdersRejected.Add(1, new KeyValuePair<string, object?>("reason", reason));
        return exception;
    }
}
