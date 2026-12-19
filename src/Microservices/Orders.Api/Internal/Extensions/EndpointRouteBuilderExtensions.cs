namespace Orders.Api.Internal.Extensions;

using Hosting.ServiceDefaults.Extensions;
using Microsoft.EntityFrameworkCore;
using Orders.Api.Internal.Clients.Abstraction;
using Orders.Api.Internal.Infrastructure;
using Orders.Api.Logging;
using Orders.Api.Models;
using Workbench.Contracts.Inventory;
using Workbench.Contracts.Orders;
using Workbench.Contracts.Payments;
using Workbench.Contracts.Scenarios;

/// <summary>
/// Provides endpoint mappings for the Orders API.
/// </summary>
internal static class EndpointRouteBuilderExtensions
{
    /// <summary>
    /// Maps service information, scenario inventory initialization, inventory
    /// lookup, order placement, order retrieval, and shared health endpoints.
    /// </summary>
    /// <param name="endpoints">
    /// The endpoint route builder that receives the Orders API routes.
    /// </param>
    /// <returns>The supplied endpoint route builder.</returns>
    /// <exception cref="ArgumentNullException">
    /// <paramref name="endpoints"/> is <see langword="null"/>.
    /// </exception>
    internal static IEndpointRouteBuilder MapOrdersEndpoints(
        this IEndpointRouteBuilder endpoints)
    {
        ArgumentNullException.ThrowIfNull(endpoints);

        endpoints.MapGet("/", GetServiceInformation);

        endpoints.MapPost("/api/scenarios/initialize", InitializeScenarioAsync)
            .WithName("Orders.InitializeScenario")
            .LogFailure<InitializeInventoryRequest>(
                "Orders.InitializeScenario",
                static (logger, ex, req) => logger.InventoryResetFailed(ex, req.ProductId, req.Quantity));

        endpoints.MapGet("/api/inventory/{productId}", GetInventoryAsync)
            .WithName("Orders.GetInventory")
            .LogFailure<string>(
                "Orders.GetInventory",
                static (logger, ex, productId) => logger.InventoryRetrievalFailed(ex, productId));

        endpoints.MapPost("/api/orders", PlaceOrderAsync)
            .WithName("Orders.PlaceOrder")
            .LogFailure<RunScenarioRequest>(
                "Orders.PlaceOrder",
                static (logger, ex, req) => logger.OrderPlacementFailed(
                    ex,
                    req.OrderId,
                    req.ProductId,
                    req.Quantity));

        endpoints.MapGet("/api/orders/{orderId:guid}", GetOrderAsync)
            .WithName("Orders.GetOrder")
            .LogFailure<Guid>(
                "Orders.GetOrder",
                static (logger, ex, orderId) => logger.OrderRetrievalFailed(ex, orderId));

        return endpoints;
    }


    /// <summary>
    /// Returns identifying information for the ordering API.
    /// </summary>
    /// <returns>An HTTP 200 response containing the service name and phase.</returns>
    private static IResult GetServiceInformation()
    {
        return Results.Ok(new
        {
            Name = "Orders API",
            Phase = "Microservices",
        });
    }

    /// <summary>
    /// Initializes isolated inventory for a scenario run without deleting
    /// existing order or inventory state.
    /// </summary>
    /// <param name="request">The run and initial inventory values.</param>
    /// <param name="inventoryClient">The client that initializes inventory.</param>
    /// <param name="loggerFactory">The factory used to create the endpoint logger.</param>
    /// <param name="cancellationToken">The token used to cancel the operation.</param>
    /// <returns>The inventory initialized for the requested run.</returns>
    private static async Task<IResult> InitializeScenarioAsync(
        InitializeInventoryRequest request,
        IInventoryClient inventoryClient,
        ILoggerFactory loggerFactory,
        CancellationToken cancellationToken)
    {
        ILogger logger = loggerFactory.CreateLogger("Orders.InitializeScenario");
        logger.ResettingInventory(request.ProductId, request.Quantity);

        InventoryResponse inventory = await inventoryClient
            .InitializeAsync(request, cancellationToken)
            .ConfigureAwait(false);

        logger.InventoryReset(
            inventory.ProductId,
            inventory.AvailableQuantity);

        return Results.Ok(inventory);
    }

