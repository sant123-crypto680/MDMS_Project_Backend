# MDMS Backend (Phase 2 — Behaviour, Access & Operational Workflows)

ASP.NET Core 10 Web API backend for the **Meter Data Management System (MDMS)** built with **Entity Framework Core**, **PostgreSQL**, **ASP.NET Core Identity `PasswordHasher`**, **JWT Bearer Authentication**, **QuestPDF**, and layered **Application Services + DTOs**.

---

## Architecture Overview

- **Controllers (`Controllers/`)**: Thin HTTP endpoints with `[Authorize]` policies and Swagger/OpenAPI contracts. Zero direct `ApplicationDbContext` queries in controllers; all business rules live in `Services/`.
- **Authorization (`Authorization/`)**: Centralized `ClaimsPrincipalExtensions` reading validated JWT claims (`sub` / `NameIdentifier`, `role`, `jti`, `ZoneId`). Role/zone/customer scope is enforced server-side against PostgreSQL records.
- **Services (`Services/`)**:
  - `AuthService` & `TokenService`: Login, refresh token rotation, logout revocation, password change, forgot/reset password with single-use hashed SHA-256 expiring links, and immediate blocking of `Deactivated` accounts.
  - `ZoneService`, `UserManagementService`, `MeterService`: Role-scoped CRUD, 1-owner-1-zone meter validation, Zone Admin role assignment checks, deactivation impact preview, soft deactivation, and bulk deactivation.
  - `AlertService`, `BillingQueryService`, `TariffService`, `NotificationService`, `SettingsService`: Role/zone/customer-scoped operational queries and persisted settings/notification workflows.
  - `AnalyticsService` & `Utils/ReadingAggregator`: Live database aggregation of `MeterReadings` (`Day` 24h, `Week` 7d, `Month` Week 1–5, `Year` 12m) and Enterprise Heat-Map intensities.
  - `ReportPdfService` & `DataTransferService`: QuestPDF report/bill generation (using stored `BillDays` without tariff recalculation), transactional CSV imports with preview & error CSVs, and formula-injection-safe CSV exports (`=`, `+`, `-`, `@` escaped).
  - `AuditService`: Append-only audit logging across authentication, CRUD, settings, and CSV operations.
- **Middleware (`Middleware/`)**: `GlobalExceptionHandler` converting domain/validation/concurrency errors into RFC 7807 `ProblemDetails`.

---

## Configuration & Environment Setup

Copy `appsettings.example.json` to `appsettings.json` (git-ignored) or supply values via .NET User Secrets / environment variables:

```bash
dotnet user-secrets set "ConnectionStrings:DefaultConnection" "Host=localhost;Database=mdms;Username=postgres;Password=YOUR_PASSWORD;SSL Mode=Require;Trust Server Certificate=true"
dotnet user-secrets set "Jwt:Key" "YOUR_STRONG_32_PLUS_CHAR_SECRET_SIGNING_KEY"
dotnet user-secrets set "Jwt:Issuer" "MDMS_Backend"
dotnet user-secrets set "Jwt:Audience" "MDMS_Frontend"
dotnet user-secrets set "FrontendBaseUrl" "http://localhost:3000"
```

Optional SMTP secrets (for live email delivery):

```bash
dotnet user-secrets set "Smtp:Host" "smtp.example.com"
dotnet user-secrets set "Smtp:Port" "587"
dotnet user-secrets set "Smtp:Username" "USER"
dotnet user-secrets set "Smtp:Password" "PASS"
dotnet user-secrets set "Smtp:FromAddress" "noreply@mdms.local"
dotnet user-secrets set "Smtp:EnableSsl" "true"
```

> **Simulated Email / SMS Limitation (Phase 2):**
> When `Smtp:Host` is left blank in Development, `EmailService` writes onboarding/password-reset email previews to the `DevMailMessages` table, inspectable via `GET /api/DevMailbox` (disabled outside Development). SMS notification preferences are persisted per user and per zone, while external SMS gateway dispatch remains Phase 3 scope.

