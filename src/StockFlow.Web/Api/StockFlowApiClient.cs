using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Text.Json;
using Microsoft.AspNetCore.Components.Authorization;

namespace StockFlow.Web.Api;

/// <summary>
/// Client HTTP de l'API StockFlow. Le jeton JWT obtenu à la connexion est conservé dans le cookie
/// d'authentification (chiffré) du back-office, puis ajouté à chaque appel.
/// </summary>
public class StockFlowApiClient(HttpClient http, AuthenticationStateProvider authentication)
{
    public const string AccessTokenClaim = "access_token";
    private static readonly JsonSerializerOptions Json = new(JsonSerializerDefaults.Web);

    // ---------- Authentification (sans jeton) ----------
    public async Task<LoginResponse?> LoginAsync(string username, string password, CancellationToken ct = default)
    {
        using var response = await http.PostAsJsonAsync("api/auth/token", new { username, password }, ct);
        if (response.StatusCode == HttpStatusCode.Unauthorized) return null;
        await EnsureSuccessAsync(response, ct);
        return await response.Content.ReadFromJsonAsync<LoginResponse>(Json, ct);
    }

    // ---------- Tableau de bord ----------
    public Task<Dashboard> GetDashboardAsync(CancellationToken ct = default) => GetAsync<Dashboard>("api/dashboard", ct);

    // ---------- Produits ----------
    public Task<PagedResult<Product>> SearchProductsAsync(string? search, bool lowStock, string? sort, int page, int pageSize = 20, CancellationToken ct = default)
        => GetAsync<PagedResult<Product>>(Url("api/products", ("search", search), ("lowStock", lowStock ? "true" : null), ("sort", sort),
            ("page", page.ToString()), ("pageSize", pageSize.ToString())), ct);

    public Task<Product> GetProductAsync(Guid id, CancellationToken ct = default) => GetAsync<Product>($"api/products/{id}", ct);

    public Task<Product> CreateProductAsync(CreateProduct request, CancellationToken ct = default)
        => SendAsync<Product>(HttpMethod.Post, "api/products", request, ct);

    public Task<Product> RestockAsync(Guid id, int quantity, string? reference, CancellationToken ct = default)
        => SendAsync<Product>(HttpMethod.Post, $"api/products/{id}/restock", new { quantity, reference }, ct);

    public Task<Product> CountInventoryAsync(Guid id, int countedQuantity, string reason, CancellationToken ct = default)
        => SendAsync<Product>(HttpMethod.Post, $"api/products/{id}/inventory", new { countedQuantity, reason }, ct);

    // ---------- Mouvements ----------
    public Task<PagedResult<StockMovement>> SearchMovementsAsync(Guid? productId, string? type, string? search, int page, int pageSize = 20, CancellationToken ct = default)
        => GetAsync<PagedResult<StockMovement>>(Url("api/stock-movements", ("productId", productId?.ToString()), ("type", type),
            ("search", search), ("page", page.ToString()), ("pageSize", pageSize.ToString())), ct);

    // ---------- Commandes ----------
    public Task<PagedResult<Order>> SearchOrdersAsync(string? search, string? status, int page, int pageSize = 15, CancellationToken ct = default)
        => GetAsync<PagedResult<Order>>(Url("api/orders", ("search", search), ("status", status),
            ("page", page.ToString()), ("pageSize", pageSize.ToString())), ct);

    /// <summary>La clé d'idempotence est générée une fois par formulaire : un double clic ou un nouvel essai ne crée pas de doublon.</summary>
    public async Task<PlacedOrder> PlaceOrderAsync(PlaceOrder request, string idempotencyKey, CancellationToken ct = default)
    {
        using var message = await RequestAsync(HttpMethod.Post, "api/orders", request);
        message.Headers.Add("Idempotency-Key", idempotencyKey);
        using var response = await http.SendAsync(message, ct);
        await EnsureSuccessAsync(response, ct);
        var order = (await response.Content.ReadFromJsonAsync<Order>(Json, ct))!;
        return new PlacedOrder(order, response.Headers.Contains("Idempotent-Replayed"));
    }

    public Task<Order> CancelOrderAsync(Guid id, CancellationToken ct = default)
        => SendAsync<Order>(HttpMethod.Post, $"api/orders/{id}/cancel", null, ct);

    // ---------- Plomberie ----------
    private async Task<T> GetAsync<T>(string url, CancellationToken ct) => await SendAsync<T>(HttpMethod.Get, url, null, ct);

    private async Task<T> SendAsync<T>(HttpMethod method, string url, object? body, CancellationToken ct)
    {
        using var message = await RequestAsync(method, url, body);
        using var response = await http.SendAsync(message, ct);
        await EnsureSuccessAsync(response, ct);
        return (await response.Content.ReadFromJsonAsync<T>(Json, ct))!;
    }

    private async Task<HttpRequestMessage> RequestAsync(HttpMethod method, string url, object? body)
    {
        var state = await authentication.GetAuthenticationStateAsync();
        var token = state.User.FindFirst(AccessTokenClaim)?.Value ?? throw new SessionExpiredException();
        var message = new HttpRequestMessage(method, url);
        message.Headers.Authorization = new AuthenticationHeaderValue("Bearer", token);
        if (body is not null) message.Content = JsonContent.Create(body, options: Json);
        return message;
    }

    private static async Task EnsureSuccessAsync(HttpResponseMessage response, CancellationToken ct)
    {
        if (response.IsSuccessStatusCode) return;
        if (response.StatusCode == HttpStatusCode.Unauthorized) throw new SessionExpiredException();

        ProblemDetailsBody? problem = null;
        try { problem = await response.Content.ReadFromJsonAsync<ProblemDetailsBody>(Json, ct); }
        catch (JsonException) { } // corps vide ou non JSON
        catch (NotSupportedException) { }

        var title = problem?.Title ?? response.StatusCode switch
        {
            HttpStatusCode.Forbidden => "Action réservée à l'administrateur.",
            HttpStatusCode.NotFound => "Élément introuvable.",
            _ => $"Erreur {(int)response.StatusCode}",
        };
        throw new ApiException((int)response.StatusCode, title, problem?.Detail, problem?.Errors);
    }

    private static string Url(string path, params (string Name, string? Value)[] query)
    {
        var parts = query.Where(q => !string.IsNullOrWhiteSpace(q.Value)).Select(q => $"{q.Name}={Uri.EscapeDataString(q.Value!)}");
        var qs = string.Join("&", parts);
        return qs.Length == 0 ? path : $"{path}?{qs}";
    }

    private sealed record ProblemDetailsBody(string? Title, string? Detail, Dictionary<string, string[]>? Errors);
}

/// <summary>Lecture des notifications enregistrées par le microservice NotifyHub (réseau interne).</summary>
public class NotifyHubClient(HttpClient http)
{
    public async Task<IReadOnlyList<Notification>> ListAsync(string? type, int take = 50, CancellationToken ct = default)
    {
        var url = $"notifications?take={take}" + (string.IsNullOrWhiteSpace(type) ? "" : $"&type={Uri.EscapeDataString(type)}");
        return await http.GetFromJsonAsync<List<Notification>>(url, ct) ?? [];
    }
}
