using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using OrdersApi.Domain;

namespace OrdersApi.Data.Configurations;

internal sealed class InvoiceConfiguration : IEntityTypeConfiguration<Invoice>
{
    public void Configure(EntityTypeBuilder<Invoice> entity)
    {
        entity.HasIndex(x => x.InvoiceNumber).IsUnique();
        entity.HasOne<Order>().WithOne().HasForeignKey<Invoice>(x => x.OrderId);
        entity.Property(x => x.InvoiceNumber).HasMaxLength(32);
        entity.Property(x => x.Currency).HasMaxLength(3);
        entity.Property(x => x.CouponCode).HasMaxLength(64);
        entity.Property(x => x.Subtotal).HasPrecision(18, 2);
        entity.Property(x => x.DiscountAmount).HasPrecision(18, 2);
        entity.Property(x => x.TaxAmount).HasPrecision(18, 2);
        entity.Property(x => x.TotalAmount).HasPrecision(18, 2);
    }
}
