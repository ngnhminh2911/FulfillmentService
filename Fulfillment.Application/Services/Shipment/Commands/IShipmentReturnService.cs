namespace Fulfillment.Application.Services.Shipment;

using System;
using System.Threading;
using System.Threading.Tasks;
using Fulfillment.Application.Common.Results;

public interface IShipmentReturnService
{
    /// <summary>
    /// [P2-07]
    /// Seller confirms received returned parcel and automatically restores inventory stock.
    /// Người bán xác nhận nhận lại kiện hàng chuyển hoàn và tự động hoàn trả số lượng vào kho.
    /// </summary>
    Task<Result<ConfirmReturnResponse>> ConfirmReturnAsync(Guid orderId, Guid currentUserId, bool isAdmin = false, CancellationToken cancellationToken = default);
}
