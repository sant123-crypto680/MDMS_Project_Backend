using Microsoft.EntityFrameworkCore;
using MDMS_PRoject_Backend.Data;
using MDMS.Worker;
using MDMS.Worker.Commands;

var builder = Host.CreateApplicationBuilder(args);
var connectionString = builder.Configuration.GetConnectionString("DefaultConnection");
if (string.IsNullOrWhiteSpace(connectionString) ||
    connectionString.Contains("YOUR_DB_HOST", StringComparison.OrdinalIgnoreCase))
{
    throw new InvalidOperationException(
        "ConnectionStrings:DefaultConnection must be configured for the MDMS Worker.");
}

builder.Services.AddDbContext<ApplicationDbContext>(options => options.UseNpgsql(connectionString));
builder.Services.AddScoped<MeterCommandProcessor>();
builder.Services.AddHostedService<Worker>();

var host = builder.Build();
await host.RunAsync();
