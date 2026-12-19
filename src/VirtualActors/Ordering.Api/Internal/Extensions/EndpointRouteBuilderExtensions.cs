namespace Ordering.Api.Internal.Extensions;

using Hosting.ServiceDefaults.Extensions;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Routing;
using Microsoft.Extensions.Logging;
using Ordering.Api.Internal.Observability.Logging;
using Ordering.Api.Logging;
using Ordering.Grains.Contracts;
using Ordering.Grains.Grains;
using Ordering.Grains.Grains.Abstraction;
using Orleans;
using Workbench.Contracts.Inventory;
using Workbench.Contracts.Orders;
using Workbench.Contracts.Scenarios;

/// <summary>
/// Provides endpoint-registration methods for the ordering API.
/// </summary>
internal static class EndpointRouteBuilderExtensions {
    /// <summary>
    /// Maps the ordering API root, inventory, and order endpoints.
    /// </summary>
    /// <param name="endpoints">
    /// The endpoint route builder that receives the ordering routes.
    /// </param>
    /// <returns>
    /// <paramref name="endpoints"/> so additional endpoints can be mapped.
    /// </returns>
    /// <exception cref="ArgumentNullException">
    /// <paramref name="endpoints"/> is <see langword="null"/>.
    /// </exception>
    public static IEndpointRouteBuilder MapOrderingEndpoints(
        this IEndpointRouteBuilder endpoints) {
        ArgumentNullException.ThrowIfNull(endpoints);

        endpoints.MapGet("/", GetServiceInformation);

        RouteGroupBuilder api = endpoints.MapGroup("/api");

        api.MapPost("/scenarios/initialize", InitializeInventoryAsync)
            .WithName("Ordering.InitializeInventory")
            .LogFailure<InitializeInventoryRequest>(
                "Ordering.InitializeInventory",
                static (logger, ex, req) => logger.InventoryResetFailed(ex, req.ProductId, req.Quantity));

        api.MapPost("/scenarios/reset", ResetInventoryAsync)
            .WithName("Ordering.ResetInventory")
            .LogFailure<ResetInventoryRequest>(
                "Ordering.ResetInventory",
                static (logger, ex, req) => logger.InventoryResetFailed(ex, req.ProductId, req.Quantity));

        api.MapGet("/inventory/{productId}", GetInventoryAsync)
            .WithName("Ordering.GetInventory")
            .LogFailure<string>(
                "Ordering.GetInventory",
                static (logger, ex, productId) => logger.InventoryRetrievalFailed(ex, productId));

        api.MapPost("/orders", PlaceOrderAsync)
            .WithName("Ordering.PlaceOrder")
            .LogFailure<RunScenarioRequest>(
                "Ordering.PlaceOrder",
                static (logger, ex, req) => logger.OrderPlacementFailed(
                    ex,
                    req.OrderId,
                    req.ProductId,
                    req.Quantity));

        api.MapGet("/orders/{runId:guid}/{orderId:guid}", GetRunOrderAsync)
            .WithName("Ordering.GetRunOrder")
            .LogFailure<Guid, Guid>(
                "Ordering.GetOrder",
                static (logger, ex, _, orderId) => logger.OrderRetrievalFailed(ex, orderId));

        api.MapGet("/orders/{orderId:guid}", GetOrderAsync)
            .WithName("Ordering.GetOrder")
            .LogFailure<Guid>(
                "Ordering.GetOrder",
                static (logger, ex, orderId) => logger.OrderRetrievalFailed(ex, orderId));

        return endpoints;
    }

    /// <summary>
    /// Returns identifying information for the ordering API.
    /// </summary>
    /// <returns>An HTTP 200 response containing the service name and phase.</returns>
    private static IResult GetServiceInformation() {
        return Results.Ok(new {
            Name = "Ordering API",
            Phase = "Virtual Actors",
        });
    }

