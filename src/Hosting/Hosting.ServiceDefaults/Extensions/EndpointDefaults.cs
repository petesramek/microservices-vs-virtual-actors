namespace Hosting.ServiceDefaults.Extensions;

/// <summary>
/// Contains shared HTTP endpoint names and health paths.
/// </summary>
public static class EndpointDefaults
{
    /// <summary>Identifies the HTTP endpoint.</summary>
    public const string HttpEndpointName = "http";

    /// <summary>Identifies the readiness health endpoint.</summary>
    public const string ReadinessPath = "/health";

    /// <summary>Identifies the liveness endpoint.</summary>
    public const string LivenessPath = "/alive";
}
