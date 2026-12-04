using Microsoft.EntityFrameworkCore;
using OrdersApi.Contracts;
using OrdersApi.Data;
using OrdersApi.Domain;
using OrdersApi.Webhooks;

namespace OrdersApi.Services;

public sealed class OrderService(OrdersDbContext db, IOrderWebhookNotifier? webhooks = null) : IOrderService
{
    public async Task<PagedResponse<OrderResponse>> GetOrdersAsync(int page, int pageSize, CancellationToken ct)
    {
        page = Math.Max(1, page);
        pageSize = Math.Clamp(pageSize, 1, 100);

        var totalCount = await db.Orders.CountAsync(ct);

        // SQLite cannot order EF DateTimeOffset columns directly.
        var offset = (long)(page - 1) * pageSize;
        var orders = await db.Orders
            .FromSql($"""
                SELECT * FROM Orders
                ORDER BY julianday(CreatedAtUtc) DESC, Id
                LIMIT {pageSize} OFFSET {offset}
                """)
            .AsNoTracking()
            .Include(o => o.Customer)
            .Include(o => o.Items)
            .ToListAsync(ct);

        var responses = orders.OrderByDescending(o => o.CreatedAtUtc).ThenBy(o => o.Id).Select(MapToResponse).ToList();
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
        var (order, error) = await PrepareOrderAsync(request, ct);
        if (order is null)
        {
            return (null, error);
        }

        if (!await SaveNewOrderAsync(order, ct))
        {
            return (null, "Inventory changed. Please retry the order.");
        }

        if (webhooks is not null)
        {
            await webhooks.NotifyAsync(OrderWebhookNotifier.OrderCreated, order, ct);
        }

        return (MapToResponse(order), null);
    }

    internal async Task<(Order? Order, string? Error)> PrepareOrderAsync(
        CreateOrderRequest request, CancellationToken ct)
    {
        if (request.Items is not { Count: > 0 })
        {
            return (null, "Order must contain at least one item.");
        }

        if (request.Items.Any(i => i is null || i.Quantity <= 0))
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

        foreach (var group in request.Items.GroupBy(item => item.ProductId))
        {
            if (!products.TryGetValue(group.Key, out var product))
            {
                return (null, $"Product '{group.Key}' was not found or is inactive.");
            }

            if (product.StockQuantity < group.Sum(item => (long)item.Quantity))
            {
                return (null, $"Insufficient stock for SKU '{product.Sku}'.");
            }
        }

        foreach (var itemReq in request.Items)
        {
            var product = products[itemReq.ProductId];
            order.Items.Add(new OrderItem
            {
                ProductId = product.Id,
                Product = product,
                Sku = product.Sku,
                ProductName = product.Name,
                Quantity = itemReq.Quantity,
                UnitPrice = product.UnitPrice
            });
        }

        order.TotalAmount = order.Items.Sum(i => i.LineTotal);

        return (order, null);
    }

    internal async Task<bool> SaveNewOrderAsync(Order order, CancellationToken ct)
    {
        foreach (var item in order.Items)
        {
            item.Product!.StockQuantity -= item.Quantity;
        }

        db.Orders.Add(order);
        try
        {
            await db.SaveChangesAsync(ct);
            return true;
        }
        catch (DbUpdateConcurrencyException)
        {
            db.ChangeTracker.Clear();
            return false;
        }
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

        var shipment = await db.Shipments.SingleOrDefaultAsync(s => s.OrderId == order.Id, ct);
        if (shipment is not null)
        {
            shipment.Status = ShipmentStatus.Cancelled;
        }

        order.Status = OrderStatus.Cancelled;
        order.UpdatedAtUtc = DateTimeOffset.UtcNow;

        try
        {
            await db.SaveChangesAsync(ct);
        }
        catch (DbUpdateConcurrencyException)
        {
            db.ChangeTracker.Clear();
            return (false, "The order or inventory changed. Please retry.");
        }

        if (webhooks is not null)
        {
            await webhooks.NotifyAsync(OrderWebhookNotifier.OrderCancelled, order, ct);
        }

        return (true, null);
    }

    internal static OrderResponse MapToResponse(Order order) =>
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
