using System.Security.Claims;
using System.Text;
using System.Text.Json.Serialization;
using Microsoft.AspNetCore.Authentication.JwtBearer;
using Microsoft.AspNetCore.Authorization;
using Microsoft.EntityFrameworkCore;
using Microsoft.IdentityModel.Tokens;
using MDMS_PRoject_Backend.Data;
using MDMS_PRoject_Backend.Application.BulkCommands;
using MDMS_PRoject_Backend.Application.Billing;
using MDMS_PRoject_Backend.Infrastructure.Messaging;
using MDMS_PRoject_Backend.Middleware;
using MDMS_PRoject_Backend.Services;
using QuestPDF.Infrastructure;
using Scalar.AspNetCore;

// Load ignored local development settings for `dotnet run`; container environment variables take precedence.
if (string.Equals(Environment.GetEnvironmentVariable("ASPNETCORE_ENVIRONMENT"), "Development", StringComparison.OrdinalIgnoreCase))
{
    var localEnvPath = Path.Combine(Directory.GetCurrentDirectory(), ".env");
    if (File.Exists(localEnvPath))
    {
        foreach (var line in File.ReadLines(localEnvPath))
        {
            var entry = line.Trim();
            if (entry.Length == 0 || entry.StartsWith('#'))
                continue;

            var separator = entry.IndexOf('=');
            if (separator <= 0)
                continue;

            var key = entry[..separator].Trim();
            var value = entry[(separator + 1)..].Trim().Trim('"');
            if (Environment.GetEnvironmentVariable(key) is null)
                Environment.SetEnvironmentVariable(key, value);
        }
    }

    if (Environment.GetEnvironmentVariable("ConnectionStrings__DefaultConnection") is null &&
        int.TryParse(Environment.GetEnvironmentVariable("LOCAL_POSTGRES_PORT"), out var localPostgresPort) &&
        !string.IsNullOrWhiteSpace(Environment.GetEnvironmentVariable("POSTGRES_DB")) &&
        !string.IsNullOrWhiteSpace(Environment.GetEnvironmentVariable("POSTGRES_USER")) &&
        Environment.GetEnvironmentVariable("POSTGRES_PASSWORD") is { } localPostgresPassword)
    {
        var localConnection = new Npgsql.NpgsqlConnectionStringBuilder
        {
            Host = "127.0.0.1",
            Port = localPostgresPort,
            Database = Environment.GetEnvironmentVariable("POSTGRES_DB"),
            Username = Environment.GetEnvironmentVariable("POSTGRES_USER"),
            Password = localPostgresPassword
        };
        Environment.SetEnvironmentVariable("ConnectionStrings__DefaultConnection", localConnection.ConnectionString);
    }
}
// PHASE 2: Set QuestPDF Community License so we can generate PDF bills and reports
QuestPDF.Settings.License = LicenseType.Community;

var builder = WebApplication.CreateBuilder(args);

// Add services to the container.
builder.Services.AddControllers()
    .AddJsonOptions(options =>
    {
        // Prevent cycle errors during JSON serialization of related entities
        options.JsonSerializerOptions.ReferenceHandler = ReferenceHandler.IgnoreCycles;
        options.JsonSerializerOptions.DefaultIgnoreCondition = JsonIgnoreCondition.WhenWritingNull;
    });

// Configure PostgreSQL Database Context & Validate Critical Secrets at Startup
var connectionString = builder.Configuration.GetConnectionString("DefaultConnection");
if (string.IsNullOrWhiteSpace(connectionString) || connectionString.Contains("YOUR_DB_HOST", StringComparison.OrdinalIgnoreCase))
{
    throw new InvalidOperationException("Database ConnectionStrings:DefaultConnection must be configured via appsettings, environment variables, or user-secrets.");
}
builder.Services.AddDbContext<ApplicationDbContext>(options =>
    options.UseNpgsql(connectionString, postgres =>
        postgres.EnableRetryOnFailure(
            maxRetryCount: 8,
            maxRetryDelay: TimeSpan.FromSeconds(10),
            errorCodesToAdd: null)));

// Configure CORS (restrict to configured FrontendBaseUrl in production, allow local dev)
var configuredFrontendOrigin = builder.Configuration["FrontendBaseUrl"];

// Configure CORS for frontend access (AllowCredentials is required for HttpOnly cookies)

