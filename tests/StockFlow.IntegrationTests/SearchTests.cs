using System.Net;
using System.Net.Http.Json;
using StockFlow.Application.Dtos;
using StockFlow.Application.Queries;

namespace StockFlow.IntegrationTests;

/// <summary>Les filtres LINQ sont testés en mémoire par les tests unitaires ; ici, on vérifie leur traduction SQL par EF Core.</summary>
[Collection(IntegrationCollection.Name)]
public class SearchTests(StockFlowApiFactory factory)
{
    [Fact]
    public async Task Recherche_insensible_a_la_casse_et_pagination_sur_postgresql()
    {
        var admin = await factory.AdminAsync();
        var tag = Guid.NewGuid().ToString("N")[..6];
        for (var i = 0; i < 5; i++) await StockFlowApiFactory.CreateProductAsync(admin, stock: i, name: $"Lampe {tag} n°{i}");

        var page = await admin.GetFromJsonAsync<PagedResult<ProductDto>>($"/api/products?search=LAMPE%20{tag.ToUpperInvariant()}&sort=-stock&page=2&pageSize=2");

        Assert.Equal(5, page!.TotalCount);
        Assert.Equal(2, page.Page);
        Assert.Equal([2, 1], page.Items.Select(p => p.StockQuantity));
    }

    [Fact]
    public async Task Filtres_des_commandes_et_du_journal()
    {
        var admin = await factory.AdminAsync();
        var seller = await factory.SellerAsync();
        var product = await StockFlowApiFactory.CreateProductAsync(admin, stock: 20);
        var email = $"filtre-{Guid.NewGuid():N}@exemple.ma";

        var kept = await (await seller.PostAsJsonAsync("/api/orders", new PlaceOrderRequest(email, [new PlaceOrderItem(product.Id, 1)]))).Content.ReadFromJsonAsync<OrderDto>();
        var cancelled = await (await seller.PostAsJsonAsync("/api/orders", new PlaceOrderRequest(email, [new PlaceOrderItem(product.Id, 2)]))).Content.ReadFromJsonAsync<OrderDto>();
        await seller.PostAsync($"/api/orders/{cancelled!.Id}/cancel", null);

        var byEmail = await seller.GetFromJsonAsync<PagedResult<OrderDto>>($"/api/orders?search={email.ToUpperInvariant()}");
        Assert.Equal(2, byEmail!.TotalCount);
        Assert.Equal(cancelled.Id, byEmail.Items[0].Id); // la plus récente d'abord

        var onlyCancelled = await seller.GetFromJsonAsync<PagedResult<OrderDto>>($"/api/orders?search={email}&status=Cancelled");
        Assert.Equal(cancelled.Id, Assert.Single(onlyCancelled!.Items).Id);

        var today = DateTime.UtcNow.ToString("yyyy-MM-dd");
        var fromToday = await seller.GetFromJsonAsync<PagedResult<OrderDto>>($"/api/orders?search={email}&from={today}");
        Assert.Equal(2, fromToday!.TotalCount);

        var byReference = await seller.GetFromJsonAsync<PagedResult<StockMovementDto>>($"/api/stock-movements?search={kept!.Reference.ToLowerInvariant()}");
        Assert.Equal("Sale", Assert.Single(byReference!.Items).Type);

        var badStatus = await seller.GetAsync("/api/orders?status=Inconnu");
        Assert.Equal(HttpStatusCode.BadRequest, badStatus.StatusCode);
    }

    [Fact]
    public async Task Tableau_de_bord_calcule_par_postgresql()
    {
        var admin = await factory.AdminAsync();
        var dashboard = await admin.GetFromJsonAsync<DashboardDto>("/api/dashboard");

        Assert.True(dashboard!.ProductCount >= 8); // catalogue de démonstration
        Assert.True(dashboard.StockValue > 0);
        Assert.Equal(7, dashboard.Last7Days.Count);
        Assert.Equal(DateOnly.FromDateTime(DateTime.UtcNow), dashboard.Last7Days[^1].Day);
    }
}
