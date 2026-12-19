namespace Workbench.Ui.Internal.Observability.Health;

/// <summary>
/// Holds the latest health state shared by the server poller and UI circuits.
/// </summary>
internal sealed class SystemHealthSnapshotStore
{
    private readonly object _gate = new();
    private SystemHealthState _current = new(
        Snapshot: null,
        LastAttemptUtc: null,
        LastSuccessfulPollUtc: null,
        ProbeFailures: Array.Empty<HealthProbeFailure>(),
        PollingError: null);

    /// <summary>
    /// Notifies subscribers after each health poll publishes its latest state.
    /// </summary>
    public event Action? StateChanged;

    /// <summary>
    /// Gets the latest published state.
    /// </summary>
    public SystemHealthState Current
    {
        get
        {
            lock (_gate)
            {
                return _current;
            }
        }
    }

    /// <summary>
    /// Publishes a completed health poll.
    /// </summary>
    /// <param name="result">The snapshot and diagnostics from the poll.</param>
    /// <param name="attemptedAtUtc">When the poll began.</param>
    public void Publish(
        SystemHealthPollResult result,
        DateTimeOffset attemptedAtUtc)
    {
        ArgumentNullException.ThrowIfNull(result);

        lock (_gate)
        {
            SystemHealthState previous = _current;
            IReadOnlyList<HealthProbeFailure> failures =
                result.ProbeFailures.ToArray();
            DateTimeOffset? lastSuccessfulPoll = failures.Count == 0
                ? attemptedAtUtc
                : previous.LastSuccessfulPollUtc;

            _current = new SystemHealthState(
                result.Snapshot,
                attemptedAtUtc,
                lastSuccessfulPoll,
                failures,
                PollingError: null);
        }

        StateChanged?.Invoke();
    }

    /// <summary>
    /// Publishes a poll-level failure while retaining the last available snapshot.
    /// </summary>
    /// <param name="attemptedAtUtc">When the poll began.</param>
    public void PublishFailure(DateTimeOffset attemptedAtUtc)
    {
        lock (_gate)
        {
            SystemHealthState previous = _current;
            _current = previous with
            {
                LastAttemptUtc = attemptedAtUtc,
                ProbeFailures = Array.Empty<HealthProbeFailure>(),
                PollingError = "The server could not collect the latest system health snapshot.",
            };
        }

        StateChanged?.Invoke();
    }
}
