namespace Workbench.Ui.Internal.Observability.Health;

/// <summary>
/// Describes a configured health probe that could not produce a usable result.
/// </summary>
/// <param name="NodeId">The affected topology node identifier.</param>
/// <param name="Endpoint">The kind of endpoint that could not be probed.</param>
/// <param name="Message">A safe, user-facing explanation of the probe failure.</param>
internal sealed record HealthProbeFailure(
    string NodeId,
    string Endpoint,
    string Message);
