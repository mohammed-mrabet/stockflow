using StockFlow.Application;
using StockFlow.Application.Dtos;
using StockFlow.Application.Queries;
using StockFlow.Application.Services;
using StockFlow.Domain.Entities;

namespace StockFlow.UnitTests;

public class QueryTests
{
    private static InMemoryProducts Catalogue()
    {
        var products = new InMemoryProducts();
        products.Items.AddRange([
            new Product("CLV-001", "Clavier mécanique", 690m, 25),
            new Product("CLV-002", "Clavier compact", 450m, 3),
            new Product("SOU-001", "Souris sans fil", 180m, 40),
            new Product("ECR-024", "Écran 24 pouces", 1450m, 2, reorderThreshold: 3),
            new Product("SSD-512", "Disque SSD", 590m, 9),
        ]);
        return products;
    }

    [Fact]
    public void Recherche_insensible_a_la_casse_sur_le_sku_et_le_nom()
    {
        var result = new ProductQuery(Search: "  CLAVIER ").Apply(Catalogue().Items.AsQueryable()).ToList();
        Assert.Equal(["CLV-001", "CLV-002"], result.Select(p => p.Sku));
        Assert.Single(new ProductQuery(Search: "ssd-5").Apply(Catalogue().Items.AsQueryable()));
    }

    [Fact]
    public void Filtre_stock_bas_et_tri_par_stock_decroissant()
    {
        var result = new ProductQuery(LowStockOnly: true, Sort: "-stock").Apply(Catalogue().Items.AsQueryable()).ToList();
        Assert.Equal(["CLV-002", "ECR-024"], result.Select(p => p.Sku));
    }

    [Fact]
    public async Task Pagination_avec_total_et_nombre_de_pages()
    {
        var service = new ProductService(Catalogue(), new InMemoryMovements(), new CountingUnitOfWork());
        var page2 = await service.SearchAsync(new ProductQuery(Page: 2, PageSize: 2));

        Assert.Equal(5, page2.TotalCount);
        Assert.Equal(3, page2.TotalPages);
        Assert.Equal(["ECR-024", "SOU-001"], page2.Items.Select(p => p.Sku)); // tri par défaut : SKU
    }

    [Fact]
    public void Parametres_de_pagination_bornes()
    {
        var query = new ProductQuery(Page: -3, PageSize: 10_000);
        Assert.Equal(1, query.SafePage);
        Assert.Equal(PagedQuery.MaxPageSize, query.SafePageSize);
        Assert.Equal(0, query.Skip);
    }

    [Fact]
    public async Task Tri_inconnu_refuse()
    {
        var service = new ProductService(Catalogue(), new InMemoryMovements(), new CountingUnitOfWork());
        await Assert.ThrowsAsync<ValidationException>(() => service.SearchAsync(new ProductQuery(Sort: "DROP TABLE")));
    }

    [Fact]
    public async Task Recherche_de_commandes_par_statut_et_reference()
    {
        var products = Catalogue();
        var orders = new InMemoryOrders();
        var user = new FixedUser("vendeur");
        var service = new OrderService(orders, products, new InMemoryIdempotency(), new CountingUnitOfWork(), new RecordingPublisher(), user, TimeProvider.System);
        var keyboard = products.Items[0];

        var a = await service.PlaceAsync(new PlaceOrderRequest("salma@exemple.ma", [new PlaceOrderItem(keyboard.Id, 1)]));
        var b = await service.PlaceAsync(new PlaceOrderRequest("youssef@exemple.ma", [new PlaceOrderItem(keyboard.Id, 1)]));
        await service.CancelAsync(b.Order.Id);

        var cancelled = await service.SearchAsync(new OrderQuery(Status: OrderStatus.Cancelled));
        Assert.Equal(b.Order.Id, Assert.Single(cancelled.Items).Id);

        var byReference = await service.SearchAsync(new OrderQuery(Search: a.Order.Reference.ToLowerInvariant()));
        Assert.Equal(a.Order.Id, Assert.Single(byReference.Items).Id);

        var byEmail = await service.SearchAsync(new OrderQuery(Search: "YOUSSEF"));
        Assert.Equal(b.Order.Id, Assert.Single(byEmail.Items).Id);
    }

    [Fact]
    public async Task Tableau_de_bord_chiffre_d_affaires_sur_7_jours_hors_annulations()
    {
        var products = Catalogue();
        var orders = new InMemoryOrders();
        var clock = new FakeClock(DateTimeOffset.UtcNow);
        var service = new OrderService(orders, products, new InMemoryIdempotency(), new CountingUnitOfWork(), new RecordingPublisher(), new FixedUser("v"), clock);
        var keyboard = products.Items[0]; // 690 DH

        await service.PlaceAsync(new PlaceOrderRequest("a@b.ma", [new PlaceOrderItem(keyboard.Id, 2)]));
        var cancelled = await service.PlaceAsync(new PlaceOrderRequest("a@b.ma", [new PlaceOrderItem(keyboard.Id, 1)]));
        await service.CancelAsync(cancelled.Order.Id);

        var dashboard = await new DashboardService(products, orders, clock).GetAsync();

        Assert.Equal(5, dashboard.ProductCount);
        Assert.Equal(2, dashboard.LowStockCount);
        Assert.Equal(1, dashboard.OrdersLast24h);
        Assert.Equal(1380m, dashboard.RevenueLast24h);
        Assert.Equal(1, dashboard.CancelledLast24h);
        Assert.Equal(7, dashboard.Last7Days.Count);
        Assert.Equal(1380m, dashboard.Last7Days[^1].Revenue);
        Assert.Equal(1380m, dashboard.Last7Days.Sum(d => d.Revenue));
        Assert.Equal(products.Items.Sum(p => p.UnitPrice * p.StockQuantity), dashboard.StockValue);
    }
}
