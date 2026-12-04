using Microsoft.EntityFrameworkCore;
using OrdersApi.Contracts;
using OrdersApi.Data;

namespace OrdersApi.Endpoints;

public static class ProductEndpoints
{
    public static RouteGroupBuilder MapProductEndpoints(this IEndpointRouteBuilder app)
    {
        var group = app.MapGroup("/api/products");

        group.MapGet("/", async (OrdersDbContext db, CancellationToken ct) =>
        {
            var products = await db.Products
                .AsNoTracking()
                .Where(p => p.IsActive)
                .OrderBy(p => p.Sku)
                .Select(p => new ProductResponse(p.Id, p.Sku, p.Name, p.UnitPrice, p.StockQuantity))
                .ToListAsync(ct);

            return Results.Ok(products);
        });

        return group;
    }
}
