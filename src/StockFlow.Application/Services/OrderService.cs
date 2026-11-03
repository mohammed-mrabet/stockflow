using StockFlow.Application.Abstractions;
using StockFlow.Application.Dtos;
using StockFlow.Contracts;
using StockFlow.Domain.Entities;

namespace StockFlow.Application.Services;

public class OrderService(
    IOrderRepository orders,
    IProductRepository products,
    IUnitOfWork unitOfWork,
    IEventPublisher events)
{
    public async Task<OrderDto> PlaceAsync(PlaceOrderRequest request, CancellationToken ct = default)
    {
        if (request.Items is null || request.Items.Count == 0)
            throw new ValidationException(new Dictionary<string, string[]> { ["items"] = ["La commande doit contenir au moins un produit."] });

        var found = (await products.GetByIdsAsync(request.Items.Select(i => i.ProductId).Distinct(), ct)).ToDictionary(p => p.Id);
        var missing = request.Items.Select(i => i.ProductId).Where(id => !found.ContainsKey(id)).Distinct().ToList();
        if (missing.Count > 0) throw new NotFoundException($"Produit(s) introuvable(s) : {string.Join(", ", missing)}.");

        // Règles métier dans le domaine : stock suffisant pour toutes les lignes, sinon rien n'est réservé.
        var order = Order.Place(request.CustomerEmail, request.Items.Select(i => (found[i.ProductId], i.Quantity)));
        await orders.AddAsync(order, ct);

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
        return OrderDto.From(order);
    }

    public async Task<OrderDto> GetAsync(Guid id, CancellationToken ct = default)
        => OrderDto.From(await orders.GetByIdAsync(id, ct) ?? throw new NotFoundException("Commande introuvable."));

    public async Task<IReadOnlyList<OrderDto>> ListAsync(int page, int pageSize, CancellationToken ct = default)
    {
        page = Math.Max(page, 1);
        pageSize = Math.Clamp(pageSize, 1, 100);
        return (await orders.ListAsync((page - 1) * pageSize, pageSize, ct)).Select(OrderDto.From).ToList();
    }

    public async Task<OrderDto> CancelAsync(Guid id, CancellationToken ct = default)
    {
        var order = await orders.GetByIdAsync(id, ct) ?? throw new NotFoundException("Commande introuvable.");
        var related = (await products.GetByIdsAsync(order.Lines.Select(l => l.ProductId), ct)).ToDictionary(p => p.Id);
        order.Cancel(related);
        await events.PublishAsync(new OrderCancelled(order.Id, order.Reference, order.CustomerEmail, order.CancelledAtUtc!.Value), ct);
        await unitOfWork.SaveChangesAsync(ct);
        return OrderDto.From(order);
    }
}
