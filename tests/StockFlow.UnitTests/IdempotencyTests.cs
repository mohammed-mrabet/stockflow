using StockFlow.Application;
using StockFlow.Application.Dtos;
using StockFlow.Application.Idempotency;
using StockFlow.Application.Services;
using StockFlow.Contracts;
using StockFlow.Domain.Entities;

namespace StockFlow.UnitTests;

public class IdempotencyTests
{
    private readonly InMemoryProducts _products = new();
    private readonly InMemoryOrders _orders = new();
    private readonly InMemoryMovements _movements = new();
    private readonly InMemoryIdempotency _keys = new();
    private readonly RecordingPublisher _events = new();
    private readonly FixedUser _user = new("vendeur");
    private readonly CountingUnitOfWork _uow;
    private readonly OrderService _service;
    private readonly Product _keyboard = new("CLV-001", "Clavier", 200m, 10, reorderThreshold: 2);
    private readonly Product _mouse = new("SOU-001", "Souris", 80m, 10, reorderThreshold: 2);

    public IdempotencyTests()
    {
        _products.Items.AddRange([_keyboard, _mouse]);
        _uow = new CountingUnitOfWork(_products, _movements, _user);
        _service = new OrderService(_orders, _products, _keys, _uow, _events, _user, TimeProvider.System);
    }

    private PlaceOrderRequest Request(int quantity = 2) => new("client@exemple.ma", [new PlaceOrderItem(_keyboard.Id, quantity)]);

    [Fact]
    public async Task Meme_cle_rejouee_une_seule_commande_et_un_seul_decompte()
    {
        var first = await _service.PlaceAsync(Request(), "cle-123");
        var second = await _service.PlaceAsync(Request(), "cle-123");

        Assert.False(first.Replayed);
        Assert.True(second.Replayed);
        Assert.Equal(first.Order.Id, second.Order.Id);
        Assert.Single(_orders.Items);
        Assert.Equal(8, _keyboard.StockQuantity);
        Assert.Single(_events.Published.OfType<OrderPlaced>());
        Assert.Equal(1, _uow.Saves); // le rejeu n'écrit rien
    }

    [Fact]
    public async Task Meme_cle_avec_une_autre_commande_refusee()
    {
        await _service.PlaceAsync(Request(2), "cle-123");
        await Assert.ThrowsAsync<IdempotencyKeyReuseException>(() => _service.PlaceAsync(Request(3), "cle-123"));
        Assert.Equal(8, _keyboard.StockQuantity);
    }

    [Fact]
    public async Task Les_cles_sont_propres_a_chaque_utilisateur()
    {
        await _service.PlaceAsync(Request(), "cle-123");
        _user.Name = "autre-vendeur";
        var other = await _service.PlaceAsync(Request(), "cle-123");

        Assert.False(other.Replayed);
        Assert.Equal(2, _orders.Items.Count);
    }

    [Fact]
    public async Task Sans_cle_deux_requetes_deux_commandes()
    {
        await _service.PlaceAsync(Request());
        await _service.PlaceAsync(Request());
        Assert.Equal(2, _orders.Items.Count);
        Assert.Empty(_keys.Items);
    }

    [Fact]
    public async Task Echec_metier_la_cle_n_est_pas_consommee()
    {
        await Assert.ThrowsAsync<StockFlow.Domain.Exceptions.InsufficientStockException>(() => _service.PlaceAsync(Request(50), "cle-123"));
        Assert.Empty(_keys.Items);
        var retry = await _service.PlaceAsync(Request(5), "cle-123"); // requête corrigée : la même clé peut resservir
        Assert.False(retry.Replayed);
    }

    [Fact]
    public async Task Cle_trop_longue_refusee()
    {
        var ex = await Assert.ThrowsAsync<ValidationException>(() => _service.PlaceAsync(Request(), new string('k', 101)));
        Assert.Contains("Idempotency-Key", ex.Errors.Keys);
    }

    [Fact]
    public void Empreinte_independante_de_l_ordre_des_lignes_et_de_la_casse()
    {
        var a = new PlaceOrderRequest("Client@Exemple.ma", [new PlaceOrderItem(_keyboard.Id, 1), new PlaceOrderItem(_mouse.Id, 2)]);
        var b = new PlaceOrderRequest(" client@exemple.ma", [new PlaceOrderItem(_mouse.Id, 1), new PlaceOrderItem(_keyboard.Id, 1), new PlaceOrderItem(_mouse.Id, 1)]);
        var c = new PlaceOrderRequest("client@exemple.ma", [new PlaceOrderItem(_keyboard.Id, 2), new PlaceOrderItem(_mouse.Id, 2)]);

        Assert.Equal(IdempotencyRecord.HashOf(a), IdempotencyRecord.HashOf(b));
        Assert.NotEqual(IdempotencyRecord.HashOf(a), IdempotencyRecord.HashOf(c));
    }
}
