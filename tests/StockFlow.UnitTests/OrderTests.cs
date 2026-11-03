using StockFlow.Domain.Entities;
using StockFlow.Domain.Exceptions;

namespace StockFlow.UnitTests;

public class OrderTests
{
    private static Product Keyboard() => new("CLV-001", "Clavier", 200m, 10);
    private static Product Mouse() => new("SOU-001", "Souris", 80m, 2);

    [Fact]
    public void Commande_reserve_le_stock_et_calcule_le_total()
    {
        var keyboard = Keyboard();
        var mouse = Mouse();
        var order = Order.Place("Client@Exemple.ma", [(keyboard, 2), (mouse, 1)]);

        Assert.Equal(480m, order.Total);
        Assert.Equal(8, keyboard.StockQuantity);
        Assert.Equal(1, mouse.StockQuantity);
        Assert.Equal("client@exemple.ma", order.CustomerEmail);
        Assert.StartsWith("CMD-", order.Reference);
    }

    [Fact]
    public void Stock_insuffisant_sur_une_ligne_aucune_reservation()
    {
        var keyboard = Keyboard();
        var mouse = Mouse();
        Assert.Throws<InsufficientStockException>(() => Order.Place("a@b.ma", [(keyboard, 2), (mouse, 5)]));
        Assert.Equal(10, keyboard.StockQuantity); // tout ou rien : le clavier n'a pas été réservé
        Assert.Equal(2, mouse.StockQuantity);
    }

    [Fact]
    public void Lignes_du_meme_produit_regroupees()
    {
        var keyboard = Keyboard();
        var order = Order.Place("a@b.ma", [(keyboard, 1), (keyboard, 2)]);
        Assert.Single(order.Lines);
        Assert.Equal(3, order.Lines.First().Quantity);
    }

    [Fact]
    public void Prix_fige_au_moment_de_la_commande()
    {
        var keyboard = Keyboard();
        var order = Order.Place("a@b.ma", [(keyboard, 1)]);
        keyboard.UpdatePrice(999m);
        Assert.Equal(200m, order.Total);
    }

    [Fact]
    public void Annulation_remet_le_stock_une_seule_fois()
    {
        var keyboard = Keyboard();
        var order = Order.Place("a@b.ma", [(keyboard, 4)]);
        var products = new Dictionary<Guid, Product> { [keyboard.Id] = keyboard };

        order.Cancel(products);
        Assert.Equal(OrderStatus.Cancelled, order.Status);
        Assert.Equal(10, keyboard.StockQuantity);
        Assert.Throws<DomainException>(() => order.Cancel(products));
        Assert.Equal(10, keyboard.StockQuantity);
    }

    [Fact]
    public void Email_invalide_ou_commande_vide_refusees()
    {
        Assert.Throws<DomainException>(() => Order.Place("pas-un-email", [(Keyboard(), 1)]));
        Assert.Throws<DomainException>(() => Order.Place("a@b.ma", []));
        Assert.Throws<DomainException>(() => Order.Place("a@b.ma", [(Keyboard(), 0)]));
    }
}