    /// <summary>
    /// Initializes a run-scoped inventory grain without resetting existing state.
    /// </summary>
    /// <param name="request">The run and initial inventory values.</param>
    /// <param name="client">The Orleans cluster client.</param>
    /// <param name="loggerFactory">The factory used to create the endpoint logger.</param>
    /// <returns>The inventory initialized for the requested run.</returns>
    private static async Task<IResult> InitializeInventoryAsync(
        InitializeInventoryRequest request,
        IClusterClient client,
        ILoggerFactory loggerFactory) {
        ILogger logger = loggerFactory.CreateLogger("Ordering.InitializeInventory");
        IInventoryItemGrain inventory = client.GetGrain<IInventoryItemGrain>(
            RunScopedGrainKeys.InventoryItem(request.ProductId, request.RunId));

        logger.ResettingInventory(request.ProductId, request.Quantity);

        InventorySnapshot snapshot = await inventory
            .InitializeForRunAsync(request.ProductId, request.Quantity)
            .ConfigureAwait(false);

        logger.InventoryReset(snapshot.ProductId, snapshot.AvailableQuantity);
        return Results.Ok(new InventoryResponse(
            snapshot.ProductId,
            snapshot.AvailableQuantity));
    }

    /// <summary>
    /// Resets inventory for a product through its inventory grain.
    /// </summary>
    /// <param name="request">The inventory-reset request.</param>
    /// <param name="client">The Orleans cluster client.</param>
    /// <param name="loggerFactory">The logger factory.</param>
    /// <returns>An HTTP result describing the reset outcome.</returns>
    private static async Task<IResult> ResetInventoryAsync(
        ResetInventoryRequest request,
        IClusterClient client,
        ILoggerFactory loggerFactory) {
        ILogger logger = loggerFactory.CreateLogger("Ordering.ResetInventory");
        IInventoryItemGrain inventory = client.GetGrain<IInventoryItemGrain>(request.ProductId);

        logger.ResettingInventory(request.ProductId, request.Quantity);

        InventorySnapshot snapshot = await inventory
            .ResetAsync(request.Quantity)
            .ConfigureAwait(false);

        logger.InventoryReset(snapshot.ProductId, snapshot.AvailableQuantity);

        return Results.Ok(new InventoryResponse(
            snapshot.ProductId,
            snapshot.AvailableQuantity));
    }

    /// <summary>
    /// Retrieves the current inventory snapshot for a product in a scenario run.
    /// </summary>
    /// <param name="productId">The product identifier.</param>
    /// <param name="runId">The scenario run identifier.</param>
    /// <param name="client">The Orleans cluster client.</param>
    /// <param name="loggerFactory">The logger factory.</param>
    /// <returns>An HTTP result containing the inventory snapshot.</returns>
    private static async Task<IResult> GetInventoryAsync(
        string productId,
        Guid runId,
        IClusterClient client,
        ILoggerFactory loggerFactory) {
        ILogger logger = loggerFactory.CreateLogger("Ordering.GetInventory");
        IInventoryItemGrain inventory = client.GetGrain<IInventoryItemGrain>(
            RunScopedGrainKeys.InventoryItem(productId, runId));

        InventorySnapshot snapshot = await inventory
            .GetAsync()
            .ConfigureAwait(false);

        logger.InventoryRetrieved(snapshot.ProductId, snapshot.AvailableQuantity);

        return Results.Ok(new InventoryResponse(
            snapshot.ProductId,
            snapshot.AvailableQuantity));
    }

