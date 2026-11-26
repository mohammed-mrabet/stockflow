using System.Net;
using System.Net.Http.Json;
using StockFlow.Application.Dtos;
using StockFlow.Application.Queries;

namespace StockFlow.IntegrationTests;

[Collection(IntegrationCollection.Name)]
public class OrderingTests(StockFlowApiFactory factory)
{
    private static PlaceOrderRequest OneOf(Guid productId, int quantity = 1) => new("client@exemple.ma", [new PlaceOrderItem(productId, quantity)]);

    private static async Task<int> StockOf(HttpClient client, Guid productId)
        => (await client.GetFromJsonAsync<ProductDto>($"/api/products/{productId}"))!.StockQuantity;

    [Fact]
    public async Task Commandes_simultanees_sur_la_derniere_unite_une_seule_reussit()
    {
        var admin = await factory.AdminAsync();
        var seller = await factory.SellerAsync();
        var product = await StockFlowApiFactory.CreateProductAsync(admin, stock: 1);

        // 8 vendeurs commandent la dernière unité au même moment.
        var responses = await Task.WhenAll(Enumerable.Range(0, 8).Select(_ => seller.PostAsJsonAsync("/api/orders", OneOf(product.Id))));

        Assert.Single(responses, r => r.StatusCode == HttpStatusCode.Created);
        // Les autres : 409 (conflit détecté par xmin) ou 422 (stock déjà à zéro quand la requête a lu le produit).
        Assert.All(responses.Where(r => r.StatusCode != HttpStatusCode.Created),
            r => Assert.Contains(r.StatusCode, new[] { HttpStatusCode.Conflict, HttpStatusCode.UnprocessableEntity }));
        Assert.Equal(0, await StockOf(admin, product.Id));

        var sales = await admin.GetFromJsonAsync<PagedResult<StockMovementDto>>($"/api/stock-movements?productId={product.Id}&type=Sale");
        Assert.Equal(1, sales!.TotalCount); // une seule vente dans le journal
    }

    [Fact]
    public async Task Meme_cle_d_idempotence_rejouee_une_seule_commande()
    {
        var admin = await factory.AdminAsync();
        var seller = await factory.SellerAsync();
        var product = await StockFlowApiFactory.CreateProductAsync(admin, stock: 10);
        var key = Guid.NewGuid().ToString();

        async Task<HttpResponseMessage> Send(int quantity)
        {
            using var request = new HttpRequestMessage(HttpMethod.Post, "/api/orders") { Content = JsonContent.Create(OneOf(product.Id, quantity)) };
            request.Headers.Add("Idempotency-Key", key);
            return await seller.SendAsync(request);
        }

        var first = await Send(3);
        var replay = await Send(3);

        Assert.Equal(HttpStatusCode.Created, first.StatusCode);
        Assert.Equal(HttpStatusCode.Created, replay.StatusCode);
        Assert.False(first.Headers.Contains("Idempotent-Replayed"));
        Assert.Equal("true", replay.Headers.GetValues("Idempotent-Replayed").Single());
        Assert.Equal((await first.Content.ReadFromJsonAsync<OrderDto>())!.Id, (await replay.Content.ReadFromJsonAsync<OrderDto>())!.Id);
        Assert.Equal(7, await StockOf(admin, product.Id)); // décompté une seule fois

        var reused = await Send(5);
        Assert.Equal(HttpStatusCode.UnprocessableEntity, reused.StatusCode);
        Assert.Equal(7, await StockOf(admin, product.Id));
    }

    [Fact]
    public async Task Requetes_identiques_simultanees_avec_la_meme_cle_jamais_de_doublon()
    {
        var admin = await factory.AdminAsync();
        var seller = await factory.SellerAsync();
        var product = await StockFlowApiFactory.CreateProductAsync(admin, stock: 50);
        var key = Guid.NewGuid().ToString();

        var responses = await Task.WhenAll(Enumerable.Range(0, 5).Select(async _ =>
        {
            using var request = new HttpRequestMessage(HttpMethod.Post, "/api/orders") { Content = JsonContent.Create(OneOf(product.Id, 2)) };
            request.Headers.Add("Idempotency-Key", key);
            return await seller.SendAsync(request);
        }));

        // 201 (créée ou rejouée) ou 409 (doublon détecté par la clé primaire pendant le traitement) : jamais deux commandes.
        Assert.All(responses, r => Assert.Contains(r.StatusCode, new[] { HttpStatusCode.Created, HttpStatusCode.Conflict }));
        var ids = new HashSet<Guid>();
        foreach (var created in responses.Where(r => r.StatusCode == HttpStatusCode.Created))
            ids.Add((await created.Content.ReadFromJsonAsync<OrderDto>())!.Id);
        Assert.Single(ids);
        Assert.Equal(48, await StockOf(admin, product.Id));
    }

    [Fact]
    public async Task Le_journal_explique_le_stock_avec_les_auteurs()
    {
        var admin = await factory.AdminAsync();
        var seller = await factory.SellerAsync();
        var product = await StockFlowApiFactory.CreateProductAsync(admin, stock: 10);

        (await admin.PostAsJsonAsync($"/api/products/{product.Id}/restock", new AdjustStockRequest(15, "BL-2027-042"))).EnsureSuccessStatusCode();
        var order = await (await seller.PostAsJsonAsync("/api/orders", OneOf(product.Id, 4))).Content.ReadFromJsonAsync<OrderDto>();
        (await seller.PostAsync($"/api/orders/{order!.Id}/cancel", null)).EnsureSuccessStatusCode();
        (await admin.PostAsJsonAsync($"/api/products/{product.Id}/inventory", new InventoryCountRequest(23, "Deux unités abîmées"))).EnsureSuccessStatusCode();

        var history = (await admin.GetFromJsonAsync<PagedResult<StockMovementDto>>($"/api/products/{product.Id}/movements"))!;

        Assert.Equal(["Adjustment", "Cancellation", "Sale", "Restock", "InitialStock"], history.Items.Select(m => m.Type));
        Assert.Equal(["admin", "vendeur", "vendeur", "admin", "admin"], history.Items.Select(m => m.PerformedBy));
        Assert.Equal(23, history.Items.Sum(m => m.Quantity));
        Assert.Equal(23, history.Items[0].StockAfter);
        Assert.Equal(order.Reference, history.Items[1].Reference);
        Assert.Equal(23, await StockOf(admin, product.Id));
    }

    [Fact]
    public async Task Erreurs_metier_au_format_problem_details()
    {
        var admin = await factory.AdminAsync();
        var product = await StockFlowApiFactory.CreateProductAsync(admin, stock: 3);

        var inventory = await admin.PostAsJsonAsync($"/api/products/{product.Id}/inventory", new InventoryCountRequest(3, "Rien à corriger"));
        Assert.Equal(HttpStatusCode.UnprocessableEntity, inventory.StatusCode);
        Assert.Equal("application/problem+json", inventory.Content.Headers.ContentType?.MediaType);

        var unknown = await admin.GetAsync($"/api/products/{Guid.NewGuid()}/movements");
        Assert.Equal(HttpStatusCode.NotFound, unknown.StatusCode);
    }
}
