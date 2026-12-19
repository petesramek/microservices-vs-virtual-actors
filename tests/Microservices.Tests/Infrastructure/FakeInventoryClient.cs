namespace Microservices.Tests.Infrastructure;

using Orders.Api.Internal.Clients.Abstraction;
using Workbench.Contracts.Inventory;

/// <summary>
/// Thread-safe fake inventory client used by Orders API tests.
/// </summary>
public sealed class FakeInventoryClient : IInventoryClient
{
    private readonly Lock _syncRoot = new();
    private readonly Dictionary<(Guid RunId, string ProductId), int> _available = [];
    private readonly Dictionary<Guid, (Guid RunId, string ProductId, int Quantity)> _reservations = [];

    public Task<InventoryResponse> InitializeAsync(InitializeInventoryRequest request, CancellationToken cancellationToken)
    {
        lock (_syncRoot)
        {
            _available.TryAdd((request.RunId, request.ProductId), request.Quantity);
            return Task.FromResult(new InventoryResponse(
                request.ProductId,
                _available[(request.RunId, request.ProductId)]));
        }
    }

    public Task<InventoryResponse> GetAsync(Guid runId, string productId, CancellationToken cancellationToken)
    {
        lock (_syncRoot)
        {
            return Task.FromResult(new InventoryResponse(
                productId,
                _available.GetValueOrDefault((runId, productId))));
        }
    }

    public Task<ReserveInventoryResponse> ReserveAsync(string productId, ReserveInventoryRequest request, CancellationToken cancellationToken)
    {
        lock (_syncRoot)
        {
            if (_reservations.ContainsKey(request.ReservationId))
            {
                return Task.FromResult(new ReserveInventoryResponse(
                    Reserved: true,
                    Reason: null,
                    _available.GetValueOrDefault((request.RunId, productId))));
            }

            var key = (request.RunId, productId);
            var available = _available.GetValueOrDefault(key);
            if (available < request.Quantity)
            {
                return Task.FromResult(new ReserveInventoryResponse(Reserved: false, $"InsufficientInventory", available));
            }

            _available[key] = available - request.Quantity;
            _reservations[request.ReservationId] = (request.RunId, productId, request.Quantity);
            return Task.FromResult(new ReserveInventoryResponse(
                Reserved: true,
                Reason: null,
                _available[key]));
        }
    }

    public Task<InventoryResponse> ReleaseAsync(string productId, ReleaseInventoryRequest request, CancellationToken cancellationToken)
    {
        lock (_syncRoot)
        {
            if (_reservations.Remove(
                request.ReservationId,
                out (Guid RunId, string ProductId, int Quantity) reservation))
            {
                var key = (reservation.RunId, reservation.ProductId);
                _available[key] = _available.GetValueOrDefault(key) + reservation.Quantity;
            }

            return Task.FromResult(new InventoryResponse(
                productId,
                _available.GetValueOrDefault((request.RunId, productId))));
        }
    }
}
