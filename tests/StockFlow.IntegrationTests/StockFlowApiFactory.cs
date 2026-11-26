using System.Net.Http.Headers;
using System.Net.Http.Json;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;
using StockFlow.Api.Endpoints;
using StockFlow.Application.Dtos;
using Testcontainers.PostgreSql;
using Testcontainers.RabbitMq;

namespace StockFlow.IntegrationTests;

/// <summary>
/// Démarre PostgreSQL 16 et RabbitMQ 3.13 dans des conteneurs jetables, puis l'API complète
/// (migrations EF Core, outbox MassTransit, JWT) dans le processus de test.
/// Les conteneurs sont partagés par tous les tests de la collection et supprimés à la fin.
/// </summary>
public class StockFlowApiFactory : WebApplicationFactory<Program>, IAsyncLifetime
{
    private readonly PostgreSqlContainer _postgres = new PostgreSqlBuilder().WithImage("postgres:16-alpine").Build();
    private readonly RabbitMqContainer _rabbitMq = new RabbitMqBuilder().WithImage("rabbitmq:3.13-management-alpine").Build();

    public string RabbitMqConnectionString => _rabbitMq.GetConnectionString();

    public Task InitializeAsync() => Task.WhenAll(_postgres.StartAsync(), _rabbitMq.StartAsync());

    protected override void ConfigureWebHost(IWebHostBuilder builder)
    {
        var amqp = new Uri(_rabbitMq.GetConnectionString());
        var credentials = amqp.UserInfo.Split(':');
        builder.UseSetting("ConnectionStrings:StockFlow", _postgres.GetConnectionString());
        builder.UseSetting("RabbitMq:Host", amqp.Host);
        builder.UseSetting("RabbitMq:Port", amqp.Port.ToString());
        builder.UseSetting("RabbitMq:Username", Uri.UnescapeDataString(credentials[0]));
        builder.UseSetting("RabbitMq:Password", Uri.UnescapeDataString(credentials[1]));
    }

    async Task IAsyncLifetime.DisposeAsync()
    {
        await DisposeAsync();
        await _postgres.DisposeAsync();
        await _rabbitMq.DisposeAsync();
    }

    public async Task<HttpClient> ClientAsync(string username, string password)
    {
        var client = CreateClient();
        var response = await client.PostAsJsonAsync("/api/auth/token", new LoginRequest(username, password));
        response.EnsureSuccessStatusCode();
        var token = await response.Content.ReadFromJsonAsync<LoginResponse>();
        client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", token!.AccessToken);
        return client;
    }

    public Task<HttpClient> AdminAsync() => ClientAsync("admin", "admin123");
    public Task<HttpClient> SellerAsync() => ClientAsync("vendeur", "vendeur123");

    /// <summary>Produit propre au test (SKU unique) : les tests ne dépendent pas les uns des autres.</summary>
    public static async Task<ProductDto> CreateProductAsync(HttpClient admin, int stock, decimal price = 100m, string? name = null)
    {
        var sku = "IT-" + Guid.NewGuid().ToString("N")[..8].ToUpperInvariant();
        var response = await admin.PostAsJsonAsync("/api/products", new CreateProductRequest(sku, name ?? $"Article {sku}", price, stock, 2));
        response.EnsureSuccessStatusCode();
        return (await response.Content.ReadFromJsonAsync<ProductDto>())!;
    }
}

[CollectionDefinition(Name)]
public class IntegrationCollection : ICollectionFixture<StockFlowApiFactory>
{
    public const string Name = "API + PostgreSQL + RabbitMQ";
}
