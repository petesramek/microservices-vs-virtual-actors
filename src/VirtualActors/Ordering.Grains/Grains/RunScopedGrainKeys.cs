namespace Ordering.Grains.Grains;

using System.Security.Cryptography;

/// <summary>
/// Creates grain keys which isolate scenario-run state by run identifier.
/// </summary>
public static class RunScopedGrainKeys
{
    /// <summary>
    /// Creates a composite inventory grain key for a product and scenario run.
    /// </summary>
    public static string InventoryItem(string productId, Guid runId)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(productId);
        return $"{runId:N}:{productId}";
    }

    /// <summary>
    /// Creates a composite payment-account grain key for a customer and run.
    /// </summary>
    public static string PaymentAccount(string customerId, Guid runId)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(customerId);
        return $"{runId:N}:{customerId}";
    }

    /// <summary>
    /// Creates a stable GUID grain key for an order within one scenario run.
    /// </summary>
    public static Guid Order(Guid orderId, Guid runId)
    {
        Span<byte> identity = stackalloc byte[32];
        runId.TryWriteBytes(identity[..16]);
        orderId.TryWriteBytes(identity[16..]);

        Span<byte> hash = stackalloc byte[32];
        SHA256.HashData(identity, hash);
        return new Guid(hash[..16]);
    }
}