---

## Database Migrations & Running Locally

```powershell
dotnet restore
if (-not (Test-Path .env)) { Copy-Item .env.example .env }
docker compose up -d postgres rabbitmq api worker
dotnet run --launch-profile http
```

### Bulk meter commands

The bulk command API publishes persistent messages to RabbitMQ. Configure the broker with environment variables:

- `RABBITMQ_HOST`, `RABBITMQ_USERNAME`, `RABBITMQ_PASSWORD` (required)
- `RABBITMQ_PORT` (default `5672`)
- `RABBITMQ_VIRTUAL_HOST` (default `/`)
- `RABBITMQ_EXCHANGE` (default `mdms.meter-commands`)
- `RABBITMQ_QUEUE` (default `mdms.meter-commands`)
- `RABBITMQ_ROUTING_KEY` (default `meter.command`)

The API declares a durable direct exchange and queue, binds the configured routing key, and waits for publisher confirmation for each command.

For local API runs, use the Docker Compose Worker (`docker compose up -d postgres rabbitmq api worker`) so it shares the same PostgreSQL database and RabbitMQ queue as the terminal API. The Development API loads local settings from `.env`; container environment values override them. Set `MDMS_WORKER_PING_ALWAYS_FAIL=true` to simulate failed pings for every meter, or set `MDMS_WORKER_PING_FAIL_METER_IDS` to a comma-separated list of meter IDs to fail selectively. Transient command failures are retried up to three attempts.

### Fixed-tariff billing

Set `Billing:RatePerUnit` (or the `Billing__RatePerUnit` environment variable) to a positive decimal amount per kWh. The Docker Compose example reads this from `BILLING_RATE_PER_UNIT` and defaults to `5.00`. Generate one bill for a meter and calendar month with `POST /api/billing/generate`, passing `meterId` and `billingMonth` in `YYYY-MM` format. Only Enterprise and Zone Admin roles can generate bills; Zone Admin access is limited to the zone in the caller's token. Existing role-scoped `GET /api/bills` and `GET /api/bills/{id}` endpoints provide bill listing and details.

Set `Alerts:HighConsumptionThreshold` (or the `Alerts__HighConsumptionThreshold` environment variable) to a positive kWh value. Bill generation creates one pending high-consumption alert when the monthly consumption is strictly greater than this threshold. `GET /api/alerts` returns alerts scoped to the caller: end users see their own meters' alerts, Zone Admins see their assigned zone, and Enterprise users see all zones.

## Docker Compose

The Compose stack builds the Razor Pages web app from the sibling `MDMS_Project_RazorPages` folder, plus the API and Worker from this repository. Copy `.env.example` to `.env`, update the development-only values as needed, then run:

```bash
docker compose up --build -d
```

The Razor Pages repository also includes a Compose entry point that includes this stack, so the same command works from either repository directory:

```powershell
Set-Location ..\MDMS_Project_RazorPages
docker compose up --build -d
```

The Docker web app is available at `http://localhost:5136` and the Docker API at `http://localhost:5178`. The terminal API uses `http://localhost:5181`; the terminal Razor Pages app uses `http://localhost:5137`. Both terminal apps connect to the same Compose PostgreSQL and RabbitMQ services through host ports `5433` and `5673`. PostgreSQL and RabbitMQ are reachable between containers by the `postgres` and `rabbitmq` hostnames.

Swagger UI is served at `/swagger` and Scalar UI at `/scalar/v1`.

### Compose environment variables

Compose reads `.env` from the repository root. Start from the example file and keep real or personal values in the ignored `.env` file:

```powershell
Copy-Item .env.example .env
```

The `.env.example` values are for a local demo only. Set or review these variables in `.env`:

