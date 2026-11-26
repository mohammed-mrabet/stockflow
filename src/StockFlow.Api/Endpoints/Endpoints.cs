using Microsoft.AspNetCore.Mvc;
using Microsoft.Extensions.Options;
using StockFlow.Api.Auth;
using StockFlow.Application.Dtos;
using StockFlow.Application.Queries;
using StockFlow.Application.Services;
using StockFlow.Domain.Entities;

namespace StockFlow.Api.Endpoints;

public record LoginRequest(string Username, string Password);
public record LoginResponse(string AccessToken, DateTime ExpiresAtUtc, string Role);

public static class StockFlowEndpoints
{
    public const string IdempotencyKeyHeader = "Idempotency-Key";
    public const string IdempotentReplayHeader = "Idempotent-Replayed";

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

        // ---------- Produits ----------
        var products = app.MapGroup("/api/products").WithTags("Produits").RequireAuthorization();

        products.MapGet("/", (string? search, bool? lowStock, string? sort, int? page, int? pageSize, ProductService service, CancellationToken ct) =>
                service.SearchAsync(new ProductQuery(search, lowStock ?? false, sort, page ?? 1, pageSize ?? 20), ct))
            .WithSummary("Rechercher des produits (search : SKU ou nom ; lowStock ; sort : sku, name, stock, -stock, price, -price ; pagination)");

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
            .WithSummary("Réceptionner de la marchandise (référence du bon de livraison facultative)")
            .RequireAuthorization(p => p.RequireRole(Roles.Admin));

        products.MapPost("/{id:guid}/inventory", (Guid id, InventoryCountRequest request, ProductService service, CancellationToken ct) =>
                service.CountInventoryAsync(id, request, ct))
            .WithSummary("Inventaire : remplacer le stock par la quantité comptée, avec le motif de l'écart")
            .RequireAuthorization(p => p.RequireRole(Roles.Admin));

        products.MapGet("/{id:guid}/movements", (Guid id, int? page, int? pageSize, ProductService service, CancellationToken ct) =>
                service.SearchMovementsAsync(new StockMovementQuery(ProductId: id, Page: page ?? 1, PageSize: pageSize ?? 20), ct))
            .WithSummary("Historique des mouvements de stock d'un produit (du plus récent au plus ancien)");

        // ---------- Journal des stocks ----------
        app.MapGet("/api/stock-movements", (Guid? productId, StockMovementType? type, string? search, DateTime? from, DateTime? to,
                    int? page, int? pageSize, ProductService service, CancellationToken ct) =>
                service.SearchMovementsAsync(new StockMovementQuery(productId, type, search, ToUtc(from), ToUtc(to), page ?? 1, pageSize ?? 20), ct))
            .WithTags("Mouvements de stock")
            .WithSummary("Journal de tous les mouvements (type : InitialStock, Restock, Sale, Cancellation, Adjustment ; search : SKU ou référence)")
            .RequireAuthorization();

        // ---------- Commandes ----------
        var orders = app.MapGroup("/api/orders").WithTags("Commandes").RequireAuthorization();

        orders.MapGet("/", (string? search, OrderStatus? status, DateTime? from, DateTime? to, int? page, int? pageSize,
                    OrderService service, CancellationToken ct) =>
                service.SearchAsync(new OrderQuery(search, status, ToUtc(from), ToUtc(to), page ?? 1, pageSize ?? 20), ct))
            .WithSummary("Rechercher des commandes (search : référence ou e-mail ; status : Confirmed, Cancelled ; période ; pagination)");

        orders.MapGet("/{id:guid}", (Guid id, OrderService service, CancellationToken ct) => service.GetAsync(id, ct))
            .WithSummary("Détail d'une commande");

        orders.MapPost("/", async (PlaceOrderRequest request, [FromHeader(Name = IdempotencyKeyHeader)] string? idempotencyKey,
                    HttpContext http, OrderService service, CancellationToken ct) =>
            {
                var result = await service.PlaceAsync(request, idempotencyKey, ct);
                // Une requête rejouée reçoit la même réponse que la première, signalée par un en-tête.
                if (result.Replayed) http.Response.Headers[IdempotentReplayHeader] = "true";
                return Results.Created($"/api/orders/{result.Order.Id}", result.Order);
            })
            .WithSummary("Passer une commande. En-tête facultatif Idempotency-Key : renvoyer la même requête ne crée pas de doublon");

        orders.MapPost("/{id:guid}/cancel", (Guid id, OrderService service, CancellationToken ct) => service.CancelAsync(id, ct))
            .WithSummary("Annuler une commande : remet le stock et publie OrderCancelled");

        // ---------- Tableau de bord ----------
        app.MapGet("/api/dashboard", (DashboardService service, CancellationToken ct) => service.GetAsync(ct))
            .WithTags("Tableau de bord")
            .WithSummary("Indicateurs : valeur du stock, produits à réapprovisionner, ventes des dernières 24 h et des 7 derniers jours")
            .RequireAuthorization();
    }

    // Une date sans fuseau (?from=2027-01-18) est interprétée comme UTC : PostgreSQL refuse de comparer
    // une colonne « timestamp with time zone » à une date de type Unspecified.
    private static DateTime? ToUtc(DateTime? value) => value switch
    {
        null => null,
        { Kind: DateTimeKind.Utc } v => v,
        { Kind: DateTimeKind.Local } v => v.ToUniversalTime(),
        { } v => DateTime.SpecifyKind(v, DateTimeKind.Utc),
    };
}
