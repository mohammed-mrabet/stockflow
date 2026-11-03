using MassTransit;
using StockFlow.Application.Abstractions;

namespace StockFlow.Infrastructure.Messaging;

/// <summary>Avec l'outbox activée, IPublishEndpoint écrit le message dans la table outbox ;
/// il est envoyé à RabbitMQ après le SaveChanges, par un service en arrière-plan.</summary>
public class MassTransitEventPublisher(IPublishEndpoint publishEndpoint) : IEventPublisher
{
    public Task PublishAsync<T>(T message, CancellationToken ct = default) where T : class
        => publishEndpoint.Publish(message, ct);
}
