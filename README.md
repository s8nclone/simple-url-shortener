# Simple URL Shortener (.NET 10)

A production-ready URL Shortener service built with .NET 10, ASP.NET Core Minimal APIs, EF Core (SQLite default, SQL Server optional), Swagger UI, and built-in rate limiting.

## Features

- **Cryptographically Random Base62 Codes**: 7-character Base62 (`0-9a-zA-Z`) codes generated via `RandomNumberGenerator` with unique DB indexing and bounded collision retries.
- **Custom Aliases & Reserved-Path Protection**: Optional user-defined aliases (3–32 chars, `[a-zA-Z0-9_-]`) with reserved route protection (`api`, `swagger`, `openapi`, `scalar`, `health`, `favicon.ico`) and automatic reclamation of expired aliases.
- **Active-Link Deduplication**: Re-submitting an active URL returns the existing short link (`200 OK`) instead of creating duplicates; expired links generate fresh codes (`201 Created`).
- **Flexible Expiration**: Expire links by duration (`Minutes`, `Hours`, `Days`), by opening limit (`MaxClicks`), both together (whichever hits first), or never.
- **Concurrency-Safe Redirects & Click Analytics**: `302 Found` redirects with `Cache-Control: no-store`, atomic SQL `ExecuteUpdateAsync` click counting & `MaxClicks` enforcement, plus detailed click event logging (`User-Agent`, `Referer`, timestamp).
- **Background Cleanup Worker**: Periodic `BackgroundService` that purges expired links (and cascaded click logs) after a configurable grace period.
- **Built-in Rate Limiting & RFC 9457 Errors**: Configurable per IP `shorten` and `redirect` policies returning `429 Too Many Requests`, `Retry-After`, and `ProblemDetails` across all error codes.

---

## API Reference

| Method | Route | Description | Status Codes |
| :--- | :--- | :--- | :--- |
| `POST` | `/api/urls` | Create or deduplicate a short URL | `201`, `200`, `400`, `409`, `429` |
| `GET` | `/{code}` | Redirect to original URL and record click | `302`, `404`, `410`, `429` |
| `GET` | `/api/urls/{code}/stats` | Metadata, `clickCount`, `remainingClicks`, expiry status | `200`, `404`, `429` |
| `GET` | `/api/urls/{code}/clicks?limit=50` | Recent click event logs (`userAgent`, `referer`, timestamp) | `200`, `404`, `429` |
| `DELETE` | `/api/urls/{code}` | Delete a shortened URL and its click logs | `204`, `404` |
| `GET` | `/health` | Service health check | `200` |
| `GET` | `/swagger` | Interactive Swagger UI (Development or when `OpenApi__EnableInProduction=true`) | `200` |
| `GET` | `/openapi/v1.json` | OpenAPI v1 specification | `200` |

### Example Request (`POST /api/urls`)

```json
{
  "originalUrl": "https://example.com/articles/dotnet-10",
  "customAlias": "dotnet10",
  "expiresIn": 24,
  "expiresInUnit": "Hours",
  "maxClicks": 100
}
```

---

## Local Development

### Prerequisites
- [.NET 10 SDK](https://dotnet.microsoft.com/download/dotnet/10.0)

### Run Locally (SQLite)

```bash
dotnet restore
dotnet run --project src/UrlShortener.Api
```

EF Core migrations run automatically on startup and create `urlshortener.db` in SQLite WAL mode.
Open Swagger UI at `https://localhost:<port>/swagger` (or `http://localhost:<port>/swagger`).

### Run Automated Tests

```bash
dotnet test
```

The test suite covers unit tests (Base62 generation, URL/alias/expiration validation) and end-to-end integration tests (`WebApplicationFactory` with isolated SQLite DBs, concurrency stress tests, rate limiting, click logs, and background cleanup).

---

## Configuration

All settings can be configured via `src/UrlShortener.Api/appsettings.json` or environment variables (using `__` as section separator):

| Setting | Default | Description |
| :--- | :--- | :--- |
| `Database__Provider` | `Sqlite` | `Sqlite` or `SqlServer` |
| `ConnectionStrings__DefaultConnection` | `Data Source=urlshortener.db` | Database connection string |
| `UrlShortener__CodeLength` | `7` | Generated Base62 code length |
| `UrlShortener__MaxCollisionRetries` | `5` | Collision retry attempts |
| `UrlShortener__MaxExpirationDays` | `365` | Maximum allowed time-based expiry |
| `UrlShortener__DefaultExpirationUnit` | `Minutes` | Default unit when `expiresIn` is set without `expiresInUnit` |
| `RateLimiting__Shorten__PermitLimit` | `20` | Max `POST /api/urls` requests per IP per window |
| `RateLimiting__Redirect__PermitLimit` | `120` | Max `GET` requests per IP per window |
| `Cleanup__Enabled` | `true` | Enable expired-link cleanup background worker |
| `Cleanup__IntervalMinutes` | `60` | Cleanup worker run interval |
| `Cleanup__GracePeriodMinutes` | `60` | Retention grace period after expiry before purge |
| `OpenApi__EnableInProduction` | `false` | Expose `/swagger` and `/openapi/v1.json` in Production |

---

## Docker & SQL Server

Run the API with **SQL Server 2022 Express** using Docker Compose:

```bash
docker compose up --build
```

The API will be available at `http://localhost:8080` and Swagger UI at `http://localhost:8080/swagger`.
Override the default SQL Server password via `MSSQL_SA_PASSWORD`:

```bash
MSSQL_SA_PASSWORD="YourStrong!Passw0rd" docker compose up --build
```

To build and run the standalone container with **SQLite**:

```bash
docker build -t simple-url-shortener .
docker run -p 8080:8080 -v urlshortener_data:/data simple-url-shortener
```
