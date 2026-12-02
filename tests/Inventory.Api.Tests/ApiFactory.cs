using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;
using Npgsql;

namespace Inventory.Api.Tests;

/// <summary>
/// Runs the API in memory against the real PostgreSQL started by Docker Compose.
/// The connection string comes from ConnectionStrings__Inventory (set in compose.yaml).
/// </summary>
public sealed class ApiFactory : WebApplicationFactory<Program>
{
    /// <summary>
    /// Each test class gets its own factory, so its own connection pool, and the classes run in parallel.
    /// Npgsql's default of 100 connections per pool would let four classes' concurrency tests exceed
    /// PostgreSQL's max_connections (100) and fail with "too many clients" (inventory run 4).
    /// </summary>
    private const int MaxPoolSize = 20;

    protected override void ConfigureWebHost(IWebHostBuilder builder)
    {
        var connection = new NpgsqlConnectionStringBuilder(
            Environment.GetEnvironmentVariable("ConnectionStrings__Inventory")
            ?? "Host=localhost;Database=inventory;Username=inventory;Password=inventory") { MaxPoolSize = MaxPoolSize };
        builder.UseSetting("ConnectionStrings:Inventory", connection.ConnectionString);
    }

    /// <summary>A SKU no other test uses, so tests can share one database.</summary>
    public static string NewSku() => "T-" + Guid.NewGuid().ToString("N")[..16].ToUpperInvariant();
}
