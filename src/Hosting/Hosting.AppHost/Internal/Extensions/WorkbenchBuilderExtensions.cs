namespace Hosting.AppHost.Internal.Extensions;

using Aspire.Hosting.Dotnet;
using Hosting.AppHost.Internal.Constants;
using Hosting.AppHost.Internal.Models;
using Hosting.ServiceDefaults.Extensions;

/// <summary>
/// Provides builder extensions for registering the Workbench gateway and user
/// interface.
/// </summary>
internal static class WorkbenchBuilderExtensions
{
    /// <summary>
    /// Registers the Workbench gateway and UI and connects them to the
    /// downstream ordering APIs.
    /// </summary>
    /// <param name="builder">
    /// The distributed application builder that receives the project
    /// resources.
    /// </param>
    /// <param name="ordersApi">
    /// The microservices API exposed through the gateway.
    /// </param>
    /// <param name="orderingApi">
    /// The virtual-actors API exposed through the gateway.
    /// </param>
    /// <returns>The registered Workbench resources.</returns>
    public static WorkbenchServices AddWorkbenchServices(
        this IDistributedApplicationBuilder builder,
        IResourceBuilder<DotnetProjectResource> ordersApi,
        IResourceBuilder<DotnetProjectResource> orderingApi)
    {
        ArgumentNullException.ThrowIfNull(builder);
        ArgumentNullException.ThrowIfNull(ordersApi);
        ArgumentNullException.ThrowIfNull(orderingApi);

        IResourceBuilder<DotnetProjectResource> workbenchGateway = builder
            .AddWorkbenchProject(ProjectCatalog.WorkbenchGateway)
            .WithEnvironment(
                AppHostConfigurationKeys.MicroservicesBaseUrl,
                ordersApi.GetEndpoint(EndpointDefaults.HttpEndpointName))
            .WithEnvironment(
                AppHostConfigurationKeys.VirtualActorsBaseUrl,
                orderingApi.GetEndpoint(EndpointDefaults.HttpEndpointName));

        IResourceBuilder<DotnetProjectResource> workbenchUi = builder
            .AddWorkbenchProject(ProjectCatalog.WorkbenchUi)
            .WithEnvironment(
                AppHostConfigurationKeys.GatewayBaseUrl,
                workbenchGateway.GetEndpoint(EndpointDefaults.HttpEndpointName))
            .WaitFor(workbenchGateway);

        return new WorkbenchServices(
            workbenchUi,
            workbenchGateway);
    }
}
