using System.Net.Http.Json;
using System.Text;
using RabbitMQ.Client;
using StockFlow.Application.Dtos;

namespace StockFlow.IntegrationTests;

[Collection(IntegrationCollection.Name)]
public class OutboxTests(StockFlowApiFactory factory)
{
    /// <summary>
    /// Commande enregistrée → message écrit dans la table outbox (même transaction) →
    /// envoyé à RabbitMQ par le service de livraison de MassTransit. On écoute l'échange « OrderPlaced ».
    /// </summary>
    [Fact]
    public async Task Evenement_OrderPlaced_publie_dans_RabbitMQ_via_l_outbox()
    {
        const string exchange = "StockFlow.Contracts:OrderPlaced"; // nom donné par MassTransit au type de message
        using var connection = new ConnectionFactory { Uri = new Uri(factory.RabbitMqConnectionString) }.CreateConnection();
        using var channel = connection.CreateModel();
        channel.ExchangeDeclare(exchange, ExchangeType.Fanout, durable: true);
        var queue = channel.QueueDeclare().QueueName; // file temporaire, supprimée à la déconnexion
        channel.QueueBind(queue, exchange, routingKey: "");

        var admin = await factory.AdminAsync();
        var product = await StockFlowApiFactory.CreateProductAsync(admin, stock: 5);
        var response = await (await factory.SellerAsync()).PostAsJsonAsync("/api/orders",
            new PlaceOrderRequest("outbox@exemple.ma", [new PlaceOrderItem(product.Id, 1)]));
        var order = await response.Content.ReadFromJsonAsync<OrderDto>();

        var deadline = DateTime.UtcNow.AddSeconds(30);
        while (DateTime.UtcNow < deadline)
        {
            var message = channel.BasicGet(queue, autoAck: true);
            if (message is not null && Encoding.UTF8.GetString(message.Body.Span).Contains(order!.Reference)) return;
            if (message is null) await Task.Delay(250);
        }
        Assert.Fail($"OrderPlaced pour {order!.Reference} non reçu dans RabbitMQ en 30 s.");
    }
}
