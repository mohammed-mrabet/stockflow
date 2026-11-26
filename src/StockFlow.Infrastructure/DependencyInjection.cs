using MassTransit;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using StockFlow.Application.Abstractions;
using StockFlow.Application.Services;
using StockFlow.Infrastructure.Messaging;
using StockFlow.Infrastructure.Persistence;
using StockFlow.Infrastructure.Repositories;

namespace StockFlow.Infrastructure;

public static class DependencyInjection
{
    public static IServiceCollection AddStockFlow(this IServiceCollection services, IConfiguration config)
    {
        services.AddDbContext<StockFlowDbContext>(o => o.UseNpgsql(config.GetConnectionString("StockFlow")));

        services.AddScoped<IProductRepository, ProductRepository>();
        services.AddScoped<IOrderRepository, OrderRepository>();
        services.AddScoped<IStockMovementRepository, StockMovementRepository>();
        services.AddScoped<IIdempotencyStore, IdempotencyStore>();
        services.AddScoped<IUnitOfWork, UnitOfWork>();
        services.AddScoped<IEventPublisher, MassTransitEventPublisher>();
        services.TryAddScoped<ICurrentUser, SystemUser>(); // remplacé par l'utilisateur du jeton JWT dans l'API
        services.TryAddSingleton(TimeProvider.System);
        services.AddScoped<ProductService>();
        services.AddScoped<OrderService>();
        services.AddScoped<DashboardService>();

        services.AddMassTransit(x =>
        {
            x.AddEntityFrameworkOutbox<StockFlowDbContext>(o =>
            {
                o.UsePostgres();
                o.UseBusOutbox();
                o.QueryDelay = TimeSpan.FromSeconds(1);
            });

            x.UsingRabbitMq((context, cfg) =>
            {
                var port = ushort.TryParse(config["RabbitMq:Port"], out var p) ? p : (ushort)5672;
                cfg.Host(config["RabbitMq:Host"] ?? "localhost", port, "/", h =>
                {
                    h.Username(config["RabbitMq:Username"] ?? "guest");
                    h.Password(config["RabbitMq:Password"] ?? "guest");
                });
                cfg.ConfigureEndpoints(context);
            });
        });

        return services;
    }

    private sealed class SystemUser : ICurrentUser
    {
        public string? Name => "système";
    }
}
