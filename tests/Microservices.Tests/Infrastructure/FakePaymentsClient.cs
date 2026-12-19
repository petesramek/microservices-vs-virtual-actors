namespace Microservices.Tests.Infrastructure;

using Orders.Api.Internal.Clients.Abstraction;
using Workbench.Contracts.Payments;

/// <summary>
/// Fake payments client used by Orders API tests.
/// </summary>
public sealed class FakePaymentsClient : IPaymentsClient
{
    private readonly Lock _syncRoot = new();
    private readonly Dictionary<(Guid RunId, string CustomerId, string IdempotencyKey), AuthorizePaymentResponse> _responses = [];

    public Task<AuthorizePaymentResponse> AuthorizeAsync(AuthorizePaymentRequest request, CancellationToken cancellationToken)
    {
        lock (_syncRoot)
        {
            var key = (request.RunId, request.CustomerId, request.IdempotencyKey);
            if (_responses.TryGetValue(key, out AuthorizePaymentResponse? existing))
            {
                return Task.FromResult(existing);
            }

            AuthorizePaymentResponse response = request.SimulateFailure
                ? new AuthorizePaymentResponse(Authorized: false, $"PaymentFailed")
                : new AuthorizePaymentResponse(Authorized: true, Reason: null);

            _responses[key] = response;
            return Task.FromResult(response);
        }
    }
}