    /// <summary>
    /// Retrieves the current available inventory for a product.
    /// </summary>
    /// <param name="productId">The product identifier.</param>
    /// <param name="runId">The scenario run identifier.</param>
    /// <param name="inventoryClient">The Inventory API client.</param>
    /// <param name="loggerFactory">The factory used to create the endpoint logger.</param>
    /// <param name="cancellationToken">The token used to cancel the operation.</param>
    /// <returns>The current inventory response.</returns>
    private static async Task<IResult> GetInventoryAsync(
        string productId,
        Guid runId,
        IInventoryClient inventoryClient,
        ILoggerFactory loggerFactory,
        CancellationToken cancellationToken)
    {
        ILogger logger = loggerFactory.CreateLogger("Orders.GetInventory");

        InventoryResponse inventory = await inventoryClient
            .GetAsync(runId, productId, cancellationToken)
            .ConfigureAwait(false);

        logger.InventoryRetrieved(
            inventory.ProductId,
            inventory.AvailableQuantity);

        return Results.Ok(inventory);
    }

    /// <summary>
    /// Places an idempotent order by reserving inventory and authorizing payment.
    /// </summary>
    /// <param name="request">The order scenario request.</param>
    /// <param name="db">The orders database context.</param>
    /// <param name="inventoryClient">The Inventory API client.</param>
    /// <param name="paymentsClient">The Payments API client.</param>
    /// <param name="loggerFactory">The factory used to create the endpoint logger.</param>
    /// <param name="cancellationToken">The token used to cancel the operation.</param>
    /// <returns>The persisted order outcome.</returns>
    private static async Task<IResult> PlaceOrderAsync(
        RunScenarioRequest request,
        OrdersDbContext db,
        IInventoryClient inventoryClient,
        IPaymentsClient paymentsClient,
        ILoggerFactory loggerFactory,
        CancellationToken cancellationToken)
    {
        ILogger logger = loggerFactory.CreateLogger("Orders.PlaceOrder");

        logger.PlacingOrder(
            request.OrderId,
            request.CustomerId,
            request.ProductId,
            request.Quantity);

        OrderRecord? existing = await FindExistingOrderAsync(
                db,
                request,
                cancellationToken)
            .ConfigureAwait(false);

        if (existing is not null)
        {
            return LogExistingOrder(existing, logger);
        }

        Guid reservationId = Guid.NewGuid();
        OrderRecord order = CreateOrder(request, reservationId);
        await PersistNewOrderAsync(db, order, cancellationToken)
            .ConfigureAwait(false);

        ReserveInventoryResponse reservation = await ReserveInventoryAsync(
                inventoryClient,
                request,
                reservationId,
                cancellationToken)
            .ConfigureAwait(false);

        if (!reservation.Reserved)
        {
            return await RejectOrderAsync(
                    order,
                    reservation.Reason,
                    db,
                    logger,
                    cancellationToken)
                .ConfigureAwait(false);
        }

        order.Status = nameof(OrderStatus.InventoryReserved);

        await db.SaveChangesAsync(cancellationToken)
            .ConfigureAwait(false);

        AuthorizePaymentResponse payment = await AuthorizePaymentAsync(
                paymentsClient,
                request,
                cancellationToken)
            .ConfigureAwait(false);

        if (!payment.Authorized)
        {
            await inventoryClient.ReleaseAsync(
                    request.ProductId,
                    new ReleaseInventoryRequest(reservationId, request.RunId),
                    cancellationToken)
                .ConfigureAwait(false);

            return await RejectOrderAsync(
                    order,
                    payment.Reason,
                    db,
                    logger,
                    cancellationToken)
                .ConfigureAwait(false);
        }

        order.Status = nameof(OrderStatus.Completed);
        order.Reason = null;

        await db.SaveChangesAsync(cancellationToken)
            .ConfigureAwait(false);

        logger.OrderCompletedWithStatus(order.OrderId, order.Status);

        return Results.Ok(ToResponse(order));

        // Finds an order using the run/customer/idempotency key tuple.
        static Task<OrderRecord?> FindExistingOrderAsync(
            OrdersDbContext database,
            RunScenarioRequest orderRequest,
            CancellationToken token)
        {
            return database.Orders
                .AsNoTracking()
                .SingleOrDefaultAsync(
                    candidate => candidate.RunId == orderRequest.RunId
                        && candidate.CustomerId == orderRequest.CustomerId
                        && candidate.IdempotencyKey == orderRequest.IdempotencyKey,
                    token);
        }

        // Logs and returns the persisted result for an idempotent retry.
        static IResult LogExistingOrder(OrderRecord existingOrder, ILogger endpointLogger)
        {
            endpointLogger.OrderCompletedWithStatus(
                existingOrder.OrderId,
                existingOrder.Status);
            return Results.Ok(ToResponse(existingOrder));
        }

        // Persists the order before invoking downstream services.
        static async Task PersistNewOrderAsync(
            OrdersDbContext database,
            OrderRecord orderRecord,
            CancellationToken token)
        {
            database.Orders.Add(orderRecord);
            await database.SaveChangesAsync(token)
                .ConfigureAwait(false);
        }

        // Sends a reservation request scoped to the current scenario run.
        static Task<ReserveInventoryResponse> ReserveInventoryAsync(
            IInventoryClient client,
            RunScenarioRequest orderRequest,
            Guid reservationIdentifier,
            CancellationToken token)
        {
            return client.ReserveAsync(
                orderRequest.ProductId,
                new ReserveInventoryRequest(
                    reservationIdentifier,
                    orderRequest.OrderId,
                    orderRequest.Quantity,
                    orderRequest.RunId),
                token);
        }

        // Sends the payment authorization request for this order.
        static Task<AuthorizePaymentResponse> AuthorizePaymentAsync(
            IPaymentsClient client,
            RunScenarioRequest orderRequest,
            CancellationToken token)
        {
            return client.AuthorizeAsync(
                new AuthorizePaymentRequest(
                    Guid.NewGuid(),
                    orderRequest.OrderId,
                    orderRequest.CustomerId,
                    orderRequest.IdempotencyKey,
                    orderRequest.SimulatePaymentFailure,
                    orderRequest.RunId),
                token);
        }

        // Persists a rejected status and returns the resulting order response.
        static async Task<IResult> RejectOrderAsync(
            OrderRecord orderRecord,
            string? rejectionReason,
            OrdersDbContext database,
            ILogger endpointLogger,
            CancellationToken token)
        {

            orderRecord.Status = nameof(OrderStatus.Rejected);
            orderRecord.Reason = rejectionReason;

            await database.SaveChangesAsync(token)
                .ConfigureAwait(false);

            endpointLogger.OrderCompletedWithStatus(
                orderRecord.OrderId,
                orderRecord.Status);

            return Results.Ok(ToResponse(orderRecord));
        }
    }

