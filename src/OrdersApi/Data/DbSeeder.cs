using System.Text.RegularExpressions;
using Microsoft.EntityFrameworkCore;
using OrdersApi.Domain;

namespace OrdersApi.Data;

public static class DbSeeder
{
    public static async Task SeedAsync(OrdersDbContext db, CancellationToken ct = default)
    {
        var created = await db.Database.EnsureCreatedAsync(ct);
        if (!created && db.Database.IsSqlite())
        {
            // Previous releases used EnsureCreated and have no migration history.
            // Every schema change in this release is a new table or index.
            var schema = Regex.Replace(db.Database.GenerateCreateScript(),
                @"^(CREATE (?:TABLE|(?:UNIQUE )?INDEX)) ", "$1 IF NOT EXISTS ", RegexOptions.Multiline);
            await using var transaction = await db.Database.BeginTransactionAsync(ct);
            await db.Database.ExecuteSqlRawAsync(schema, ct);
            await transaction.CommitAsync(ct);
        }

        if (!await db.DiscountCoupons.AnyAsync(ct))
        {
            db.DiscountCoupons.AddRange(
                new DiscountCoupon { Code = "WELCOME10", Percentage = 10 },
                new DiscountCoupon { Code = "SAVE5", FixedAmount = 5, Currency = "USD", MinimumSubtotal = 25 });
        }

        if (await db.Products.AnyAsync(ct))
        {
            await db.SaveChangesAsync(ct);
            return;
        }

        var products = new[]
        {
            new Product { Sku = "KB-MECH-01", Name = "Mechanical Keyboard 75%", UnitPrice = 149.00m, StockQuantity = 50 },
            new Product { Sku = "MS-ERGO-02", Name = "Wireless Ergonomic Mouse", UnitPrice = 89.50m, StockQuantity = 75 },
            new Product { Sku = "MN-4K-27", Name = "27-inch 4K IPS Monitor", UnitPrice = 429.00m, StockQuantity = 25 },
            new Product { Sku = "HB-USBC-09", Name = "USB-C 9-in-1 Dock", UnitPrice = 69.00m, StockQuantity = 100 }
        };

        var customers = new[]
        {
            new Customer { Email = "alice@example.com", FullName = "Alice Mercer", Tier = "Pro" },
            new Customer { Email = "bob@example.com", FullName = "Bob Chen", Tier = "Standard" }
        };

        db.Products.AddRange(products);
        db.Customers.AddRange(customers);
        await db.SaveChangesAsync(ct);
    }
}