- `POSTGRES_DB`, `POSTGRES_USER`, `POSTGRES_PASSWORD`: PostgreSQL database and login.
- `RABBITMQ_DEFAULT_USER`, `RABBITMQ_DEFAULT_PASS`: RabbitMQ login used by the API and Worker.
- `JWT_KEY`: signing key for local JWTs; replace it with a strong secret outside a local demo.
- `JWT_ISSUER`, `JWT_AUDIENCE`, `JWT_ACCESS_TOKEN_EXPIRATION_MINUTES`, `JWT_REFRESH_TOKEN_EXPIRATION_DAYS`: JWT validation and token lifetime settings.
- `BILLING_RATE_PER_UNIT`, `ALERT_HIGH_CONSUMPTION_THRESHOLD`: fixed billing rate and high-consumption alert threshold.
- `WEB_PORT`, `API_PORT`: host ports for the web app and API.
- `MDMS_WORKER_PING_ALWAYS_FAIL`, `MDMS_WORKER_PING_FAIL_METER_IDS`: optional Worker demo switches for simulating ping failures; unset/false and empty by default.

The Compose file supplies container connection strings and RabbitMQ settings. In Development, the API loads the ignored `.env` file automatically and connects to the same Compose PostgreSQL and RabbitMQ services as the Docker Worker. The local API uses `LOCAL_POSTGRES_PORT`, `RABBITMQ_HOST`, and `RABBITMQ_PORT` from `.env`; Compose overrides these with container hostnames and internal port `5672`. The API also reads `Jwt__Key`, `Jwt__Issuer`, `Jwt__Audience`, `Billing__RatePerUnit`, `Alerts__HighConsumptionThreshold`, and `FrontendBaseUrl`. SMTP settings are optional and use the `Smtp__Host`, `Smtp__Port`, `Smtp__Username`, `Smtp__Password`, `Smtp__FromAddress`, and `Smtp__EnableSsl` configuration keys.

Start, inspect, and stop the stack from the repository root:

```powershell
docker compose up --build -d
docker compose ps
docker compose logs -f api worker
docker compose down
```

`docker compose down` stops and removes the containers but preserves the named PostgreSQL volume. Do not add `-v` unless you intend to delete the local database. To use the example file without creating `.env`, pass `--env-file .env.example` to each `docker compose` command.

### Tests

Run the backend tests from the repository root:

```powershell
dotnet test Tests\MDMS.Tests\MDMS.Tests.csproj
```

The tests use an in-memory SQLite database and cover fixed-tariff calculation, duplicate billing periods, alert-threshold boundaries, mock payment success/failure and duplicate-payment prevention, bulk command validation/creation, and Worker handling of duplicate completed messages.

### Bulk command demo

With the stack healthy and the Worker ping-failure switches left off, this PowerShell demo logs in as the Enterprise user, submits one `Ping`, polls its summary until processing ends, then prints the per-meter result:

```powershell
$baseUrl = 'http://localhost:5178'
$login = Invoke-RestMethod -Method Post -Uri "$baseUrl/api/Auth/login" `
    -ContentType 'application/json' `
    -Body (@{ email = 'rajesh.enterprise@mdms.com'; password = '12345' } | ConvertTo-Json)
$headers = @{ Authorization = "Bearer $($login.accessToken)" }

$request = Invoke-RestMethod -Method Post -Uri "$baseUrl/api/meter-commands/bulk" `
    -Headers $headers -ContentType 'application/json' `
    -Body (@{ type = 'Ping'; meterIds = @('MTR-1001') } | ConvertTo-Json)
$requestId = $request.requestId
$deadline = (Get-Date).AddSeconds(30)

do {
    $summary = Invoke-RestMethod -Method Get -Uri "$baseUrl/api/meter-commands/$requestId" -Headers $headers
    $activeCount = 0
    foreach ($status in @('Pending', 'Queued', 'Processing')) {
        $count = $summary.statusCounts.$status
        if ($null -ne $count) { $activeCount += $count }
    }
    if ($activeCount -eq 0) { break }
    if ((Get-Date) -ge $deadline) { throw "Timed out waiting for command request $requestId" }
    Start-Sleep -Seconds 1
} while ($true)

$commands = Invoke-RestMethod -Method Get -Uri "$baseUrl/api/meter-commands/$requestId/commands" -Headers $headers
$commands | ConvertTo-Json -Depth 6
if (@($commands | Where-Object { $_.status -ne 'Succeeded' }).Count -gt 0) {
    throw "The demo command did not succeed; inspect its error and the Worker logs."
}
```

