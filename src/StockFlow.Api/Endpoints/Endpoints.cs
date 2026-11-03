using Microsoft.Extensions.Options;
using StockFlow.Api.Auth;
using StockFlow.Application.Dtos;
using StockFlow.Application.Services;

namespace StockFlow.Api.Endpoints;

public record LoginRequest(string Username, string Password);
public record LoginResponse(string AccessToken, DateTime ExpiresAtUtc, string Role);

public static class StockFlowEndpoints
{
    public static void MapStockFlowEndpoints(this WebApplication app)
    {
        app.MapPost("/api/auth/token", (LoginRequest request, IOptions<List<DemoUser>> users, TokenService tokens) =>
            {
                var user = users.Value.FirstOrDefault(u => u.Username == request.Username && u.Password == request.Password);
                if (user is null) return Results.Unauthorized();
                var (token, expires) = tokens.Create(user.Username, user.Role);
                return Results.Ok(new LoginResponse(token, expires, user.Role));
            })
            .WithTags("Authentification")
            .WithSummary("Obtenir un jeton JWT")
            .AllowAnonymous();

        var products = app.MapGroup("/api/products").WithTags("Produits").RequireAuthorization();

        products.MapGet("/", (bool? lowStock, ProductService service, CancellationToken ct) => service.ListAsync(lowStock ?? false, ct))
            .WithSummary("Lister les produits (lowStock=true : seulement ceux à réapprovisionner)");

        products.MapGet("/{id:guid}", (Guid id, ProductService service, CancellationToken ct) => service.GetAsync(id, ct))
            .WithSummary("Détail d'un produit");

        products.MapPost("/", async (CreateProductRequest request, ProductService service, CancellationToken ct) =>
            {
                var product = await service.CreateAsync(request, ct);
                return Results.Created($"/api/products/{product.Id}", product);
            })
            .WithSummary("Créer un produit")
            .RequireAuthorization(p => p.RequireRole(Roles.Admin));

        products.MapPost("/{id:guid}/restock", (Guid id, AdjustStockRequest request, ProductService service, CancellationToken ct) =>
                service.RestockAsync(id, request, ct))
            .WithSummary("Réapprovisionner un produit")
            .RequireAuthorization(p => p.RequireRole(Roles.Admin));

        var orders = app.MapGroup("/api/orders").WithTags("Commandes").RequireAuthorization();

        orders.MapGet("/", (int? page, int? pageSize, OrderService service, CancellationToken ct) => service.ListAsync(page ?? 1, pageSize ?? 20, ct))
            .WithSummary("Lister les commandes (paginé)");

        orders.MapGet("/{id:guid}", (Guid id, OrderService service, CancellationToken ct) => service.GetAsync(id, ct))
            .WithSummary("Détail d'une commande");

        orders.MapPost("/", async (PlaceOrderRequest request, OrderService service, CancellationToken ct) =>
            {
                var order = await service.PlaceAsync(request, ct);
                return Results.Created($"/api/orders/{order.Id}", order);
            })
            .WithSummary("Passer une commande : réserve le stock et publie l'événement OrderPlaced");

        orders.MapPost("/{id:guid}/cancel", (Guid id, OrderService service, CancellationToken ct) => service.CancelAsync(id, ct))
            .WithSummary("Annuler une commande : remet le stock et publie OrderCancelled");
    }
}
