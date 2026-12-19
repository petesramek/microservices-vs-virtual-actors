namespace Payments.Api.Internal.Extensions;

using Hosting.ServiceDefaults.Extensions;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Routing;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;
using Payments.Api.Internal.Infrastructure;
using Payments.Api.Internal.Observability.Logging;
using Payments.Api.Models;
using Workbench.Contracts.Payments;

/// <summary>
/// Provides endpoint-registration methods for the Payments API.
/// </summary>
internal static class EndpointRouteBuilderExtensions
{
    /// <summary>
    /// Identifies the logger category used by payment authorization endpoints.
    /// </summary>
    private const string AuthorizationLoggerCategory = "Payments.Authorize";

    /// <summary>
    /// Maps the Payments API root and authorization endpoints.
    /// </summary>
    /// <param name="endpoints">
    /// The endpoint route builder that receives the payment routes.
    /// </param>
    /// <returns>
    /// <paramref name="endpoints"/> so additional endpoints can be mapped.
    /// </returns>
    /// <exception cref="ArgumentNullException">
    /// <paramref name="endpoints"/> is <see langword="null"/>.
    /// </exception>
    public static IEndpointRouteBuilder MapPaymentsEndpoints(
        this IEndpointRouteBuilder endpoints)
    {
        ArgumentNullException.ThrowIfNull(endpoints);

        endpoints.MapGet("/", GetServiceInformation);

        RouteGroupBuilder payments = endpoints.MapGroup("/api/payments");
        payments.MapPost("/authorize", AuthorizePaymentAsync)
            .WithName("Payments.AuthorizePayment")
            .LogFailure<AuthorizePaymentRequest>(
                AuthorizationLoggerCategory,
                static (logger, ex, req) => logger.PaymentAuthorizationFailed(
                    ex,
                    req.PaymentId,
                    req.OrderId,
                    req.CustomerId));

        return endpoints;
    }

    /// <summary>
    /// Returns identifying information for the Payments API.
    /// </summary>
    /// <returns>An HTTP 200 response containing the service name and phase.</returns>
    private static IResult GetServiceInformation()
    {
        return Results.Ok(new
        {
            Name = "Payments API",
            Phase = "Microservices",
        });
    }

    /// <summary>
    /// Authorizes a payment request and persists its idempotent outcome.
    /// </summary>
    /// <param name="request">The payment authorization request.</param>
    /// <param name="db">The payments database context.</param>
    /// <param name="loggerFactory">The factory used to create the endpoint logger.</param>
    /// <param name="cancellationToken">
    /// The token that cancels request processing and database operations.
    /// </param>
    /// <returns>
    /// An HTTP 200 response containing the authorization result, or HTTP 500
    /// when an unexpected failure occurs.
    /// </returns>
    /// <exception cref="OperationCanceledException">
    /// <paramref name="cancellationToken"/> is canceled while the request is
    /// being processed.
    /// </exception>
    private static async Task<IResult> AuthorizePaymentAsync(
        AuthorizePaymentRequest request,
        PaymentsDbContext db,
        ILoggerFactory loggerFactory,
        CancellationToken cancellationToken)
    {

        ILogger logger = loggerFactory.CreateLogger(AuthorizationLoggerCategory);

        logger.AuthorizingPayment(
            request.PaymentId,
            request.OrderId,
            request.CustomerId);

        PaymentAttempt? existing = await FindExistingAttemptAsync(
            db,
            request,
            cancellationToken)
            .ConfigureAwait(false);

        if (existing is not null)
        {
            return CreateAuthorizationResult(
                logger,
                existing.PaymentId,
                existing.OrderId,
                existing.Authorized,
                existing.Reason);
        }

        bool authorized = !request.SimulateFailure;

        string? reason = authorized ? null : PaymentAuthorizationReasons.PaymentFailed;

        PaymentAttempt attempt = CreatePaymentAttempt(request, authorized, reason);

        await SavePaymentAttemptAsync(db, attempt, cancellationToken)
            .ConfigureAwait(false);

        return CreateAuthorizationResult(
            logger,
            request.PaymentId,
            request.OrderId,
            authorized,
            reason);

        // Logs the authorization outcome and builds its HTTP response.
        static IResult CreateAuthorizationResult(
            ILogger endpointLogger,
            Guid paymentId,
            Guid orderId,
            bool isAuthorized,
            string? authorizationReason)
        {

            endpointLogger.PaymentAuthorizationCompleted(
                paymentId,
                orderId,
                isAuthorized);

            return Results.Ok(new AuthorizePaymentResponse(
                isAuthorized,
                authorizationReason));
        }

        // Finds the prior result for the run/customer/idempotency key tuple.
        static Task<PaymentAttempt?> FindExistingAttemptAsync(
            PaymentsDbContext database,
            AuthorizePaymentRequest authorizationRequest,
            CancellationToken token)
        {

            return database.PaymentAttempts
                .AsNoTracking()
                .SingleOrDefaultAsync(
                    paymentAttempt => paymentAttempt.RunId == authorizationRequest.RunId
                        && paymentAttempt.CustomerId == authorizationRequest.CustomerId
                        && paymentAttempt.IdempotencyKey == authorizationRequest.IdempotencyKey,
                    token);
        }

        // Maps the authorization outcome into a persistence record.
        static PaymentAttempt CreatePaymentAttempt(
            AuthorizePaymentRequest authorizationRequest,
            bool isAuthorized,
            string? authorizationReason)
        {

            return new PaymentAttempt
            {
                RunId = authorizationRequest.RunId,
                PaymentId = authorizationRequest.PaymentId,
                OrderId = authorizationRequest.OrderId,
                CustomerId = authorizationRequest.CustomerId,
                IdempotencyKey = authorizationRequest.IdempotencyKey,
                Authorized = isAuthorized,
                Reason = authorizationReason,
            };
        }

        // Persists the payment attempt so duplicate requests reuse its outcome.
        static async Task SavePaymentAttemptAsync(
            PaymentsDbContext database,
            PaymentAttempt paymentAttempt,
            CancellationToken token)
        {

            database.PaymentAttempts
                .Add(paymentAttempt);

            await database
                .SaveChangesAsync(token)
                .ConfigureAwait(false);
        }
    }
}
