using StockFlow.Domain.Entities;
using StockFlow.Domain.Exceptions;

namespace StockFlow.UnitTests;

public class ProductTests
{
    [Fact]
    public void Creation_normalise_le_sku()
    {
        var product = new Product("  clv-001 ", "Clavier", 199m, 10);
        Assert.Equal("CLV-001", product.Sku);
    }

    [Fact]
    public void Prix_negatif_refuse()
    {
        Assert.Throws<DomainException>(() => new Product("A1", "Article", -5m, 10));
    }

    [Fact]
    public void Retirer_plus_que_le_stock_leve_une_exception_explicite()
    {
        var product = new Product("A1", "Article", 10m, 3);
        var ex = Assert.Throws<InsufficientStockException>(() => product.Reserve(5, "CMD-1"));
        Assert.Equal(3, ex.Available);
        Assert.Equal(3, product.StockQuantity); // stock inchangé
    }

    [Fact]
    public void Seuil_de_reapprovisionnement()
    {
        var product = new Product("A1", "Article", 10m, 8, reorderThreshold: 5);
        Assert.False(product.NeedsRestock);
        product.Reserve(3, "CMD-1");
        Assert.True(product.NeedsRestock);
    }
}
