# Orders API — Engineering Conventions

- Target `.NET 10` (`net10.0`) with nullable reference types enabled.
- Use ASP.NET Core Minimal APIs organized under `src/OrdersApi/Endpoints/`.
- Always pass `CancellationToken` through async service, repository, and EF Core calls (`FirstOrDefaultAsync`, `ToListAsync`, `SaveChangesAsync`, etc.).
- Avoid sync-over-async calls (`.Result`, `.Wait()`, `.GetAwaiter().GetResult()`).
- Always use `IHttpClientFactory` (or typed `HttpClient`) for outbound HTTP requests; never instantiate `new HttpClient()` per request or inside loops.
- Eagerly load related entities with `.Include(...)` or use projection (`Select`) to avoid EF Core N+1 query patterns.
- Add xUnit tests in `tests/OrdersApi.Tests` for new services and endpoints.
