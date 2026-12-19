namespace Hosting.AppHost.Internal.Extensions;

using Hosting.AppHost.Internal.Constants;
using Hosting.AppHost.Internal.Models;
using Hosting.AppHost.Internal.Observability.Topology;

/// <summary>
/// Provides builder extensions for publishing the Workbench observability
/// topology.
/// </summary>
internal static class TopologyBuilderExtensions
{
    /// <summary>
    /// Publishes service nodes, storage nodes, dependency edges, and visual
    /// groups for Workbench observability.
    /// </summary>
    /// <param name="builder">The distributed application builder.</param>
    /// <param name="workbench">The registered Workbench resources.</param>
    /// <param name="microservices">
    /// The registered order-processing microservices.
    /// </param>
    /// <param name="virtualActors">
    /// The registered virtual-actor resources.
    /// </param>
    /// <returns>The supplied distributed application builder.</returns>
    public static IDistributedApplicationBuilder AddWorkbenchTopology(
        this IDistributedApplicationBuilder builder,
        WorkbenchServices workbench,
        Microservices microservices,
        VirtualActorServices virtualActors)
    {
        ArgumentNullException.ThrowIfNull(builder);
        ArgumentNullException.ThrowIfNull(workbench);
        ArgumentNullException.ThrowIfNull(microservices);
        ArgumentNullException.ThrowIfNull(virtualActors);

        builder.AddTopology(
            workbench.Ui.Resource,
            topology =>
            {
                AddTopologyNodes(topology, workbench, microservices, virtualActors);
                AddTopologyDependencies(topology, workbench, microservices, virtualActors);
                AddTopologyGroups(topology, workbench, microservices, virtualActors);
            });

        return builder;
    }

    private static void AddTopologyNodes(
        TopologyBuilder topology,
        WorkbenchServices workbench,
        Microservices microservices,
        VirtualActorServices virtualActors)
    {
        topology
            .AddService(workbench.Ui.Resource, TopologyIds.ServiceLabels.WorkbenchUi)
            .AddService(workbench.Gateway.Resource, TopologyIds.ServiceLabels.WorkbenchGateway)
            .AddService(microservices.OrdersApi.Resource, TopologyIds.ServiceLabels.OrdersApi)
            .AddService(microservices.InventoryApi.Resource, TopologyIds.ServiceLabels.InventoryApi)
            .AddService(microservices.PaymentsApi.Resource, TopologyIds.ServiceLabels.PaymentsApi)
            .AddService(virtualActors.OrderingApi.Resource, TopologyIds.ServiceLabels.OrderingApi)
            .AddService(virtualActors.OrderingSilo.Resource, TopologyIds.ServiceLabels.OrderingSilo)
            .AddStorage(
                TopologyIds.Storage.OrdersDatabaseId,
                TopologyIds.Storage.OrdersDatabaseLabel,
                microservices.OrdersApi.Resource,
                TopologyIds.Storage.OrdersDatabaseId)
            .AddStorage(
                TopologyIds.Storage.InventoryDatabaseId,
                TopologyIds.Storage.InventoryDatabaseLabel,
                microservices.InventoryApi.Resource,
                TopologyIds.Storage.InventoryDatabaseId)
            .AddStorage(
                TopologyIds.Storage.PaymentsDatabaseId,
                TopologyIds.Storage.PaymentsDatabaseLabel,
                microservices.PaymentsApi.Resource,
                TopologyIds.Storage.PaymentsDatabaseId)
            .AddStorage(
                TopologyIds.Storage.OrderingDatabaseId,
                TopologyIds.Storage.OrderingDatabaseLabel,
                virtualActors.OrderingSilo.Resource,
                TopologyIds.Storage.OrderingDatabaseId);
    }

    private static void AddTopologyDependencies(
        TopologyBuilder topology,
        WorkbenchServices workbench,
        Microservices microservices,
        VirtualActorServices virtualActors)
    {
        topology
            .AddDependency(workbench.Ui.Resource, workbench.Gateway.Resource)
            .AddDependency(workbench.Gateway.Resource, microservices.OrdersApi.Resource)
            .AddDependency(workbench.Gateway.Resource, virtualActors.OrderingApi.Resource)
            .AddDependency(microservices.OrdersApi.Resource, microservices.InventoryApi.Resource)
            .AddDependency(microservices.OrdersApi.Resource, microservices.PaymentsApi.Resource)
            .AddDependency(virtualActors.OrderingApi.Resource, virtualActors.OrderingSilo.Resource)
            .AddDependency(
                microservices.OrdersApi.Resource,
                TopologyIds.Storage.OrdersDatabaseId,
                TopologyIds.Storage.OrdersDatabaseId)
            .AddDependency(
                microservices.InventoryApi.Resource,
                TopologyIds.Storage.InventoryDatabaseId,
                TopologyIds.Storage.InventoryDatabaseId)
            .AddDependency(
                microservices.PaymentsApi.Resource,
                TopologyIds.Storage.PaymentsDatabaseId,
                TopologyIds.Storage.PaymentsDatabaseId)
            .AddDependency(
                virtualActors.OrderingSilo.Resource,
                TopologyIds.Storage.OrderingDatabaseId,
                TopologyIds.Storage.OrderingDatabaseId);
    }

    private static void AddTopologyGroups(
        TopologyBuilder topology,
        WorkbenchServices workbench,
        Microservices microservices,
        VirtualActorServices virtualActors)
    {
        topology
            .AddGroup(
                TopologyIds.Groups.WorkbenchId,
                TopologyIds.Groups.WorkbenchLabel,
                workbench.Ui.Resource,
                workbench.Gateway.Resource)
            .AddGroup(
                TopologyIds.Groups.MicroservicesId,
                TopologyIds.Groups.MicroservicesLabel,
                [
                    microservices.OrdersApi.Resource.Name,
                    microservices.InventoryApi.Resource.Name,
                    microservices.PaymentsApi.Resource.Name,
                    TopologyIds.Storage.OrdersDatabaseId,
                    TopologyIds.Storage.InventoryDatabaseId,
                    TopologyIds.Storage.PaymentsDatabaseId,
                ])
            .AddGroup(
                TopologyIds.Groups.VirtualActorsId,
                TopologyIds.Groups.VirtualActorsLabel,
                [
                    virtualActors.OrderingApi.Resource.Name,
                    virtualActors.OrderingSilo.Resource.Name,
                    TopologyIds.Storage.OrderingDatabaseId,
                ]);
    }
}
