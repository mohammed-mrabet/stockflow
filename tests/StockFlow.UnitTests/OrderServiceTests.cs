using StockFlow.Application;
using StockFlow.Application.Dtos;
using StockFlow.Application.Services;
using StockFlow.Contracts;
using StockFlow.Domain.Entities;
using StockFlow.Domain.Exceptions;

namespace StockFlow.UnitTests;

public class OrderServiceTests
{
    private readonly InMemoryProducts _products = new();
    private readonly InMemoryOrders _orders = new();
    private readonly CountingUnitOfWork _uow = new();
    private readonly RecordingPublisher _events = new();
    private readonly OrderService _service;
    private readonly Product _keyboard = new("CLV-001", "Clavier", 200m, 10, reorderThreshold: 3);

    public OrderServiceTests()
    {
        _products.Items.Add(_keyboard);
        _service = new OrderService(_orders, _products, _uow, _events);
    }

    [Fact]
    public async Task Commande_enregistree_et_evenement_publie()
    {
        var order = await _service.PlaceAsync(new PlaceOrderRequest("client@exemple.ma", [new PlaceOrderItem(_keyboard.Id, 2)]));

        Assert.Single(_orders.Items);
        Assert.Equal(1, _uow.Saves);
        var evt = Assert.IsType<OrderPlaced>(Assert.Single(_events.Published));
        Assert.Equal(order.Reference, evt.Reference);
        Assert.Equal(400m, evt.Total);
    }

    [Fact]
    public async Task Stock_bas_publie_une_alerte()
    {
        await _service.PlaceAsync(new PlaceOrderRequest("client@exemple.ma", [new PlaceOrderItem(_keyboard.Id, 8)]));
        Assert.Contains(_events.Published, e => e is LowStockDetected { Sku: "CLV-001", StockQuantity: 2 });
    }

    [Fact]
    public async Task Produit_inconnu_404()
    {
        await Assert.ThrowsAsync<NotFoundException>(() =>
            _service.PlaceAsync(new PlaceOrderRequest("client@exemple.ma", [new PlaceOrderItem(Guid.NewGuid(), 1)])));
        Assert.Empty(_events.Published);
    }

    [Fact]
    public async Task Stock_insuffisant_rien_enregistre_ni_publie()
    {
        await Assert.ThrowsAsync<InsufficientStockException>(() =>
            _service.PlaceAsync(new PlaceOrderRequest("client@exemple.ma", [new PlaceOrderItem(_keyboard.Id, 50)])));
        Assert.Empty(_orders.Items);
        Assert.Equal(0, _uow.Saves);
        Assert.Empty(_events.Published);
    }

    [Fact]
    public async Task Annulation_remet_le_stock_et_publie()
    {
        var order = await _service.PlaceAsync(new PlaceOrderRequest("client@exemple.ma", [new PlaceOrderItem(_keyboard.Id, 4)]));
        var cancelled = await _service.CancelAsync(order.Id);

        Assert.Equal("Cancelled", cancelled.Status);
        Assert.Equal(10, _keyboard.StockQuantity);
        Assert.Contains(_events.Published, e => e is OrderCancelled);
    }

    [Fact]
    public async Task Sku_en_double_refuse()
    {
        var products = new ProductService(_products, _uow);
        await Assert.ThrowsAsync<ConflictException>(() => products.CreateAsync(new CreateProductRequest("clv-001", "Autre", 10m, 1)));
    }

    [Fact]
    public async Task Validation_des_donnees_produit()
    {
        var products = new ProductService(_products, _uow);
        var ex = await Assert.ThrowsAsync<ValidationException>(() => products.CreateAsync(new CreateProductRequest("", "", 0m, -1)));
        Assert.Equal(4, ex.Errors.Count);
    }
}
