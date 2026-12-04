using OrdersApi.Contracts;
using OrdersApi.Data;
using OrdersApi.Domain;
using OrdersApi.Services;
using OrdersApi.Webhooks;

namespace OrdersApi.Checkout;

public sealed class CheckoutService(
    OrdersDbContext db,
    OrderService orders,
    IDiscountCalculator discounts,
    TaxCalculator taxes,
    TimeProvider clock,
    IOrderWebhookNotifier webhooks) : ICheckoutService
{
    public async Task<(CheckoutQuote? Quote, string? Error)> QuoteAsync(CheckoutRequest request, CancellationToken ct)
    {
        var (_, quote, error) = await PrepareAsync(request, ct);
        return (quote, error);
    }

    public async Task<(CheckoutResponse? Checkout, string? Error)> CheckoutAsync(
        CheckoutRequest request, CancellationToken ct)
    {
        var (order, quote, error) = await PrepareAsync(request, ct);
        if (order is null || quote is null)
        {
            return (null, error);
        }

        order.Status = OrderStatus.Confirmed;
        order.TotalAmount = quote.TotalAmount;
        var invoice = new Invoice
        {
            OrderId = order.Id,
            InvoiceNumber = $"INV-{order.OrderNumber[4..]}",
            Currency = order.Currency,
            Subtotal = quote.Subtotal,
            DiscountAmount = quote.DiscountAmount,
            TaxAmount = quote.TaxAmount,
            TotalAmount = quote.TotalAmount,
            CouponCode = quote.Coupon?.Code,
            IssuedAtUtc = clock.GetUtcNow()
        };

        db.Invoices.Add(invoice);
        if (!await orders.SaveNewOrderAsync(order, ct))
        {
            return (null, "Inventory changed. Please retry checkout.");
        }

        await webhooks.NotifyAsync(OrderWebhookNotifier.OrderCreated, order, ct);
        return (new CheckoutResponse(OrderService.MapToResponse(order), quote, invoice.Id, invoice.InvoiceNumber), null);
    }

    private async Task<(Order? Order, CheckoutQuote? Quote, string? Error)> PrepareAsync(
        CheckoutRequest request, CancellationToken ct)
    {
        var currency = string.IsNullOrWhiteSpace(request.Currency) ? "USD" : request.Currency.Trim().ToUpperInvariant();
        if (currency.Length != 3 || currency.Any(c => c is < 'A' or > 'Z'))
        {
            return (null, null, "Currency must be a three-letter code.");
        }

        var (order, orderError) = await orders.PrepareOrderAsync(
            new CreateOrderRequest(request.CustomerId, currency, request.Items), ct);
        if (order is null)
        {
            return (null, null, orderError);
        }

        var subtotal = TaxCalculator.Round(order.TotalAmount);
        var (coupon, couponError) = await discounts.CalculateAsync(request.CouponCode, subtotal, order.Currency, ct);
        if (couponError is not null)
        {
            return (null, null, couponError);
        }

        var discount = coupon?.DiscountAmount ?? 0;
        var tax = taxes.Calculate(subtotal - discount);
        return (order, new CheckoutQuote(order.Currency, subtotal, discount, tax, subtotal - discount + tax, coupon), null);
    }
}
