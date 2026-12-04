using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using OrdersApi.Domain;

namespace OrdersApi.Data.Configurations;

internal sealed class ShipmentConfiguration : IEntityTypeConfiguration<Shipment>
{
    public void Configure(EntityTypeBuilder<Shipment> entity)
    {
        entity.HasIndex(x => x.TrackingNumber).IsUnique();
        entity.Property(x => x.TrackingNumber).HasMaxLength(64);
        entity.Property(x => x.Carrier).HasMaxLength(100);
        entity.Property(x => x.Status).IsConcurrencyToken();
        entity.HasOne(x => x.Order).WithOne().HasForeignKey<Shipment>(x => x.OrderId);
    }
}
