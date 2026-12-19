namespace Orders.Api;

using Hosting.ServiceDefaults.Extensions;
using Hosting.ServiceDefaults.Persistence;
using Microsoft.EntityFrameworkCore;
using Orders.Api.Internal.Extensions;
using Orders.Api.Internal.Infrastructure;

/// <summary>
/// Configures and runs the Orders API.
/// </summary>
public class Program
{
    /// <summary>
    /// Configures services and the request pipeline, initializes persistence,
    /// maps endpoints, and runs the application.
    /// </summary>
    /// <param name="args">
    /// The command-line arguments passed to the web application builder.
    /// </param>
    /// <returns>
    /// A task that represents the lifetime of the running web application.
    /// </returns>
    private static async Task Main(string[] args)
    {
        WebApplicationBuilder builder = WebApplication.CreateBuilder(args);

        builder.AddServiceDefaults();
        builder.Services.AddOrdersApi(builder.Configuration);

        WebApplication app = builder.Build();

        app.UseCorrelationLogging();
        app.UseOrderIdempotencyGate();

        app.MapOrdersEndpoints();
        app.MapDefaultEndpoints();

        await EnsureDatabaseAsync(app.Services).ConfigureAwait(false);

        await app.RunAsync().ConfigureAwait(false);
    }

    /// <summary>
    /// Ensures that the orders database and its schema exist before requests are
    /// accepted.
    /// </summary>
    /// <param name="services">
    /// The application service provider used to resolve the orders database
    /// context.
    /// </param>
    /// <returns>
    /// A task that represents the asynchronous database initialization operation.
    /// </returns>
    /// <exception cref="ArgumentNullException">
    /// <paramref name="services"/> is <see langword="null"/>.
    /// </exception>
    private static async Task EnsureDatabaseAsync(IServiceProvider services)
    {
        ArgumentNullException.ThrowIfNull(services);

        AsyncServiceScope scope = services.CreateAsyncScope();

        await using (scope.ConfigureAwait(false))
        {
            OrdersDbContext db = scope.ServiceProvider
                .GetRequiredService<OrdersDbContext>();

            await db.Database.EnsureCreatedAsync().ConfigureAwait(false);
            await db.Database.OpenConnectionAsync().ConfigureAwait(false);

            try
            {
                var connection = db.Database.GetDbConnection();
                if (!await SqliteSchemaUtilities.HasColumnAsync(
                    connection,
                    "Orders",
                    "RunId").ConfigureAwait(false))
                {
                    await SqliteSchemaUtilities.ExecuteAsync(
                        connection,
                        "ALTER TABLE Orders ADD COLUMN RunId TEXT NOT NULL "
                            + "DEFAULT '00000000-0000-0000-0000-000000000000';")
                        .ConfigureAwait(false);
                }

                await SqliteSchemaUtilities.ExecuteAsync(
                    connection,
                    "DROP INDEX IF EXISTS IX_Orders_IdempotencyKey; "
                        + "CREATE UNIQUE INDEX IF NOT EXISTS IX_Orders_RunId_CustomerId_IdempotencyKey "
                        + "ON Orders (RunId, CustomerId, IdempotencyKey);")
                    .ConfigureAwait(false);
            }
            finally
            {
                await db.Database.CloseConnectionAsync().ConfigureAwait(false);
            }
        }
    }
}
