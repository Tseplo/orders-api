namespace OrdersApi.Fulfillment;

public static class TrackingNumberGenerator
{
    public static string Generate() => $"TRK-{Guid.NewGuid():N}".ToUpperInvariant();
}
