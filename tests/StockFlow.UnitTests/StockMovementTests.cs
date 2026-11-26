using StockFlow.Application.Dtos;
using StockFlow.Application.Queries;
using StockFlow.Application.Services;
using StockFlow.Domain.Entities;
using StockFlow.Domain.Exceptions;

namespace StockFlow.UnitTests;

public class StockMovementTests
{
    [Fact]
    public void Chaque_variation_de_stock_cree_un_mouvement()
    {
        var product = new Product("CLV-001", "Clavier", 200m, 10);
        product.Restock(5, " BL-2027-001 ");
        var order = Order.Place("a@b.ma", [(product, 3)]);
        order.Cancel(new Dictionary<Guid, Product> { [product.Id] = product });
        product.CorrectStock(14, "Un clavier cassé en réserve");

        var movements = product.DequeueMovements();
        Assert.Equal(
            [StockMovementType.InitialStock, StockMovementType.Restock, StockMovementType.Sale, StockMovementType.Cancellation, StockMovementType.Adjustment],
            movements.Select(m => m.Type));
        Assert.Equal([10, 5, -3, 3, -1], movements.Select(m => m.Quantity));
        Assert.Equal([10, 15, 12, 15, 14], movements.Select(m => m.StockAfter));
        Assert.Equal("BL-2027-001", movements[1].Reference);
        Assert.Equal(order.Reference, movements[2].Reference);
        Assert.Equal(order.Reference, movements[3].Reference);
        Assert.Equal("Un clavier cassé en réserve", movements[4].Reason);
        Assert.Empty(product.DequeueMovements()); // la liste est vidée après lecture
    }

    [Fact]
    public void Le_journal_explique_le_stock_actuel()
    {
        var product = new Product("A1", "Article", 10m, 7);
        product.Restock(20);
        product.Reserve(4, "CMD-1");
        product.CorrectStock(21, "Inventaire annuel");
        Assert.Equal(product.StockQuantity, product.DequeueMovements().Sum(m => m.Quantity));
    }

    [Fact]
    public void Produit_cree_sans_stock_pas_de_mouvement_initial()
    {
        Assert.Empty(new Product("A1", "Article", 10m, 0).DequeueMovements());
    }

    [Fact]
    public void Correction_d_inventaire_exige_un_motif_et_un_ecart()
    {
        var product = new Product("A1", "Article", 10m, 5);
        Assert.Throws<DomainException>(() => product.CorrectStock(3, "  "));
        Assert.Throws<DomainException>(() => product.CorrectStock(5, "Comptage"));
        Assert.Throws<DomainException>(() => product.CorrectStock(-1, "Comptage"));
        Assert.Throws<DomainException>(() => product.CorrectStock(3, new string('x', 301)));
        Assert.Equal(5, product.StockQuantity);
    }

    [Fact]
    public void Annulation_impossible_si_un_produit_manque_rien_n_est_remis_en_stock()
    {
        var keyboard = new Product("CLV-001", "Clavier", 200m, 10);
        var mouse = new Product("SOU-001", "Souris", 80m, 10);
        var order = Order.Place("a@b.ma", [(keyboard, 2), (mouse, 1)]);

        Assert.Throws<DomainException>(() => order.Cancel(new Dictionary<Guid, Product> { [keyboard.Id] = keyboard }));
        Assert.Equal(8, keyboard.StockQuantity);
        Assert.Equal(OrderStatus.Confirmed, order.Status);
    }

    [Fact]
    public void L_auteur_est_renseigne_une_seule_fois()
    {
        var movement = new Product("A1", "Article", 10m, 5).DequeueMovements().Single();
        movement.AttributeTo("admin");
        movement.AttributeTo("pirate");
        Assert.Equal("admin", movement.PerformedBy);
    }

    [Fact]
    public async Task Le_service_enregistre_les_mouvements_avec_leur_auteur()
    {
        var products = new InMemoryProducts();
        var movements = new InMemoryMovements();
        var uow = new CountingUnitOfWork(products, movements, new FixedUser("admin"));
        var service = new ProductService(products, movements, uow);

        var created = await service.CreateAsync(new CreateProductRequest("ecr-024", "Écran", 1450m, 12, 3));
        await service.RestockAsync(created.Id, new AdjustStockRequest(8, "BL-77"));
        await service.CountInventoryAsync(created.Id, new InventoryCountRequest(19, "Écran rayé retiré de la vente"));

        var history = await service.SearchMovementsAsync(new StockMovementQuery(ProductId: created.Id));
        Assert.Equal(3, history.TotalCount);
        Assert.All(history.Items, m => Assert.Equal("admin", m.PerformedBy));
        Assert.Equal(["Adjustment", "Restock", "InitialStock"], history.Items.Select(m => m.Type)); // du plus récent au plus ancien
        Assert.Equal(19, history.Items[0].StockAfter);
    }

    [Fact]
    public async Task Historique_d_un_produit_inconnu_404()
    {
        var service = new ProductService(new InMemoryProducts(), new InMemoryMovements(), new CountingUnitOfWork());
        await Assert.ThrowsAsync<StockFlow.Application.NotFoundException>(() =>
            service.SearchMovementsAsync(new StockMovementQuery(ProductId: Guid.NewGuid())));
    }
}
