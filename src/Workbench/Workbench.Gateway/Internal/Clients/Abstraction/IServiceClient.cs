namespace Workbench.Gateway.Internal.Clients.Abstraction;

using Workbench.Contracts.Inventory;
using Workbench.Contracts.Orders;
using Workbench.Contracts.Scenarios;

/// <summary>
/// Identifies the architecture implemented by a scenario service client.
/// </summary>
public enum ServiceArchitecture {
    Microservices,
    VirtualActors,
}

/// <summary>
/// Defines the service operations required to run workbench scenarios.
/// </summary>
public interface IServiceClient {
    /// <summary>
    /// Gets the service name used in scenario results.
    /// </summary>
    string Name { get; }

    /// <summary>
    /// Gets the architecture represented by this client.
    /// </summary>
    ServiceArchitecture Architecture { get; }

    /// <summary>
    /// Initializes isolated inventory for a scenario run without overwriting
    /// inventory that has already been initialized for that run.
    /// </summary>
    /// <param name="runId">The identifier of the scenario run.</param>
    /// <param name="productId">The product identifier.</param>
    /// <param name="quantity">The initial inventory quantity.</param>
    /// <param name="cancellationToken">The token used to cancel the operation.</param>
    Task InitializeInventoryAsync(
        Guid runId,
        string productId,
        int quantity,
        CancellationToken cancellationToken);

    /// <summary>
    /// Places an order.
    /// </summary>
    /// <param name="request">The order scenario request.</param>
    /// <param name="cancellationToken">The token used to cancel the operation.</param>
    /// <returns>The order result.</returns>
    Task<OrderResponse> PlaceOrderAsync(
        RunScenarioRequest request,
        CancellationToken cancellationToken);

    /// <summary>
    /// Gets the inventory for a product within one scenario run.
    /// </summary>
    /// <param name="runId">The identifier of the scenario run.</param>
    /// <param name="productId">The product identifier.</param>
    /// <param name="cancellationToken">The token used to cancel the operation.</param>
    /// <returns>The current run-scoped inventory.</returns>
    Task<InventoryResponse> GetInventoryAsync(
        Guid runId,
        string productId,
        CancellationToken cancellationToken);

    /// <summary>
    /// Creates service-specific timeline events for a completed scenario.
    /// </summary>
    /// <param name="request">The scenario request.</param>
    /// <param name="order">The order result.</param>
    /// <param name="inventory">The resulting inventory.</param>
    /// <returns>The scenario timeline events.</returns>
    IReadOnlyList<ScenarioEvent> CreateTimeline(
        RunScenarioRequest request,
        OrderResponse order,
        InventoryResponse inventory);
}
