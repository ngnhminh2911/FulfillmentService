namespace Fulfillment.Application.Services.Shipment;

using System.Threading;
using System.Threading.Tasks;
using Fulfillment.Application.Common.Results;
using Fulfillment.Application.Services.Shipping;

public interface IShippingQuoteService
{
    /// <summary>
    /// Calculates estimated shipping fee for a shop cart using carrier gateways with automatic timeout fallback.
    /// Tính toán phí vận chuyển dự kiến cho giỏ hàng của shop qua hãng vận chuyển, có cơ chế dự phòng khi quá thời gian chờ.
    /// </summary>
    Task<Result<ShippingQuoteResponse>> CalculateShippingFeeAsync(ShopShippingQuoteRequest request, CancellationToken cancellationToken = default);
}
