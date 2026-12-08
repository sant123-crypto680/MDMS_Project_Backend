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

```bash
# Restore and apply all EF Core migrations to PostgreSQL
dotnet restore
dotnet ef database update

# Run the Web API (also auto-migrates and seeds Phase 1/2 sample data on startup)
dotnet run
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

Run the command consumer from the repository root with `dotnet run --project MDMS.Worker`. Configure the database with `ConnectionStrings__DefaultConnection` and RabbitMQ with the variables listed above. Set `MDMS_WORKER_PING_ALWAYS_FAIL=true` to simulate failed pings for every meter, or set `MDMS_WORKER_PING_FAIL_METER_IDS` to a comma-separated list of meter IDs to fail selectively. Transient command failures are retried up to three attempts.

### Fixed-tariff billing

Set `Billing:RatePerUnit` (or the `Billing__RatePerUnit` environment variable) to a positive decimal amount per kWh. The Docker Compose example reads this from `BILLING_RATE_PER_UNIT` and defaults to `5.00`. Generate one bill for a meter and calendar month with `POST /api/billing/generate`, passing `meterId` and `billingMonth` in `YYYY-MM` format. Only Enterprise and Zone Admin roles can generate bills; Zone Admin access is limited to the zone in the caller's token. Existing role-scoped `GET /api/bills` and `GET /api/bills/{id}` endpoints provide bill listing and details.

Set `Alerts:HighConsumptionThreshold` (or the `Alerts__HighConsumptionThreshold` environment variable) to a positive kWh value. Bill generation creates one pending high-consumption alert when the monthly consumption is strictly greater than this threshold. `GET /api/alerts` returns alerts scoped to the caller: end users see their own meters' alerts, Zone Admins see their assigned zone, and Enterprise users see all zones.

## Docker Compose

The Compose stack builds the Razor Pages web app from the sibling `MDMS_Project_RazorPages` folder, plus the API and Worker from this repository. Copy `.env.example` to `.env`, update the development-only values as needed, then run:

```bash
docker compose up --build
```

The web app is available at `http://localhost:8080` and the API at `http://localhost:5178`. PostgreSQL and RabbitMQ are reachable between services by the `postgres` and `rabbitmq` hostnames. The API applies EF migrations and seeds demo data before its healthcheck passes; the Worker starts after the API is healthy.

Swagger UI is served at `/swagger` and Scalar UI at `/scalar/v1`.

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