    /// <summary>
    /// Retrieves a persisted order by its identifier.
    /// </summary>
    /// <param name="orderId">The order identifier.</param>
    /// <param name="db">The orders database context.</param>
    /// <param name="loggerFactory">The factory used to create the endpoint logger.</param>
    /// <param name="cancellationToken">The token used to cancel the operation.</param>
    /// <returns>The order response or an HTTP 404 result.</returns>
    private static async Task<IResult> GetOrderAsync(
        Guid orderId,
        OrdersDbContext db,
        ILoggerFactory loggerFactory,
        CancellationToken cancellationToken)
    {
        ILogger logger = loggerFactory.CreateLogger("Orders.GetOrder");

        OrderRecord? order = await db.Orders
            .AsNoTracking()
            .SingleOrDefaultAsync(
                order => order.OrderId == orderId,
                cancellationToken)
            .ConfigureAwait(false);

        if (order is null)
        {
            logger.OrderNotFound(orderId);
            return Results.NotFound();
        }

        logger.OrderRetrievedWithStatus(order.OrderId, order.Status);
        return Results.Ok(ToResponse(order));
    }

    /// <summary>
    /// Creates a persisted order record from a scenario request and reservation.
    /// </summary>
    /// <param name="request">The scenario request being persisted.</param>
    /// <param name="reservationId">The inventory reservation identifier.</param>
    /// <returns>A new order record in the created state.</returns>
    private static OrderRecord CreateOrder(
        RunScenarioRequest request,
        Guid reservationId)
    {
        return new OrderRecord
        {
            RunId = request.RunId,
            OrderId = request.OrderId,
            IdempotencyKey = request.IdempotencyKey,
            CustomerId = request.CustomerId,
            ProductId = request.ProductId,
            Quantity = request.Quantity,
            ReservationId = reservationId,
            Status = nameof(OrderStatus.Created),
        };
    }

    /// <summary>
    /// Converts a persisted order record to its public response contract.
    /// </summary>
    /// <param name="order">The persisted order record.</param>
    /// <returns>The public order response.</returns>
    /// <exception cref="ArgumentNullException">
    /// <paramref name="order"/> is <see langword="null"/>.
    /// </exception>
    /// <exception cref="ArgumentException">
    /// The persisted status is not a valid <see cref="OrderStatus"/> value.
    /// </exception>
    private static OrderResponse ToResponse(OrderRecord order)
    {
        ArgumentNullException.ThrowIfNull(order);

        return new OrderResponse(
            order.OrderId,
            Enum.Parse<OrderStatus>(order.Status),
            order.Reason);
    }
}
