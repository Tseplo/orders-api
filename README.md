# Orders API

Minimal ASP.NET Core (.NET 10) + EF Core SQLite service for managing products, customers, and customer orders.

## Getting Started

```bash
dotnet restore
dotnet build
dotnet test
dotnet run --project src/OrdersApi
```

## Endpoints

- `GET /health` — Service health probe
- `GET /api/products` — List available products
- `GET /api/orders` — List orders with pagination
- `GET /api/orders/{id}` — Get order details
- `POST /api/orders` — Create a new order
- `POST /api/orders/{id}/cancel` — Cancel a pending order

## License

MIT — see [LICENSE](LICENSE).