builder.Services.AddCors(options =>
{
    options.AddPolicy("AllowAll", policy =>
    {

        if (!builder.Environment.IsDevelopment() && !string.IsNullOrWhiteSpace(configuredFrontendOrigin))
        {
            policy.WithOrigins(configuredFrontendOrigin.TrimEnd('/'))
                  .AllowAnyMethod()
                  .AllowAnyHeader();
        }
        else
        {
            policy.AllowAnyOrigin()
                  .AllowAnyMethod()
                  .AllowAnyHeader();
        }

        policy.WithOrigins("http://localhost:5173", "https://localhost:5173")
              .AllowAnyMethod()
              .AllowAnyHeader()
              .AllowCredentials();

    });
});

// Register TokenService, AuditService, EmailService & Application Services (Business Logic Layer)
builder.Services.AddScoped<TokenService>();
builder.Services.AddScoped<AuditService>();
builder.Services.AddScoped<IEmailService, EmailService>();
builder.Services.AddScoped<IAuthService, AuthService>();
builder.Services.AddScoped<IZoneService, ZoneService>();
builder.Services.AddScoped<IUserManagementService, UserManagementService>();
builder.Services.AddScoped<IMeterService, MeterService>();
builder.Services.AddScoped<IAlertService, AlertService>();
builder.Services.AddScoped<IBillingQueryService, BillingQueryService>();
builder.Services.AddScoped<IBillingGenerationService, BillingGenerationService>();
builder.Services.AddSingleton<IFixedTariffBillingCalculator, FixedTariffBillingCalculator>();
builder.Services.AddScoped<IMockPaymentService, MockPaymentService>();
builder.Services.AddScoped<ITariffService, TariffService>();
builder.Services.AddScoped<IDashboardService, DashboardService>();
builder.Services.AddScoped<IDataTransferService, DataTransferService>();
builder.Services.AddScoped<INotificationService, NotificationService>();
builder.Services.AddScoped<ISettingsService, SettingsService>();
builder.Services.AddScoped<IUserStatsService, UserStatsService>();
builder.Services.AddScoped<IAnalyticsService, AnalyticsService>();
builder.Services.AddScoped<IReportPdfService, ReportPdfService>();
builder.Services.AddScoped<IAdminOperationsService, AdminOperationsService>();
builder.Services.AddScoped<IBulkCommandService, BulkCommandService>();
builder.Services.AddSingleton<IBulkCommandPublisher, RabbitMqBulkCommandPublisher>();

// Standardized RFC 7807 ProblemDetails error handling
builder.Services.AddExceptionHandler<GlobalExceptionHandler>();
builder.Services.AddProblemDetails();

// Configure JWT Bearer Authentication and validate required JWT settings at startup
var jwtSection = builder.Configuration.GetSection("Jwt");
var rawJwtKey = jwtSection["Key"];
var jwtIssuer = jwtSection["Issuer"];
var jwtAudience = jwtSection["Audience"];
if (string.IsNullOrWhiteSpace(rawJwtKey) || Encoding.UTF8.GetByteCount(rawJwtKey) < 32 ||
    string.IsNullOrWhiteSpace(jwtIssuer) || string.IsNullOrWhiteSpace(jwtAudience))
{
    throw new InvalidOperationException("Jwt:Key (>= 32 bytes), Jwt:Issuer, and Jwt:Audience must be configured.");
}
if (!builder.Environment.IsDevelopment() && rawJwtKey.Contains("REPLACE_WITH", StringComparison.OrdinalIgnoreCase))
{
    throw new InvalidOperationException("Default placeholder Jwt:Key cannot be used outside Development.");
}
var jwtKey = Encoding.UTF8.GetBytes(rawJwtKey);

