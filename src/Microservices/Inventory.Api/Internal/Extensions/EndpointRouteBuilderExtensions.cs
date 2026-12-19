namespace Inventory.Api.Internal.Extensions;

using Hosting.ServiceDefaults.Extensions;
using Inventory.Api.Internal.Infrastructure;
using Inventory.Api.Internal.Observability.Logging;
using Inventory.Api.Models;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Storage;
using Workbench.Contracts.Inventory;

/// <summary>
/// Provides endpoint mappings for the inventory service.
/// </summary>
internal static class EndpointRouteBuilderExtensions {
    /// <summary>
    /// Maps the inventory service information, inventory operations, and shared
    /// health endpoints.
    /// </summary>
    /// <param name="endpoints">
    /// The endpoint route builder that receives the inventory routes.
    /// </param>
    /// <returns>The supplied endpoint route builder.</returns>
    /// <exception cref="ArgumentNullException">
    /// <paramref name="endpoints"/> is <see langword="null"/>.
    /// </exception>
    internal static IEndpointRouteBuilder MapInventoryEndpoints(
        this IEndpointRouteBuilder endpoints) {
        ArgumentNullException.ThrowIfNull(endpoints);

        endpoints.MapGet("/", () => Results.Ok(new {
            Name = "Inventory API",
            Phase = "Microservices",
        }));

        endpoints.MapPost("/api/inventory/initialize", InitializeInventoryAsync)
            .WithName("Inventory.InitializeInventory")
            .LogFailure<InitializeInventoryRequest>(
                "Inventory.Initialize",
                static (logger, ex, req) => logger.InventoryResetFailed(ex, req.ProductId, req.Quantity));

        endpoints.MapPost("/api/inventory/reset", ResetInventoryAsync)
            .WithName("Inventory.ResetInventory")
            .LogFailure<ResetInventoryRequest>(
                "Inventory.Reset",
                static (logger, ex, req) => logger.InventoryResetFailed(ex, req.ProductId, req.Quantity));

        endpoints.MapGet("/api/inventory/{productId}", GetInventoryAsync)
            .WithName("Inventory.GetInventory")
            .LogFailure<string>(
                "Inventory.Get",
                static (logger, ex, productId) => logger.InventoryRetrievalFailed(ex, productId));

        endpoints.MapPost("/api/inventory/{productId}/reserve", ReserveInventoryAsync)
            .WithName("Inventory.ReserveInventory")
            .LogFailure<string, ReserveInventoryRequest>(
                "Inventory.Reserve",
                static (logger, ex, productId, req) => logger.InventoryReservationFailed(
                    ex,
                    productId,
                    req.OrderId,
                    req.ReservationId,
                    req.Quantity));

        endpoints.MapPost("/api/inventory/{productId}/release", ReleaseInventoryAsync)
            .WithName("Inventory.ReleaseInventory")
            .LogFailure<string, ReleaseInventoryRequest>(
                "Inventory.Release",
                static (logger, ex, productId, req) => logger.InventoryReleaseFailed(
                    ex,
                    productId,
                    req.ReservationId));

        return endpoints;
    }

    /// <summary>
    /// Resets one product's available quantity and removes its reservations.
    /// </summary>
    /// <param name="request">The requested inventory reset.</param>
    /// <param name="db">The inventory database context.</param>
    /// <param name="loggerFactory">The factory used to create the endpoint logger.</param>
    /// <param name="cancellationToken">The token used to cancel the operation.</param>
    /// <returns>The resulting inventory response.</returns>
    private static async Task<IResult> ResetInventoryAsync(
        ResetInventoryRequest request,
        InventoryDbContext db,
        ILoggerFactory loggerFactory,
        CancellationToken cancellationToken) {

        ILogger logger = loggerFactory.CreateLogger("Inventory.Reset");
        logger.ResettingInventory(request.ProductId, request.Quantity);

        InventoryItem? item = await db.Items.SingleOrDefaultAsync(
            item => item.RunId == Guid.Empty
                && item.ProductId == request.ProductId,
            cancellationToken).ConfigureAwait(false);

        if (item is null) {
            item = new InventoryItem {
                RunId = Guid.Empty,
                ProductId = request.ProductId,
            };
            db.Items.Add(item);
        }

        item.AvailableQuantity = request.Quantity;

        List<InventoryReservation> reservations = await db.Reservations
            .Where(reservation => reservation.RunId == Guid.Empty
                && reservation.ProductId == request.ProductId)
            .ToListAsync(cancellationToken)
            .ConfigureAwait(false);

        db.Reservations.RemoveRange(reservations);
        await db.SaveChangesAsync(cancellationToken).ConfigureAwait(false);

        logger.InventoryReset(item.ProductId, item.AvailableQuantity);

        return Results.Ok(new InventoryResponse(
            item.ProductId,
            item.AvailableQuantity));
    }

