namespace Hosting.AppHost.Internal.Extensions;

using Aspire.Hosting.Dotnet;
using Hosting.AppHost.Internal.Constants;
using Hosting.AppHost.Internal.Models;
using Hosting.ServiceDefaults.Extensions;

/// <summary>
/// Provides builder extensions for registering the order-processing
/// microservices.
/// </summary>
internal static class MicroservicesBuilderExtensions
{
    /// <summary>
    /// Registers the inventory, payments, and orders microservices and wires
    /// their service dependencies.
    /// </summary>
    /// <param name="builder">
    /// The distributed application builder that receives the project
    /// resources.
    /// </param>
    /// <returns>The registered microservice resources.</returns>
    public static Microservices AddMicroservices(
        this IDistributedApplicationBuilder builder)
    {
        ArgumentNullException.ThrowIfNull(builder);

        IResourceBuilder<DotnetProjectResource> inventoryApi = builder
            .AddWorkbenchProject(ProjectCatalog.InventoryApi);

        IResourceBuilder<DotnetProjectResource> paymentsApi = builder
            .AddWorkbenchProject(ProjectCatalog.PaymentsApi);

        IResourceBuilder<DotnetProjectResource> ordersApi = builder
            .AddWorkbenchProject(ProjectCatalog.OrdersApi)
            .WithEnvironment(
                AppHostConfigurationKeys.InventoryBaseUrl,
                inventoryApi.GetEndpoint(EndpointDefaults.HttpEndpointName))
            .WithEnvironment(
                AppHostConfigurationKeys.PaymentsBaseUrl,
                paymentsApi.GetEndpoint(EndpointDefaults.HttpEndpointName))
            .WaitFor(inventoryApi)
            .WaitFor(paymentsApi);

        return new Microservices(
            ordersApi,
            inventoryApi,
            paymentsApi);
    }
}
