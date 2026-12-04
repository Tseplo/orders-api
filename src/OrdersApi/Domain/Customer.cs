namespace OrdersApi.Domain;

public sealed class Customer
{
    public Guid Id { get; set; } = Guid.NewGuid();
    public required string Email { get; set; }
    public required string FullName { get; set; }
    public string Tier { get; set; } = "Standard";
    public DateTimeOffset CreatedAtUtc { get; set; } = DateTimeOffset.UtcNow;

    public List<Order> Orders { get; set; } = [];
}
