namespace Workbench.Ui.Internal.Observability.Health;

using global::Observability.Topology.Definitions;
using global::Observability.Topology.Snapshots;
using Workbench.Ui.Internal.Observability.Health.Builders;
using Workbench.Ui.Internal.Observability.Health.Probing;
using Workbench.Ui.Internal.Observability.Health.Probing.Results;
using Workbench.Ui.Internal.Observability.Topology;

/// <summary>
/// Collects service observations and builds the latest evaluated system health
/// snapshot.
/// </summary>
internal sealed class SystemHealthService(
    TopologyDefinitionProvider topologyDefinitionProvider,
    ServiceHealthProbe serviceHealthProbe,
    TopologySnapshotBuilder snapshotBuilder,
    TimeProvider timeProvider)
{
    /// <summary>
    /// Collects current service observations and creates a topology snapshot
    /// containing evaluated node, dependency, and group health.
    /// </summary>
    /// <param name="cancellationToken">
    /// The token used to cancel health collection.
    /// </param>
    /// <returns>
    /// A task whose result contains the latest snapshot and probe diagnostics.
    /// </returns>
    /// <exception cref="OperationCanceledException">
    /// <paramref name="cancellationToken"/> is canceled.
    /// </exception>
    public async Task<SystemHealthPollResult> GetSnapshotAsync(
        CancellationToken cancellationToken = default)
    {
        TopologyDefinition definition =
            topologyDefinitionProvider.Definition;
        DateTimeOffset generatedAtUtc = timeProvider.GetUtcNow();
        IReadOnlyDictionary<string, ServiceProbeResult> services =
            await serviceHealthProbe
                .ProbeServicesAsync(
                    definition.Nodes,
                    generatedAtUtc,
                    cancellationToken)
                .ConfigureAwait(false);

        TopologySnapshot snapshot = snapshotBuilder.Build(
            definition,
            services,
            generatedAtUtc);
        List<HealthProbeFailure> failures = [];

        foreach (ServiceProbeResult service in services.Values)
        {
            if (service.Availability.ProbeError is string availabilityError)
            {
                failures.Add(new HealthProbeFailure(
                    service.NodeId,
                    "liveness",
                    availabilityError));
            }

            if (service.Health.ProbeError is string healthError)
            {
                failures.Add(new HealthProbeFailure(
                    service.NodeId,
                    "health",
                    healthError));
            }
        }

        foreach (TopologyNodeDefinition node in definition.Nodes)
        {
            if (node.HealthSource is null
                || !services.TryGetValue(
                    node.HealthSource.ProviderNodeId,
                    out ServiceProbeResult? provider)
                || provider.Health.ProbeError is not null
                || provider.Health.Entries.ContainsKey(
                    node.HealthSource.EntryKey))
            {
                continue;
            }

            failures.Add(new HealthProbeFailure(
                node.Id,
                "health",
                $"Health entry '{node.HealthSource.EntryKey}' was not reported."));
        }

        return new SystemHealthPollResult(snapshot, failures);
    }
}
