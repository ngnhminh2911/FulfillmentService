namespace Fulfillment.Application;

using FluentValidation;
using MediatR;
using Microsoft.Extensions.DependencyInjection;
using Fulfillment.Application.Common.Behaviors;
using Fulfillment.Application.Contracts.Inventory;
using Fulfillment.Application.Contracts.Shipment;
using Fulfillment.Application.Contracts.Warehouse;

public static class DependencyInjection
{
    public static IServiceCollection AddApplicationServices(this IServiceCollection services)
    {
        var assembly = typeof(DependencyInjection).Assembly;
        services.AddValidatorsFromAssembly(assembly);
        services.AddMediatR(cfg =>
        {
            cfg.RegisterServicesFromAssembly(assembly);
            cfg.AddOpenBehavior(typeof(ValidationBehavior<,>));
        });

        services.AddScoped<Fulfillment.Application.Contracts.Audit.IAuditSyncSourceService, Fulfillment.Application.Contracts.Audit.AuditSyncSourceService>();
        services.AddScoped<DeliveryNotificationOutbox>();
        return services;
    }
}
