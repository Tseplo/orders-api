using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using OrdersApi.Domain;

namespace OrdersApi.Data.Configurations;

internal sealed class DiscountCouponConfiguration : IEntityTypeConfiguration<DiscountCoupon>
{
    public void Configure(EntityTypeBuilder<DiscountCoupon> entity)
    {
        entity.Property(x => x.Code).HasMaxLength(64).UseCollation("NOCASE");
        entity.HasIndex(x => x.Code).IsUnique();
        entity.Property(x => x.Currency).HasMaxLength(3);
        entity.Property(x => x.Percentage).HasPrecision(5, 2);
        entity.Property(x => x.FixedAmount).HasPrecision(18, 2);
        entity.Property(x => x.MinimumSubtotal).HasPrecision(18, 2);
    }
}
