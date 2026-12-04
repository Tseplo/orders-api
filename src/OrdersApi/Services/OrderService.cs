using Microsoft.EntityFrameworkCore;
using OrdersApi.Contracts;
using OrdersApi.Data;
using OrdersApi.Domain;

namespace OrdersApi.Services;

public sealed class OrderService(OrdersDbContext db) : IOrderService
{
    public async Task<PagedResponse<OrderResponse>> GetOrdersAsync(int page, int pageSize, CancellationToken ct)
    {
        page = Math.Max(1, page);
        pageSize = Math.Clamp(pageSize, 1, 100);

        var totalCount = await db.Orders.CountAsync(ct);

        var orders = await db.Orders
            .AsNoTracking()
            .Include(o => o.Customer)
            .Include(o => o.Items)
            .OrderByDescending(o => o.CreatedAtUtc)
            .Skip((page - 1) * pageSize)
            .Take(pageSize)
            .ToListAsync(ct);

        var responses = orders.Select(MapToResponse).ToList();
        return new PagedResponse<OrderResponse>(responses, page, pageSize, totalCount);
    }

    public async Task<OrderResponse?> GetByIdAsync(Guid id, CancellationToken ct)
    {
        var order = await db.Orders
            .AsNoTracking()
            .Include(o => o.Customer)
            .Include(o => o.Items)
            .FirstOrDefaultAsync(o => o.Id == id, ct);

        return order is null ? null : MapToResponse(order);
    }

    public async Task<(OrderResponse? Order, string? Error)> CreateAsync(CreateOrderRequest request, CancellationToken ct)
    {
        if (request.Items.Count == 0)
        {
            return (null, "Order must contain at least one item.");
        }

        if (request.Items.Any(i => i.Quantity <= 0))
        {
            return (null, "Item quantity must be greater than zero.");
        }

        var customer = await db.Customers.FirstOrDefaultAsync(c => c.Id == request.CustomerId, ct);
        if (customer is null)
        {
            return (null, $"Customer '{request.CustomerId}' was not found.");
        }

        var productIds = request.Items.Select(i => i.ProductId).Distinct().ToList();
        var products = await db.Products
            .Where(p => productIds.Contains(p.Id) && p.IsActive)
            .ToDictionaryAsync(p => p.Id, ct);

        var order = new Order
        {
            OrderNumber = $"ORD-{DateTimeOffset.UtcNow:yyyyMMdd}-{Guid.NewGuid().ToString("N")[..6].ToUpperInvariant()}",
            CustomerId = customer.Id,
            Customer = customer,
            Currency = string.IsNullOrWhiteSpace(request.Currency) ? "USD" : request.Currency.Trim().ToUpperInvariant(),
            Status = OrderStatus.Pending,
            CreatedAtUtc = DateTimeOffset.UtcNow
        };

        foreach (var itemReq in request.Items)
        {
            if (!products.TryGetValue(itemReq.ProductId, out var product))
            {
                return (null, $"Product '{itemReq.ProductId}' was not found or is inactive.");
            }

            if (product.StockQuantity < itemReq.Quantity)
            {
                return (null, $"Insufficient stock for SKU '{product.Sku}'.");
            }

            product.StockQuantity -= itemReq.Quantity;

            order.Items.Add(new OrderItem
            {
                ProductId = product.Id,
                Sku = product.Sku,
                ProductName = product.Name,
                Quantity = itemReq.Quantity,
                UnitPrice = product.UnitPrice
            });
        }

        order.TotalAmount = order.Items.Sum(i => i.LineTotal);

        db.Orders.Add(order);
        await db.SaveChangesAsync(ct);

        return (MapToResponse(order), null);
    }

    public async Task<(bool Success, string? Error)> CancelAsync(Guid id, CancellationToken ct)
    {
        var order = await db.Orders
            .Include(o => o.Items)
            .FirstOrDefaultAsync(o => o.Id == id, ct);

        if (order is null)
        {
            return (false, "Order not found.");
        }

        if (order.Status is OrderStatus.Shipped or OrderStatus.Delivered)
        {
            return (false, $"Cannot cancel an order in '{order.Status}' status.");
        }

        if (order.Status == OrderStatus.Cancelled)
        {
            return (true, null);
        }

        var productIds = order.Items.Select(i => i.ProductId).Distinct().ToList();
        var products = await db.Products
            .Where(p => productIds.Contains(p.Id))
            .ToDictionaryAsync(p => p.Id, ct);

        foreach (var item in order.Items)
        {
            if (products.TryGetValue(item.ProductId, out var product))
            {
                product.StockQuantity += item.Quantity;
            }
        }

        order.Status = OrderStatus.Cancelled;
        order.UpdatedAtUtc = DateTimeOffset.UtcNow;

        await db.SaveChangesAsync(ct);
        return (true, null);
    }

    private static OrderResponse MapToResponse(Order order) =>
        new(
            order.Id,
            order.OrderNumber,
            order.CustomerId,
            order.Customer?.FullName ?? string.Empty,
            order.Status,
            order.TotalAmount,
            order.Currency,
            order.CreatedAtUtc,
            order.Items.Select(i => new OrderItemResponse(
                i.ProductId,
                i.Sku,
                i.ProductName,
                i.Quantity,
                i.UnitPrice,
                i.LineTotal)).ToList());
}
