namespace OrdersApi.Contracts;

public sealed record CheckoutRequest(
    Guid CustomerId,
    string Currency,
    IReadOnlyList<CreateOrderItemRequest> Items,
    string? CouponCode = null);

public sealed record CheckoutQuote(
    string Currency,
    decimal Subtotal,
    decimal DiscountAmount,
    decimal TaxAmount,
    decimal TotalAmount,
    CouponResponse? Coupon);

public sealed record CheckoutResponse(
    OrderResponse Order,
    CheckoutQuote Pricing,
    Guid InvoiceId,
    string InvoiceNumber);
