namespace Workbench.Ui.Internal.Observability.Health;

using global::Observability.Topology.Snapshots;

/// <summary>
/// Represents the latest server-owned health snapshot and polling diagnostics.
/// </summary>
/// <param name="Snapshot">The latest evaluated snapshot, if one is available.</param>
/// <param name="LastAttemptUtc">When the most recent polling attempt began.</param>
/// <param name="LastSuccessfulPollUtc">When the most recent poll completed without probe failures.</param>
/// <param name="ProbeFailures">Endpoint-level failures from the latest completed poll.</param>
/// <param name="PollingError">A failure that prevented the snapshot poll from completing.</param>
internal sealed record SystemHealthState(
    TopologySnapshot? Snapshot,
    DateTimeOffset? LastAttemptUtc,
    DateTimeOffset? LastSuccessfulPollUtc,
    IReadOnlyList<HealthProbeFailure> ProbeFailures,
    string? PollingError);
