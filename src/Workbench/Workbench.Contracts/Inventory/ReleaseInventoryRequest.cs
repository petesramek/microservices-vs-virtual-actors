namespace Workbench.Contracts.Inventory;

/// <summary>
/// Represents a request to release an inventory reservation.
/// </summary>
/// <param name="ReservationId">The reservation identifier.</param>
public sealed record ReleaseInventoryRequest(
    Guid ReservationId,
    Guid RunId = default);
