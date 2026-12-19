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
    /// Resets the legacy inventory quantity for a product and removes its
    /// reservations.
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

        InventoryItem item = await GetOrCreateLegacyInventoryAsync(
            db,
            request.ProductId,
            cancellationToken).ConfigureAwait(false);
        item.AvailableQuantity = request.Quantity;
        await RemoveLegacyReservationsAsync(
            db,
            request.ProductId,
            cancellationToken).ConfigureAwait(false);
        await db.SaveChangesAsync(cancellationToken).ConfigureAwait(false);

        logger.InventoryReset(item.ProductId, item.AvailableQuantity);
        return Results.Ok(new InventoryResponse(
            item.ProductId,
            item.AvailableQuantity));

        // Finds the legacy product row or stages a default row for insertion.
        static async Task<InventoryItem> GetOrCreateLegacyInventoryAsync(
            InventoryDbContext database,
            string productId,
            CancellationToken token) {
            InventoryItem? existingItem = await database.Items
                .SingleOrDefaultAsync(
                    item => item.RunId == Guid.Empty
                        && item.ProductId == productId,
                    token).ConfigureAwait(false);

            if (existingItem is not null) {
                return existingItem;
            }

            var newItem = new InventoryItem {
                RunId = Guid.Empty,
                ProductId = productId,
            };
            database.Items.Add(newItem);
            return newItem;
        }

        // Removes reservations belonging only to the legacy inventory scope.
        static async Task RemoveLegacyReservationsAsync(
            InventoryDbContext database,
            string productId,
            CancellationToken token) {
            List<InventoryReservation> reservations = await database.Reservations
                .Where(reservation => reservation.RunId == Guid.Empty
                    && reservation.ProductId == productId)
                .ToListAsync(token)
                .ConfigureAwait(false);
            database.Reservations.RemoveRange(reservations);
        }
    }

    /// <summary>
    /// Creates a run-scoped inventory item only when it does not already exist.
    /// </summary>
    /// <param name="request">The run and initial inventory values.</param>
    /// <param name="db">The inventory database context.</param>
    /// <param name="loggerFactory">The factory used to create the endpoint logger.</param>
    /// <param name="cancellationToken">The token used to cancel the operation.</param>
    /// <returns>The inventory currently initialized for the run.</returns>
    private static async Task<IResult> InitializeInventoryAsync(
        InitializeInventoryRequest request,
        InventoryDbContext db,
        ILoggerFactory loggerFactory,
        CancellationToken cancellationToken) {
        ILogger logger = loggerFactory.CreateLogger("Inventory.Initialize");
        logger.ResettingInventory(request.ProductId, request.Quantity);

        InventoryItem item = await InitializeRunInventoryAsync(
            db,
            request,
            cancellationToken).ConfigureAwait(false);

        logger.InventoryReset(item.ProductId, item.AvailableQuantity);
        return Results.Ok(new InventoryResponse(
            item.ProductId,
            item.AvailableQuantity));

        // Inserts initial run inventory once, preserving state on retries.
        static async Task<InventoryItem> InitializeRunInventoryAsync(
            InventoryDbContext database,
            InitializeInventoryRequest initializeRequest,
            CancellationToken token) {
            await database.Database.ExecuteSqlAsync(
                $"""
                INSERT INTO Items (RunId, ProductId, AvailableQuantity)
                VALUES ({initializeRequest.RunId}, {initializeRequest.ProductId}, {initializeRequest.Quantity})
                ON CONFLICT (RunId, ProductId) DO NOTHING
                """,
                token).ConfigureAwait(false);

            return await database.Items
                .AsNoTracking()
                .SingleAsync(
                    item => item.RunId == initializeRequest.RunId
                        && item.ProductId == initializeRequest.ProductId,
                    token)
                .ConfigureAwait(false);
        }
    }

    /// <summary>
    /// Gets the current available quantity for one product in a scenario run.
    /// </summary>
    /// <param name="productId">The product identifier.</param>
    /// <param name="runId">The scenario run identifier.</param>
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
    /// Attempts to reserve inventory for an order, returning the existing result
    /// when the reservation identifier has already been processed.
    /// </summary>
    /// <param name="productId">The product identifier.</param>
    /// <param name="request">The run-scoped reservation request.</param>
    /// <param name="db">The inventory database context.</param>
    /// <param name="loggerFactory">The factory used to create the endpoint logger.</param>
    /// <param name="cancellationToken">The token used to cancel the operation.</param>
    /// <returns>The reservation outcome and current available inventory.</returns>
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

        InventoryReservation? existingReservation = await FindReservationAsync(
            db,
            request,
            cancellationToken).ConfigureAwait(false);
        if (existingReservation is not null) {
            int availableQuantity = await GetAvailableQuantityAsync(
                db,
                request.RunId,
                productId,
                cancellationToken).ConfigureAwait(false);
            return CreateReservedResponse(
                logger,
                productId,
                request,
                availableQuantity);
        }

        await using IDbContextTransaction transaction = await db.Database
            .BeginTransactionAsync(cancellationToken)
            .ConfigureAwait(false);

        InventoryItem? item = await FindInventoryItemAsync(
            db,
            request.RunId,
            productId,
            cancellationToken).ConfigureAwait(false);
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

        return CreateReservedResponse(
            logger,
            productId,
            request,
            item.AvailableQuantity);

        // Logs and returns a successful reservation response.
        static IResult CreateReservedResponse(
            ILogger endpointLogger,
            string requestedProductId,
            ReserveInventoryRequest reserveRequest,
            int availableQuantity) {
            endpointLogger.InventoryReservationCompleted(
                requestedProductId,
                reserveRequest.OrderId,
                reserveRequest.ReservationId,
                reserved: true,
                availableQuantity);
            return Results.Ok(new ReserveInventoryResponse(
                Reserved: true,
                Reason: null,
                availableQuantity));
        }

        // Looks up the run-scoped reservation to make retries idempotent.
        static Task<InventoryReservation?> FindReservationAsync(
            InventoryDbContext database,
            ReserveInventoryRequest reserveRequest,
            CancellationToken token) {
            return database.Reservations
                .AsNoTracking()
                .SingleOrDefaultAsync(
                    reservation => reservation.RunId == reserveRequest.RunId
                        && reservation.ReservationId == reserveRequest.ReservationId,
                    token);
        }

        // Reads the current quantity after an already-processed reservation.
        static async Task<int> GetAvailableQuantityAsync(
            InventoryDbContext database,
            Guid runId,
            string requestedProductId,
            CancellationToken token) {
            InventoryItem? current = await database.Items
                .AsNoTracking()
                .SingleOrDefaultAsync(
                    item => item.RunId == runId
                        && item.ProductId == requestedProductId,
                    token).ConfigureAwait(false);
            return current?.AvailableQuantity
                ?? throw new InvalidOperationException(
                    "Inventory item was not found for an existing reservation.");
        }

        // Loads the tracked row that will be updated inside the transaction.
        static Task<InventoryItem?> FindInventoryItemAsync(
            InventoryDbContext database,
            Guid runId,
            string requestedProductId,
            CancellationToken token) {
            return database.Items.SingleOrDefaultAsync(
                item => item.RunId == runId
                    && item.ProductId == requestedProductId,
                token);
        }

    }

    /// <summary>
    /// Releases a run-scoped inventory reservation and restores its quantity.
    /// Releasing an unknown reservation is idempotent and leaves inventory
    /// unchanged.
    /// </summary>
    /// <param name="productId">The product identifier.</param>
    /// <param name="request">The run-scoped reservation release request.</param>
    /// <param name="db">The inventory database context.</param>
    /// <param name="loggerFactory">The factory used to create the endpoint logger.</param>
    /// <param name="cancellationToken">The token used to cancel the operation.</param>
    /// <returns>The inventory available after the release attempt.</returns>
    private static async Task<IResult> ReleaseInventoryAsync(
        string productId,
        ReleaseInventoryRequest request,
        InventoryDbContext db,
        ILoggerFactory loggerFactory,
        CancellationToken cancellationToken) {
        ILogger logger = loggerFactory.CreateLogger("Inventory.Release");
        logger.ReleasingInventory(productId, request.ReservationId);

        InventoryReservation? reservation = await FindReservationAsync(
            db,
            productId,
            request,
            cancellationToken).ConfigureAwait(false);
        if (reservation is null) {
            int currentQuantity = await GetCurrentQuantityAsync(
                db,
                productId,
                request.RunId,
                cancellationToken).ConfigureAwait(false);
            return CreateReleasedResponse(
                logger,
                productId,
                request.ReservationId,
                currentQuantity);
        }

        InventoryItem item = await db.Items.SingleAsync(
            candidate => candidate.RunId == request.RunId
                && candidate.ProductId == productId,
            cancellationToken).ConfigureAwait(false);
        item.AvailableQuantity += reservation.Quantity;
        db.Reservations.Remove(reservation);
        await db.SaveChangesAsync(cancellationToken).ConfigureAwait(false);
        return CreateReleasedResponse(
            logger,
            productId,
            request.ReservationId,
            item.AvailableQuantity);

        // Logs and returns the available quantity after a release attempt.
        static IResult CreateReleasedResponse(
            ILogger endpointLogger,
            string requestedProductId,
            Guid reservationId,
            int availableQuantity) {
            endpointLogger.InventoryReleased(
                requestedProductId,
                reservationId,
                availableQuantity);
            return Results.Ok(new InventoryResponse(
                requestedProductId,
                availableQuantity));
        }

        // Matches the reservation by run, product, and reservation identifiers.
        static Task<InventoryReservation?> FindReservationAsync(
            InventoryDbContext database,
            string requestedProductId,
            ReleaseInventoryRequest releaseRequest,
            CancellationToken token) {
            return database.Reservations.SingleOrDefaultAsync(
                reservation => reservation.RunId == releaseRequest.RunId
                    && reservation.ReservationId == releaseRequest.ReservationId
                    && reservation.ProductId == requestedProductId,
                token);
        }

        // Reads the current quantity when a release has no matching reservation.
        static async Task<int> GetCurrentQuantityAsync(
            InventoryDbContext database,
            string requestedProductId,
            Guid runId,
            CancellationToken token) {
            InventoryItem? current = await database.Items
                .AsNoTracking()
                .SingleOrDefaultAsync(
                    item => item.RunId == runId
                        && item.ProductId == requestedProductId,
                    token).ConfigureAwait(false);
            return current?.AvailableQuantity ?? 0;
        }

    }

}
