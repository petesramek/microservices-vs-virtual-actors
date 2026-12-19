namespace Workbench.Contracts.Inventory;

/// <summary>
/// Initializes inventory for an isolated scenario run without overwriting an
/// existing run's inventory state.
/// </summary>
/// <param name="RunId">The identifier of the scenario run.</param>
/// <param name="ProductId">The product identifier.</param>
/// <param name="Quantity">The initial available quantity.</param>
public sealed record InitializeInventoryRequest(
    Guid RunId,
    string ProductId,
    int Quantity);