    /// <summary>
    /// Places an order through its run-scoped order grain.
    /// </summary>
    /// <param name="request">The order scenario request.</param>
    /// <param name="client">The Orleans cluster client.</param>
    /// <param name="loggerFactory">The factory used to create the endpoint logger.</param>
    /// <returns>The completed or rejected order response.</returns>
    private static async Task<IResult> PlaceOrderAsync(
        RunScenarioRequest request,
        IClusterClient client,
        ILoggerFactory loggerFactory) {
        ILogger logger = loggerFactory.CreateLogger("Ordering.PlaceOrder");
        logger.PlacingOrder(
            request.OrderId,
            request.CustomerId,
            request.ProductId,
            request.Quantity);

        GrainOrderResult result = await PlaceRunOrderAsync(
            GetRunOrderGrain(client, request),
            request)
            .ConfigureAwait(false);

        logger.OrderCompletedWithStatus(result.OrderId, result.Status);
        return Results.Ok(ToResponse(result));

        // Gets the order grain keyed by both order and scenario run.
        static IOrderGrain GetRunOrderGrain(
            IClusterClient clusterClient,
            RunScenarioRequest scenarioRequest) {
            return clusterClient.GetGrain<IOrderGrain>(
                RunScopedGrainKeys.Order(
                    scenarioRequest.OrderId,
                    scenarioRequest.RunId));
        }

        // Passes the scenario request values to the run-scoped order grain.
        static Task<GrainOrderResult> PlaceRunOrderAsync(
            IOrderGrain orderGrain,
            RunScenarioRequest scenarioRequest) {
            return orderGrain.PlaceForRunAsync(
                scenarioRequest.RunId,
                scenarioRequest.OrderId,
                scenarioRequest.IdempotencyKey,
                scenarioRequest.CustomerId,
                scenarioRequest.ProductId,
                scenarioRequest.Quantity,
                scenarioRequest.SimulatePaymentFailure);
        }
    }

    /// <summary>
    /// Retrieves the current result for an order within its scenario run.
    /// </summary>
    /// <param name="runId">The scenario run identifier.</param>
    /// <param name="orderId">The order identifier.</param>
    /// <param name="client">The Orleans cluster client.</param>
    /// <param name="loggerFactory">The factory used to create the endpoint logger.</param>
    /// <returns>The order response or an HTTP 404 result.</returns>
    private static Task<IResult> GetRunOrderAsync(
        Guid runId,
        Guid orderId,
        IClusterClient client,
        ILoggerFactory loggerFactory) {
        return GetOrderCoreAsync(
            orderId,
            client.GetGrain<IOrderGrain>(RunScopedGrainKeys.Order(orderId, runId)),
            loggerFactory);
    }

    /// <summary>
    /// Retrieves the current result for an order.
    /// </summary>
    /// <param name="orderId">The order identifier.</param>
    /// <param name="client">The Orleans cluster client.</param>
    /// <param name="loggerFactory">The logger factory.</param>
    /// <returns>
    /// An HTTP 200 response when the order exists, HTTP 404 when no result is
    /// available, or HTTP 500 when retrieval fails.
    /// </returns>
    private static async Task<IResult> GetOrderAsync(
        Guid orderId,
        IClusterClient client,
        ILoggerFactory loggerFactory) {
        IOrderGrain order = client.GetGrain<IOrderGrain>(orderId);
        return await GetOrderCoreAsync(orderId, order, loggerFactory)
            .ConfigureAwait(false);
    }

    /// <summary>
    /// Gets the result from an order grain and maps it to an HTTP response.
    /// </summary>
    /// <param name="orderId">The externally visible order identifier.</param>
    /// <param name="order">The grain containing the order result.</param>
    /// <param name="loggerFactory">The factory used to create the endpoint logger.</param>
    /// <returns>The order response or an HTTP 404 result.</returns>
    private static async Task<IResult> GetOrderCoreAsync(
        Guid orderId,
        IOrderGrain order,
        ILoggerFactory loggerFactory) {
        ILogger logger = loggerFactory.CreateLogger("Ordering.GetOrder");

        GrainOrderResult? result = await order
            .GetAsync()
            .ConfigureAwait(false);

        if (result is null) {
            logger.OrderNotFound(orderId);
            return Results.NotFound();
        }

        logger.OrderRetrievedWithStatus(result.OrderId, result.Status);

        return Results.Ok(ToResponse(result));
    }

    /// <summary>
    /// Converts a grain order result to the public workbench response contract.
    /// </summary>
    /// <param name="result">The grain order result to convert.</param>
    /// <returns>The corresponding order response.</returns>
    private static OrderResponse ToResponse(GrainOrderResult result) {
        return new OrderResponse(
            result.OrderId,
            Enum.Parse<OrderStatus>(result.Status),
            result.Reason);
    }
}