builder.Services.AddAuthentication(options =>
{
    options.DefaultAuthenticateScheme = JwtBearerDefaults.AuthenticationScheme;
    options.DefaultChallengeScheme = JwtBearerDefaults.AuthenticationScheme;
})
.AddJwtBearer(options =>
{
    options.TokenValidationParameters = new TokenValidationParameters
    {
        ValidateIssuer = true,           // Ensure token was issued by our backend
        ValidateAudience = true,         // Ensure token is meant for our frontend
        ValidateLifetime = true,         // Reject expired access tokens (401 Unauthorized)
        ValidateIssuerSigningKey = true, // Verify token signature using our secret key
        ClockSkew = TimeSpan.Zero,       // No extra grace period after token expires
        ValidIssuer = jwtSection["Issuer"],
        ValidAudience = jwtSection["Audience"],
        IssuerSigningKey = new SymmetricSecurityKey(jwtKey)
    };

    // PHASE 2: On every authenticated request, verify the user is not Deactivated in the database.
    // Even if they still hold a valid JWT, a deactivated user is immediately blocked.
    options.Events = new JwtBearerEvents
    {
        OnTokenValidated = async context =>
        {
            var userId = context.Principal?.FindFirstValue(ClaimTypes.NameIdentifier);
            if (string.IsNullOrEmpty(userId))
            {
                context.Fail("Missing user identifier.");
                return;
            }

            var db = context.HttpContext.RequestServices.GetRequiredService<ApplicationDbContext>();
            var isActive = await db.Users.AnyAsync(u => u.Id == userId && u.Status != "Deactivated");
            if (!isActive)
            {
                context.Fail("User account is deactivated.");
            }
        }
    };
});

// Require authentication by default on all endpoints unless [AllowAnonymous] is specified
builder.Services.AddAuthorization(options =>
{
    options.FallbackPolicy = new AuthorizationPolicyBuilder()
        .RequireAuthenticatedUser()
        .Build();
});

// Configure OpenAPI (Native .NET 10 document generator) with JWT Bearer Auth for Swagger UI
builder.Services.AddOpenApi(options =>
{
    options.AddDocumentTransformer((document, context, cancellationToken) =>
    {
        document.Components ??= new Microsoft.OpenApi.OpenApiComponents();
        document.Components.SecuritySchemes ??= new Dictionary<string, Microsoft.OpenApi.IOpenApiSecurityScheme>();
        document.Components.SecuritySchemes["Bearer"] = new Microsoft.OpenApi.OpenApiSecurityScheme
        {
            Type = Microsoft.OpenApi.SecuritySchemeType.Http,
            Scheme = "bearer",
            BearerFormat = "JWT",
            Description = "Enter your JWT access token (from POST /api/auth/login)."
        };
        document.Security ??= new List<Microsoft.OpenApi.OpenApiSecurityRequirement>();
        document.Security.Add(new Microsoft.OpenApi.OpenApiSecurityRequirement
        {
            [new Microsoft.OpenApi.OpenApiSecuritySchemeReference("Bearer", document)] = new List<string>()
        });
        return Task.CompletedTask;
    });
});

var app = builder.Build();

app.UseExceptionHandler();

// Configure the HTTP request pipeline.
// Allow anonymous access to OpenAPI JSON so Swagger UI and Scalar UI can load /openapi/v1.json without a token
app.MapOpenApi().AllowAnonymous();

// 1. Classic Swagger UI (SmartBear Swagger)
app.UseSwaggerUI(options =>
{
    options.SwaggerEndpoint("/openapi/v1.json", "MDMS API v1");
    options.RoutePrefix = "swagger"; // Serves Swagger UI directly at /swagger
});

// 2. Also keep Scalar UI available at /scalar/v1 as an additional modern option
app.MapScalarApiReference().AllowAnonymous();

app.UseCors("AllowAll");

if (!app.Environment.IsDevelopment())
{
    app.UseHsts();
    app.UseHttpsRedirection();
}

// 1st: Check and validate JWT Access Token on every incoming request
app.UseAuthentication();

// 2nd: Check [Authorize] and [Authorize(Roles = "...")] permissions
app.UseAuthorization();

app.MapControllers();

// Initialize and Seed Database
using (var scope = app.Services.CreateScope())
{
    var services = scope.ServiceProvider;
    try
    {
        var context = services.GetRequiredService<ApplicationDbContext>();
        context.Database.Migrate();
        DbInitializer.Initialize(context);
        Console.WriteLine("Database initialization and seed check completed successfully.");
    }
    catch (Exception ex)
    {
        var logger = services.GetRequiredService<ILogger<Program>>();
        logger.LogError(ex, "An error occurred while initializing or seeding the database.");
        throw;
    }
}

app.MapGet("/", () => "Backend Application is Running").AllowAnonymous();

app.Run();
