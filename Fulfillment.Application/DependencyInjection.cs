namespace Fulfillment.Application;

using FluentValidation;
using MediatR;
using Microsoft.Extensions.DependencyInjection;
using Fulfillment.Application.Common.Behaviors;
using Fulfillment.Application.Services.Inventory;
using Fulfillment.Application.Services.Shipment;
using Fulfillment.Application.Services.Warehouse;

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

        services.AddScoped<IShipmentService, ShipmentService>();
        services.AddScoped<IShipmentReturnService, ShipmentReturnService>();
        services.AddScoped<IShipmentSimulationService, ShipmentSimulationService>();
        services.AddScoped<IShipmentQueryService, ShipmentQueryService>();
        services.AddScoped<Fulfillment.Application.Services.Audit.IAuditSyncSourceService, Fulfillment.Application.Services.Audit.AuditSyncSourceService>();
        services.AddScoped<DeliveryNotificationOutbox>();
        services.AddScoped<IInventoryStockService, InventoryStockService>();
        services.AddScoped<IInventoryReservationService, InventoryReservationService>();
        services.AddScoped<IInventoryQueryService, InventoryQueryService>();
        return services;
    }
}
