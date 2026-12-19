namespace Inventory.Api;

using Hosting.ServiceDefaults.Extensions;
using Hosting.ServiceDefaults.Persistence;
using Inventory.Api.Internal.Extensions;
using Inventory.Api.Internal.Infrastructure;
using Inventory.Api.Internal.Observability.Health;
using Inventory.Api.Internal.Observability.Logging;
using Microsoft.EntityFrameworkCore;

/// <summary>
/// Configures and runs the inventory microservice.
/// </summary>
internal sealed class Program
{
    /// <summary>
    /// Configures service defaults, persistence, health checks, middleware, and
    /// inventory endpoints, then runs the web application.
    /// </summary>
    /// <param name="args">
    /// Command-line arguments forwarded to the web application builder.
    /// </param>
    /// <returns>
    /// A task that represents the lifetime of the running web application.
    /// </returns>
    private static async Task Main(string[] args)
    {
        WebApplicationBuilder builder = WebApplication.CreateBuilder(args);

        builder.AddServiceDefaults();

        builder.Services.AddDbContext<InventoryDbContext>(options =>
        {
            string connectionString =
                builder.Configuration.GetConnectionString("Default")
                ?? "Data Source=inventory.db";

            options.UseSqlite(connectionString);
        });

        builder.Services
            .AddHealthChecks()
            .AddCheck<InventoryDatabaseHealthCheck>("inventory-database");

        WebApplication app = builder.Build();

        app.Use(async (context, next) =>
        {
            string? correlationId = context.Request
                .Headers["X-Correlation-ID"]
                .FirstOrDefault();

            if (string.IsNullOrWhiteSpace(correlationId))
            {
                await next().ConfigureAwait(false);
                return;
            }

            using IDisposable? scope = app.Logger.BeginScope(
                new Dictionary<string, object>(StringComparer.Ordinal)
                {
                    ["CorrelationId"] = correlationId,
                });

            app.Logger.HandlingRequestWithCorrelationId(correlationId);
            await next().ConfigureAwait(false);
        });

        await EnsureDatabaseAsync(app.Services).ConfigureAwait(false);

        app.MapInventoryEndpoints();
        // Map the shared health and aliveness endpoints.
        app.MapDefaultEndpoints();

        await app.RunAsync().ConfigureAwait(false);
    }

    /// <summary>
    /// Ensures that the inventory database has been created before the service
    /// starts accepting requests.
    /// </summary>
    /// <param name="services">
    /// The application service provider used to resolve the database context.
    /// </param>
    /// <returns>A task that represents the database initialization operation.</returns>
    private static async Task EnsureDatabaseAsync(IServiceProvider services)
    {
        AsyncServiceScope scope = services.CreateAsyncScope();

        await using (scope.ConfigureAwait(false))
        {
            InventoryDbContext db = scope.ServiceProvider
                .GetRequiredService<InventoryDbContext>();

            await db.Database.EnsureCreatedAsync().ConfigureAwait(false);
            await db.Database.OpenConnectionAsync().ConfigureAwait(false);

            try
            {
                var connection = db.Database.GetDbConnection();
                if (!await SqliteSchemaUtilities.HasColumnAsync(
                    connection,
                    "Items",
                    "RunId").ConfigureAwait(false))
                {
                    await SqliteSchemaUtilities.ExecuteAsync(
                        connection,
                        "CREATE TABLE Items_RunScoped (RunId TEXT NOT NULL, "
                            + "ProductId TEXT NOT NULL, AvailableQuantity INTEGER NOT NULL, "
                            + "CONSTRAINT PK_Items PRIMARY KEY (RunId, ProductId)); "
                            + "INSERT INTO Items_RunScoped (RunId, ProductId, AvailableQuantity) "
                            + "SELECT '00000000-0000-0000-0000-000000000000', ProductId, AvailableQuantity FROM Items; "
                            + "DROP TABLE Items; "
                            + "ALTER TABLE Items_RunScoped RENAME TO Items;")
                        .ConfigureAwait(false);
                }

                if (!await SqliteSchemaUtilities.HasColumnAsync(
                    connection,
                    "Reservations",
                    "RunId").ConfigureAwait(false))
                {
                    await SqliteSchemaUtilities.ExecuteAsync(
                        connection,
                        "ALTER TABLE Reservations ADD COLUMN RunId TEXT NOT NULL "
                            + "DEFAULT '00000000-0000-0000-0000-000000000000';")
                        .ConfigureAwait(false);
                }

                await SqliteSchemaUtilities.ExecuteAsync(
                    connection,
                    "CREATE INDEX IF NOT EXISTS IX_Reservations_RunId_OrderId "
                        + "ON Reservations (RunId, OrderId);")
                    .ConfigureAwait(false);
            }
            finally
            {
                await db.Database.CloseConnectionAsync().ConfigureAwait(false);
            }
        }
    }
}
