namespace Fulfillment.Application;

using FluentValidation;
using Microsoft.Extensions.DependencyInjection;
using Fulfillment.Application.Services.Inventory;
using Fulfillment.Application.Services.Shipment;
using Fulfillment.Application.Services.Warehouse;

public static class DependencyInjection
{
    public static IServiceCollection AddApplicationServices(this IServiceCollection services)
    {
        services.AddValidatorsFromAssemblyContaining<WarehouseService>();
        services.AddScoped<IShipmentService, ShipmentService>();
        services.AddScoped<IShippingQuoteService, ShippingQuoteService>();
        services.AddScoped<IShipmentReturnService, ShipmentReturnService>();
        services.AddScoped<IShipmentSimulationService, ShipmentSimulationService>();
        services.AddScoped<IShipmentQueryService, ShipmentQueryService>();
        services.AddScoped<Fulfillment.Application.Services.Audit.IAuditSyncSourceService, Fulfillment.Application.Services.Audit.AuditSyncSourceService>();
        services.AddScoped<DeliveryNotificationOutbox>();
        services.AddScoped<IWarehouseService, WarehouseService>();
        services.AddScoped<IWarehouseQueryService, WarehouseQueryService>();
        services.AddScoped<IInventoryStockService, InventoryStockService>();
        services.AddScoped<IInventoryReservationService, InventoryReservationService>();
        services.AddScoped<IInventoryQueryService, InventoryQueryService>();
        services.AddScoped<IInventoryImportService, InventoryImportService>();
        services.AddScoped<IInventoryExportService, InventoryExportService>();
        return services;
    }
}
