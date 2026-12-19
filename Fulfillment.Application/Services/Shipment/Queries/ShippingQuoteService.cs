namespace Fulfillment.Application.Services.Shipment;

using System;
using System.Threading;
using System.Threading.Tasks;
using Fulfillment.Application.Common.Results;
using Fulfillment.Application.Exceptions;
using Fulfillment.Application.Interfaces;
using Fulfillment.Application.Interfaces.Shipping;
using Fulfillment.Application.Services.Shipping;
using Microsoft.EntityFrameworkCore;

public sealed class ShippingQuoteService : IShippingQuoteService
{
    private readonly IFulfillmentDbContext _dbContext;
    private readonly ICarrierResolver _carrierResolver;
    private readonly ShippingEstimateOptions _estimateOptions;

    public ShippingQuoteService(
        IFulfillmentDbContext dbContext,
        ICarrierResolver carrierResolver,
        ShippingEstimateOptions? estimateOptions = null)
    {
        _dbContext = dbContext ?? throw new ArgumentNullException(nameof(dbContext));
        _carrierResolver = carrierResolver ?? throw new ArgumentNullException(nameof(carrierResolver));
        _estimateOptions = estimateOptions ?? new ShippingEstimateOptions();
    }

    private static bool IsAddressIncomplete(Domain.Entities.Warehouse warehouse) =>
        !warehouse.ProvinceId.HasValue || !warehouse.DistrictId.HasValue || string.IsNullOrWhiteSpace(warehouse.WardCode);

    public async Task<Result<ShippingQuoteResponse>> CalculateShippingFeeAsync(ShopShippingQuoteRequest request, CancellationToken cancellationToken = default)
    {
        var carrier = _carrierResolver.Get(request.CarrierCode);

        // Simulator is completely decoupled from GHN warehouse checks and external lookups
        if (carrier.Code == "SIMULATOR")
        {
            var simResult = await carrier.CalculateFeeAsync(
                new CarrierFeeCalculationRequest(
                    FromAddress: new ShippingAddress("Seller Warehouse", "0900000000", "Warehouse"),
                    ToAddress: new ShippingAddress("Recipient", "0901111111", "Recipient Address", request.ToWardCode, DistrictId: request.ToDistrictId),
                    TotalWeightInGrams: request.WeightInGrams > 0 ? request.WeightInGrams : 500),
                cancellationToken);

            return new ShippingQuoteResponse(
                Fee: simResult.TotalFee,
                IsEstimatedFallback: false,
                ServiceName: simResult.ServiceCode ?? "SIM_STANDARD");
        }

        var warehouse = await _dbContext.Warehouses
            .AsNoTracking()
            .FirstOrDefaultAsync(w => w.SellerId == request.SellerId && w.IsActive, cancellationToken);
        if (warehouse is null && request.FromDistrictId <= 0)
        {
            return Error.NotFound("WAREHOUSE_NOT_FOUND", $"Active warehouse of seller '{request.SellerId}' was not found.");
        }

        int? fromDistrictId = request.FromDistrictId > 0 ? request.FromDistrictId : warehouse?.DistrictId;
        if (!fromDistrictId.HasValue || fromDistrictId.Value <= 0)
        {
            return Error.Validation("INVALID_FROM_DISTRICT", "FromDistrictId is required for calculating shipping fee.");
        }

        if (warehouse is not null && request.FromDistrictId <= 0 && IsAddressIncomplete(warehouse))
        {
            return Error.Validation("WAREHOUSE_ADDRESS_INCOMPLETE", "The warehouse address is not complete or has not been confirmed yet.");
        }

        var fromAddress = new ShippingAddress(
            FullName: warehouse?.Name ?? "Seller Warehouse",
            Phone: warehouse?.ContactPhone ?? string.Empty,
            AddressLine: warehouse?.Address ?? "Warehouse Address",
            WardCode: warehouse?.WardCode,
            DistrictId: fromDistrictId);

        var toAddress = new ShippingAddress(
            FullName: "Estimated Recipient",
            Phone: string.Empty,
            AddressLine: "Recipient Shipping Address",
            WardCode: request.ToWardCode,
            DistrictId: request.ToDistrictId);

        try
        {
            var result = await carrier.CalculateFeeAsync(
                new CarrierFeeCalculationRequest(
                    FromAddress: fromAddress,
                    ToAddress: toAddress,
                    TotalWeightInGrams: request.WeightInGrams > 0 ? request.WeightInGrams : 500,
                    ValidateDestination: request.ValidateDestination,
                    ShopId: warehouse?.GhnShopId),
                cancellationToken);

            return new ShippingQuoteResponse(
                Fee: result.TotalFee,
                IsEstimatedFallback: false,
                ServiceName: result.ServiceCode ?? "GHN_STANDARD");
        }
        catch (CarrierIntegrationException ex) when (_estimateOptions.Enabled && ex.ErrorCode == "MISSING_TOKEN")
        {
            return new ShippingQuoteResponse(
                Fee: _estimateOptions.Estimate(request.WeightInGrams > 0 ? request.WeightInGrams : 500),
                IsEstimatedFallback: true,
                ServiceName: "ESTIMATED");
        }
        catch (CarrierTimeoutException)
        {
            return Error.Unavailable("SHIPPING_CARRIER_TIMEOUT", "The shipping carrier did not answer in time.");
        }
        catch (CarrierNotFoundException)
        {
            return Error.Unavailable("SHIPPING_CARRIER_NOT_CONFIGURED", "The shipping carrier is not configured.");
        }
        catch (CarrierIntegrationException ex)
        {
            return MapQuoteFailure(ex);
        }
    }

    internal static Error MapQuoteFailure(CarrierIntegrationException ex)
    {
        if (ex.ErrorCode == "SHIPPING_DESTINATION_UNSUPPORTED")
        {
            return Error.Validation(ex.ErrorCode, ex.Message);
        }

        if (ex.ErrorCode is "MISSING_TOKEN")
        {
            return Error.Unavailable("SHIPPING_CARRIER_NOT_CONFIGURED", "The shipping carrier is not configured.");
        }

        if (ex.ErrorCode is "HTTP_ERROR")
        {
            return Error.Unavailable("SHIPPING_CARRIER_UNAVAILABLE", "The shipping carrier is temporarily unavailable.");
        }

        if (Enum.TryParse<System.Net.HttpStatusCode>(ex.ErrorCode, out var status))
        {
            if (status is System.Net.HttpStatusCode.Unauthorized or System.Net.HttpStatusCode.Forbidden)
            {
                return Error.Unavailable("SHIPPING_CARRIER_NOT_CONFIGURED", "The shipping carrier refused the configured credentials.");
            }

            if ((int)status >= 500 || status is System.Net.HttpStatusCode.RequestTimeout or System.Net.HttpStatusCode.TooManyRequests)
            {
                return Error.Unavailable("SHIPPING_CARRIER_UNAVAILABLE", "The shipping carrier is temporarily unavailable.");
            }
        }

        return Error.Validation("SHIPPING_QUOTE_FAILED", $"Failed to calculate shipping fee: {ex.Message}");
    }
}