    /// <summary>
    /// Creates a run-scoped inventory item only when it does not already exist.
    /// </summary>
    private static async Task<IResult> InitializeInventoryAsync(
        InitializeInventoryRequest request,
        InventoryDbContext db,
        ILoggerFactory loggerFactory,
        CancellationToken cancellationToken) {

        ILogger logger = loggerFactory.CreateLogger("Inventory.Initialize");
        logger.ResettingInventory(request.ProductId, request.Quantity);

        await db.Database.ExecuteSqlAsync(
            $"""
            INSERT INTO Items (RunId, ProductId, AvailableQuantity)
            VALUES ({request.RunId}, {request.ProductId}, {request.Quantity})
            ON CONFLICT (RunId, ProductId) DO NOTHING
            """,
            cancellationToken).ConfigureAwait(false);

        InventoryItem item = await db.Items
            .AsNoTracking()
            .SingleAsync(
                item => item.RunId == request.RunId
                    && item.ProductId == request.ProductId,
                cancellationToken)
            .ConfigureAwait(false);

        logger.InventoryReset(item.ProductId, item.AvailableQuantity);
        return Results.Ok(new InventoryResponse(
            item.ProductId,
            item.AvailableQuantity));
    }

    /// <summary>
    /// Gets the current available quantity for one product.
    /// </summary>
    /// <param name="productId">The product identifier.</param>
    /// <param name="db">The inventory database context.</param>
    /// <param name="loggerFactory">The factory used to create the endpoint logger.</param>
    /// <param name="cancellationToken">The token used to cancel the operation.</param>
    /// <returns>The current inventory response.</returns>
    private static async Task<IResult> GetInventoryAsync(
        string productId,
        Guid runId,
        InventoryDbContext db,
        ILoggerFactory loggerFactory,
        CancellationToken cancellationToken) {

        ILogger logger = loggerFactory.CreateLogger("Inventory.Get");

        InventoryItem? item = await db.Items
            .AsNoTracking()
            .SingleOrDefaultAsync(
                item => item.RunId == runId
                    && item.ProductId == productId,
                cancellationToken)
            .ConfigureAwait(false);

        InventoryResponse response = item is null
            ? new InventoryResponse(productId, 0)
            : new InventoryResponse(item.ProductId, item.AvailableQuantity);

        logger.InventoryRetrieved(response.ProductId, response.AvailableQuantity);
        return Results.Ok(response);
    }

