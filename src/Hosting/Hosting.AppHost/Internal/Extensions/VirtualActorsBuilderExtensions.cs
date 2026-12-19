namespace Hosting.AppHost.Internal.Extensions;

using Aspire.Hosting.Dotnet;
using Hosting.AppHost.Internal.Constants;
using Hosting.AppHost.Internal.Models;

/// <summary>
/// Provides builder extensions for registering the Orleans virtual-actor
/// services.
/// </summary>
internal static class VirtualActorsBuilderExtensions
{
    /// <summary>
    /// Registers the Orleans-based ordering silo and API and wires their
    /// startup dependency.
    /// </summary>
    /// <param name="builder">
    /// The distributed application builder that receives the project
    /// resources.
    /// </param>
    /// <returns>The registered virtual-actor resources.</returns>
    public static VirtualActorServices AddVirtualActorServices(
        this IDistributedApplicationBuilder builder)
    {
        ArgumentNullException.ThrowIfNull(builder);

        IResourceBuilder<DotnetProjectResource> orderingSilo = builder
            .AddWorkbenchProject(ProjectCatalog.OrderingSilo);

        IResourceBuilder<DotnetProjectResource> orderingApi = builder
            .AddWorkbenchProject(ProjectCatalog.OrderingApi)
            .WaitFor(orderingSilo);

        return new VirtualActorServices(
            orderingApi,
            orderingSilo);
    }
}
