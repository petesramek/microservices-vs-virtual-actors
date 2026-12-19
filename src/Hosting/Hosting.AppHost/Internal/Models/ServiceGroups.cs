namespace Hosting.AppHost.Internal.Models;

using Aspire.Hosting.Dotnet;

/// <summary>
/// Groups the project resources that implement order processing.
/// </summary>
/// <param name="OrdersApi">The order orchestration API.</param>
/// <param name="InventoryApi">The inventory API.</param>
/// <param name="PaymentsApi">The payments API.</param>
internal sealed record Microservices(
    IResourceBuilder<DotnetProjectResource> OrdersApi,
    IResourceBuilder<DotnetProjectResource> InventoryApi,
    IResourceBuilder<DotnetProjectResource> PaymentsApi);

/// <summary>
/// Groups the project resources that implement the virtual-actor workflow.
/// </summary>
/// <param name="OrderingApi">The API that communicates with Orleans.</param>
/// <param name="OrderingSilo">The Orleans silo.</param>
internal sealed record VirtualActorServices(
    IResourceBuilder<DotnetProjectResource> OrderingApi,
    IResourceBuilder<DotnetProjectResource> OrderingSilo);

/// <summary>
/// Groups the project resources that expose the Workbench experience.
/// </summary>
/// <param name="Ui">The Workbench user interface.</param>
/// <param name="Gateway">The Workbench gateway.</param>
internal sealed record WorkbenchServices(
    IResourceBuilder<DotnetProjectResource> Ui,
    IResourceBuilder<DotnetProjectResource> Gateway);