The returned `requestId` can also be used with `GET /api/meter-commands/{requestId}` for status counts or `GET /api/meter-commands/{requestId}/commands` for individual command results. For a `LatestReading` demo, use `type = 'LatestReading'`. Bulk requests are available to Enterprise and Zone Admin users; Zone Admins are restricted to meters in their token's zone.

For billing, an Enterprise or Zone Admin can generate a bill with `POST /api/billing/generate` and a JSON body such as `{"meterId":"MTR-1001","billingMonth":"YYYY-MM"}` (replace `YYYY-MM` with the target calendar month). Choose a month with stored readings and no existing bill for that meter; duplicate meter-period bills return `409 Conflict`. Bill owners can list their bills at `GET /api/bills`, view payment history at `GET /api/bills/{billId}/payments`, and submit a mock payment to `POST /api/bills/{billId}/payments/mock` with a body such as `{"method":"UPI","simulateSuccess":true}`. Available method labels are `UPI`, `Card`, and `NetBanking`; no card or account data is accepted. `GET /api/alerts` returns alerts within the caller's user/zone scope.

---

## Development Seed Accounts

All seeded accounts share the development password **`12345`** (change after login via `/api/Auth/change-password`):

| Role | Name | Email | Zone |
| --- | --- | --- | --- |
| `enterprise` | Rajesh Kumar | `rajesh.enterprise@mdms.com` | Organisation-wide |
| `zone_admin` | Priya Sharma | `priya.mangalore@mdms.com` | `ZN-001` (Mangalore) |
| `zone_admin` | Anand Shetty | `anand.udupi@mdms.com` | `ZN-002` (Udupi) |
| `zone_admin` | Deepa Rao | `deepa.surathkal@mdms.com` | `ZN-003` (Surathkal) |
| `zone_admin` | Kiran Bhat | `kiran.mulki@mdms.com` | `ZN-004` (Mulki) |
| `end_user` | Santosh Saw | `santosh.saw@example.com` | `ZN-001` (2 meters) |

---

## Key Endpoint Groups

- **Auth**: `POST /api/Auth/login`, `refresh`, `logout`, `change-password`, `forgot-password`, `reset-password`
- **Zones & Map**: `GET/POST/PUT /api/Zones`, `GET /api/Zones/{id}/deactivation-impact`, `PATCH /api/Zones/{id}/status`, `GET /api/Dashboard/enterprise-map`
- **Customers & Users**: `GET/POST/PUT /api/Customers`, `PATCH /api/Customers/{id}/status`, `POST /api/Customers/bulk-deactivate`, `/api/Users`
- **Meters**: `GET/POST/PUT /api/Meters`, `PATCH /api/Meters/{id}/status`, `POST /api/Meters/bulk-deactivate`
- **Imports & Exports**: `POST /api/Imports/customers`, `POST /api/Imports/meters` (supports `?preview=true&importValidOnly=true`), `GET /api/Exports/meters`, `audit-logs`, `reports`
- **Analytics & Reports**: `GET /api/Analytics/consumption`, `GET /api/Analytics/meter/{meterId}`, `GET /api/Analytics/enterprise-heatmap`, `GET /api/Bills/{id}/pdf`, `GET /api/Reports/zone-consumption`, `meter/{meterId}`, `enterprise-comparison`, `audit-logs`
- **Notifications, Settings & Audit Logs**: `/api/Notifications`, `/api/Settings/{profile|zone|enterprise}`, `/api/AuditLogs`
