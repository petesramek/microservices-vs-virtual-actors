namespace Workbench.Ui.Internal.Observability.Health;

using global::Observability.Topology.Snapshots;

/// <summary>
/// Contains an evaluated snapshot and diagnostics from one server-side poll.
/// </summary>
/// <param name="Snapshot">The topology snapshot produced by the poll.</param>
/// <param name="ProbeFailures">The endpoint probes that did not produce usable observations.</param>
internal sealed record SystemHealthPollResult(
    TopologySnapshot Snapshot,
    IReadOnlyList<HealthProbeFailure> ProbeFailures);
