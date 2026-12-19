namespace Hosting.ServiceDefaults.Extensions;

using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Diagnostics;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Routing;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using System.Diagnostics;

/// <summary>
/// Provides fluent endpoint conventions for domain-specific failure logging
/// and OpenTelemetry activity event recording.
/// </summary>
public static class EndpointFailureLoggingExtensions
{
    /// <summary>
    /// Attaches an endpoint filter that records OpenTelemetry cancellation and
    /// failure activity events, invokes a strongly-typed failure logger, and
    /// rethrows so <see cref="IExceptionHandler"/> formats the HTTP 500
    /// response without duplicate logging.
    /// </summary>
    /// <typeparam name="TArg">
    /// The endpoint parameter type passed to <paramref name="logFailure"/>.
    /// </typeparam>
    /// <param name="builder">The route handler builder.</param>
    /// <param name="loggerCategory">
    /// The logger category used to resolve the endpoint logger.
    /// </param>
    /// <param name="logFailure">
    /// The domain-specific failure logging delegate.
    /// </param>
    /// <returns>The supplied route handler builder.</returns>
    public static RouteHandlerBuilder LogFailure<TArg>(
        this RouteHandlerBuilder builder,
        string loggerCategory,
        Action<ILogger, Exception, TArg> logFailure)
    {

        ArgumentNullException.ThrowIfNull(builder);
        ArgumentException.ThrowIfNullOrWhiteSpace(loggerCategory);
        ArgumentNullException.ThrowIfNull(logFailure);

        return builder.AddEndpointFilter(async (context, next) =>
        {
            string operationName = ResolveOperationName(context.HttpContext);

            try
            {
                return await next(context).ConfigureAwait(false);
            }
            catch (OperationCanceledException)
            {
                Activity.Current?.AddEvent(new ActivityEvent($"{operationName}.Canceled"));
                throw;
            }
            catch (Exception exception)
            {
                Activity.Current?.AddEvent(new ActivityEvent($"{operationName}.Failed"));

                TArg? arg = context.Arguments.OfType<TArg>().FirstOrDefault();

                if (arg is not null)
                {
                    ILogger logger = context.HttpContext.RequestServices
                        .GetRequiredService<ILoggerFactory>()
                        .CreateLogger(loggerCategory);

                    logFailure(logger, exception, arg);
                }

                throw;
            }
        });
    }

    /// <summary>
    /// Attaches an endpoint filter that records OpenTelemetry cancellation and
    /// failure activity events, invokes a strongly-typed two-parameter failure
    /// logger, and rethrows so <see cref="IExceptionHandler"/> formats the
    /// HTTP 500 response without duplicate logging.
    /// </summary>
    /// <typeparam name="TArg1">
    /// The first endpoint parameter type passed to <paramref name="logFailure"/>.
    /// </typeparam>
    /// <typeparam name="TArg2">
    /// The second endpoint parameter type passed to <paramref name="logFailure"/>.
    /// </typeparam>
    /// <param name="builder">The route handler builder.</param>
    /// <param name="loggerCategory">
    /// The logger category used to resolve the endpoint logger.
    /// </param>
    /// <param name="logFailure">
    /// The domain-specific failure logging delegate.
    /// </param>
    /// <returns>The supplied route handler builder.</returns>
    public static RouteHandlerBuilder LogFailure<TArg1, TArg2>(
        this RouteHandlerBuilder builder,
        string loggerCategory,
        Action<ILogger, Exception, TArg1, TArg2> logFailure)
    {

        ArgumentNullException.ThrowIfNull(builder);
        ArgumentException.ThrowIfNullOrWhiteSpace(loggerCategory);
        ArgumentNullException.ThrowIfNull(logFailure);

        return builder.AddEndpointFilter(async (context, next) =>
        {
            string operationName = ResolveOperationName(context.HttpContext);

            try
            {
                return await next(context).ConfigureAwait(false);
            }
            catch (OperationCanceledException)
            {
                Activity.Current?.AddEvent(new ActivityEvent($"{operationName}.Canceled"));
                throw;
            }
            catch (Exception exception)
            {
                Activity.Current?.AddEvent(new ActivityEvent($"{operationName}.Failed"));

                TArg1? arg1 = context.Arguments.OfType<TArg1>().FirstOrDefault();
                TArg2? arg2 = context.Arguments.OfType<TArg2>().FirstOrDefault();
                if (arg1 is not null && arg2 is not null)
                {
                    ILogger logger = context.HttpContext.RequestServices
                        .GetRequiredService<ILoggerFactory>()
                        .CreateLogger(loggerCategory);

                    logFailure(logger, exception, arg1, arg2);
                }

                throw;
            }
        });
    }

    private static string ResolveOperationName(HttpContext httpContext)
    {
        Endpoint? endpoint = httpContext.GetEndpoint();
        return endpoint?.Metadata.GetMetadata<IEndpointNameMetadata>()?.EndpointName
            ?? endpoint?.DisplayName
            ?? httpContext.Request.Path.Value
            ?? "UnknownEndpoint";
    }
}
