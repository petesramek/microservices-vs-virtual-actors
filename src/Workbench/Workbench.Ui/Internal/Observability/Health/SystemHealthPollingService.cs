namespace Workbench.Ui.Internal.Observability.Health;

using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;

/// <summary>
/// Polls system health on the server and publishes meaningful changes.
/// </summary>
internal sealed class SystemHealthPollingService(
    IServiceScopeFactory scopeFactory,
    SystemHealthSnapshotStore snapshotStore,
    TimeProvider timeProvider,
    ILogger<SystemHealthPollingService> logger) : BackgroundService
{
    private static readonly TimeSpan PollInterval = TimeSpan.FromSeconds(10);

    protected override async Task ExecuteAsync(
        CancellationToken stoppingToken)
    {
        using PeriodicTimer timer = new(PollInterval, timeProvider);

        await PollAsync(stoppingToken).ConfigureAwait(false);

        while (await timer
            .WaitForNextTickAsync(stoppingToken)
            .ConfigureAwait(false))
        {
            await PollAsync(stoppingToken).ConfigureAwait(false);
        }
    }

    private async Task PollAsync(CancellationToken cancellationToken)
    {
        DateTimeOffset attemptedAtUtc = timeProvider.GetUtcNow();

        try
        {
            await using AsyncServiceScope scope =
                scopeFactory.CreateAsyncScope();
            SystemHealthService healthService = scope.ServiceProvider
                .GetRequiredService<SystemHealthService>();
            SystemHealthPollResult result = await healthService
                .GetSnapshotAsync(cancellationToken)
                .ConfigureAwait(false);

            snapshotStore.Publish(result, attemptedAtUtc);
        }
        catch (OperationCanceledException)
              when (cancellationToken.IsCancellationRequested)
        {
            throw;
        }
        catch (Exception exception)
        {
            logger.LogError(
                exception,
                "The server-side system health poll failed.");
            snapshotStore.PublishFailure(attemptedAtUtc);
        }
    }
}
