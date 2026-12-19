namespace Hosting.AppHost.Internal.Constants;

using Hosting.ServiceDefaults.Observability.Configuration;

/// <summary>
/// Contains environment-variable keys and configuration section names used to
/// configure child project resources.
/// </summary>
internal static class AppHostConfigurationKeys {
    /// <summary>Identifies the standard .NET logging configuration section.</summary>
    public const string LoggingSection = "Logging";

    /// <summary>
    /// Identifies the shared configuration sections propagated from AppHost to
    /// all child project resources.
    /// </summary>
    public static string[] SharedSections { get; } = [
        LoggingSection,
        ObservabilityOptions.SectionName,
    ];

    /// <summary>Identifies the inventory API base-URL setting.</summary>
    public const string InventoryBaseUrl = "Services__InventoryBaseUrl";

    /// <summary>Identifies the payments API base-URL setting.</summary>
    public const string PaymentsBaseUrl = "Services__PaymentsBaseUrl";

    /// <summary>Identifies the microservices gateway base-URL setting.</summary>
    public const string MicroservicesBaseUrl = "ServiceEndpoints__MicroservicesBaseUrl";

    /// <summary>Identifies the virtual-actors gateway base-URL setting.</summary>
    public const string VirtualActorsBaseUrl = "ServiceEndpoints__VirtualActorsBaseUrl";

    /// <summary>Identifies the Workbench gateway base-URL setting.</summary>
    public const string GatewayBaseUrl = "Gateway__BaseUrl";
}
