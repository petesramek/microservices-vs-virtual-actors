namespace Hosting.AppHost.Internal.Models;

/// <summary>
/// Describes a .NET project resource registered in the AppHost.
/// </summary>
/// <param name="Name">The Aspire resource name.</param>
/// <param name="Path">The relative path to the <c>.csproj</c> file.</param>
/// <param name="DisplayText">
/// The display label shown for the HTTP endpoint in the Aspire Dashboard.
/// </param>
/// <param name="DashboardPath">
/// Optional relative URL path appended to the HTTP endpoint link.
/// </param>
internal sealed record ProjectDefinition(
    string Name,
    string Path,
    string DisplayText,
    string? DashboardPath = null);
