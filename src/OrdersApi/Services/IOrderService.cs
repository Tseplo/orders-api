using OrdersApi.Contracts;

namespace OrdersApi.Services;

public interface IOrderService
{
    Task<PagedResponse<OrderResponse>> GetOrdersAsync(int page, int pageSize, CancellationToken ct);
    Task<OrderResponse?> GetByIdAsync(Guid id, CancellationToken ct);
    Task<(OrderResponse? Order, string? Error)> CreateAsync(CreateOrderRequest request, CancellationToken ct);
    Task<(bool Success, string? Error)> CancelAsync(Guid id, CancellationToken ct);
}
