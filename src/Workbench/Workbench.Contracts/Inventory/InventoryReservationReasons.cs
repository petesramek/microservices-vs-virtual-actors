namespace Workbench.Contracts.Inventory;

/// <summary>
/// Defines stable reasons returned for inventory reservation outcomes.
/// </summary>
public static class InventoryReservationReasons {
    /// <summary>Identifies a reservation rejected for insufficient stock.</summary>
    public const string InsufficientInventory = "InsufficientInventory";
}
