using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using OrdersApi.Domain;

namespace OrdersApi.Data.Configurations;

internal sealed class WebhookConfiguration :
    IEntityTypeConfiguration<WebhookSubscription>, IEntityTypeConfiguration<WebhookDeliveryLog>
{
    public void Configure(EntityTypeBuilder<WebhookSubscription> entity)
    {
        entity.Property(x => x.Url).HasMaxLength(2048);
        entity.Property(x => x.Secret).HasMaxLength(128);
        entity.Property(x => x.EventType).HasMaxLength(64);
    }

    public void Configure(EntityTypeBuilder<WebhookDeliveryLog> entity)
    {
        entity.Property(x => x.AttemptedAtUtc)
            .HasConversion(value => value.UtcTicks, ticks => new DateTimeOffset(ticks, TimeSpan.Zero));
        entity.HasIndex(x => new { x.SubscriptionId, x.AttemptedAtUtc });
        entity.Property(x => x.EventType).HasMaxLength(64);
        entity.Property(x => x.Error).HasMaxLength(200);
        entity.HasOne<WebhookSubscription>().WithMany().HasForeignKey(x => x.SubscriptionId);
        entity.HasOne<Order>().WithMany().HasForeignKey(x => x.OrderId);
    }
}