    /// <summary>
    /// Attempts to reserve inventory for an order.
    /// </summary>
    private static async Task<IResult> ReserveInventoryAsync(
        string productId,
        ReserveInventoryRequest request,
        InventoryDbContext db,
        ILoggerFactory loggerFactory,
        CancellationToken cancellationToken) {

        ILogger logger = loggerFactory.CreateLogger("Inventory.Reserve");

        logger.ReservingInventory(
            productId,
            request.OrderId,
            request.ReservationId,
            request.Quantity);

        InventoryReservation? existingReservation = await db.Reservations
            .AsNoTracking()
            .SingleOrDefaultAsync(
                reservation => reservation.RunId == request.RunId
                    && reservation.ReservationId == request.ReservationId,
                cancellationToken)
            .ConfigureAwait(false);

        if (existingReservation is not null) {
            InventoryItem current = await db.Items
                .AsNoTracking()
                .SingleAsync(
                    item => item.RunId == request.RunId
                        && item.ProductId == productId,
                    cancellationToken)
                .ConfigureAwait(false);

            return LogReservedResponse(
                productId,
                request,
                current.AvailableQuantity,
                logger);
        }

        IDbContextTransaction transaction = await db.Database
            .BeginTransactionAsync(cancellationToken)
            .ConfigureAwait(false);

        await using (transaction.ConfigureAwait(false)) {
            InventoryItem? item = await db.Items
                .SingleOrDefaultAsync(
                    item => item.RunId == request.RunId
                        && item.ProductId == productId,
                    cancellationToken)
                .ConfigureAwait(false);

            if (item is null || item.AvailableQuantity < request.Quantity) {
                int availableQuantity = item?.AvailableQuantity ?? 0;

                logger.InventoryReservationCompleted(
                    productId,
                    request.OrderId,
                    request.ReservationId,
                    reserved: false,
                    availableQuantity);

                return Results.Ok(new ReserveInventoryResponse(
                    Reserved: false,
                    InventoryReservationReasons.InsufficientInventory,
                    availableQuantity));
            }

            item.AvailableQuantity -= request.Quantity;

            db.Reservations.Add(new InventoryReservation {
                RunId = request.RunId,
                ReservationId = request.ReservationId,
                OrderId = request.OrderId,
                ProductId = productId,
                Quantity = request.Quantity,
            });

            await db.SaveChangesAsync(cancellationToken).ConfigureAwait(false);
            await transaction.CommitAsync(cancellationToken).ConfigureAwait(false);

            return LogReservedResponse(
                productId,
                request,
                item.AvailableQuantity,
                logger);
        }
    }

    /// <summary>
    /// Releases an inventory reservation and restores its quantity.
    /// </summary>
    private static async Task<IResult> ReleaseInventoryAsync(
        string productId,
        ReleaseInventoryRequest request,
        InventoryDbContext db,
        ILoggerFactory loggerFactory,
        CancellationToken cancellationToken) {
        ILogger logger = loggerFactory.CreateLogger("Inventory.Release");
        logger.ReleasingInventory(productId, request.ReservationId);

        InventoryReservation? reservation = await db.Reservations
            .SingleOrDefaultAsync(
                reservation =>
                    reservation.RunId == request.RunId
                    && reservation.ReservationId == request.ReservationId
                    && reservation.ProductId == productId,
                cancellationToken)
            .ConfigureAwait(false);

        if (reservation is null) {
            InventoryItem? current = await db.Items
                .AsNoTracking()
                .SingleOrDefaultAsync(
                    item => item.RunId == request.RunId
                        && item.ProductId == productId,
                    cancellationToken)
                .ConfigureAwait(false);

            int availableQuantity = current?.AvailableQuantity ?? 0;
            return CreateReleasedResponse(
                productId,
                request.ReservationId,
                availableQuantity,
                logger);
        }

        InventoryItem item = await db.Items.SingleAsync(
            item => item.RunId == request.RunId
                && item.ProductId == productId,
            cancellationToken).ConfigureAwait(false);

        item.AvailableQuantity += reservation.Quantity;
        db.Reservations.Remove(reservation);
        await db.SaveChangesAsync(cancellationToken).ConfigureAwait(false);

        return CreateReleasedResponse(
            productId,
            request.ReservationId,
            item.AvailableQuantity,
            logger);
    }

    private static IResult LogReservedResponse(
        string productId,
        ReserveInventoryRequest request,
        int availableQuantity,
        ILogger logger) {
        logger.InventoryReservationCompleted(
            productId,
            request.OrderId,
            request.ReservationId,
            reserved: true,
            availableQuantity);

        return Results.Ok(new ReserveInventoryResponse(
            Reserved: true,
            Reason: null,
            availableQuantity));
    }

    private static IResult CreateReleasedResponse(
        string productId,
        Guid reservationId,
        int availableQuantity,
        ILogger logger) {
        logger.InventoryReleased(productId, reservationId, availableQuantity);
        return Results.Ok(new InventoryResponse(productId, availableQuantity));
    }
}
