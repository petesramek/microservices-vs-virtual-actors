namespace Hosting.ServiceDefaults.Extensions;

using Microsoft.AspNetCore.Http;
using System.Diagnostics;

/// <summary>
/// Provides consistent exception handling for HTTP endpoint operations.
/// </summary>
public static class EndpointExecution
{
    /// <summary>
    /// Executes an endpoint operation, recording cancellation and unexpected
    /// failure events while preserving the endpoint's failure logging.
    /// </summary>
    /// <param name="activity">The activity that observes the operation.</param>
    /// <param name="canceledEventName">The activity event for cancellation.</param>
    /// <param name="failedEventName">The activity event for an unexpected failure.</param>
    /// <param name="operation">The endpoint operation to execute.</param>
    /// <param name="logFailure">The endpoint-specific failure logger.</param>
    /// <returns>The operation result, or HTTP 500 for an unexpected failure.</returns>
    /// <exception cref="ArgumentNullException">
    /// <paramref name="operation"/> or <paramref name="logFailure"/> is
    /// <see langword="null"/>.
    /// </exception>
    /// <exception cref="OperationCanceledException">
    /// The operation was canceled.
    /// </exception>
    public static async Task<IResult> ExecuteAsync(
        Activity? activity,
        string canceledEventName,
        string failedEventName,
        Func<Task<IResult>> operation,
        Action<Exception> logFailure)
    {
        ArgumentNullException.ThrowIfNull(operation);
        ArgumentNullException.ThrowIfNull(logFailure);

        try
        {
            return await operation().ConfigureAwait(false);
        }
        catch (OperationCanceledException)
        {
            activity?.AddEvent(new ActivityEvent(canceledEventName));
            throw;
        }
        catch (Exception exception)
        {
            activity?.AddEvent(new ActivityEvent(failedEventName));
            logFailure(exception);

            return Results.Problem(
                statusCode: StatusCodes.Status500InternalServerError);
        }
    }
}
