namespace Hosting.AppHost;

using Aspire.Hosting.Dotnet;
using Hosting.AppHost.Internal.Extensions;
using Hosting.AppHost.Internal.Observability.Topology;
using Hosting.ServiceDefaults.Extensions;
using Hosting.ServiceDefaults.Observability.Configuration;
using Microsoft.Extensions.Http.Logging;
using System.Diagnostics.CodeAnalysis;

/// <summary>
/// Defines and runs the distributed application model for the Workbench host.
/// </summary>
/// <remarks>
/// Resource registration, service wiring, and topology publication are kept in
/// separate methods so that changes to one concern do not obscure the others.
/// </remarks>
[SuppressMessage(
    "Design",
    "MA0048:File name must match type name",
    Justification = "AppHost.cs is default filename for Aspire hosting project.")]
internal static class Program {
    /// <summary>
    /// Builds the distributed application model and runs the AppHost.
    /// </summary>
    /// <param name="args">
    /// Command-line arguments forwarded to the distributed application
    /// builder.
    /// </param>
    private static void Main(string[] args) {
        IDistributedApplicationBuilder builder = DistributedApplication.CreateBuilder(args);

        Microservices microservices = AddMicroservices(builder);
        VirtualActorServices virtualActors = AddVirtualActorServices(builder);
        WorkbenchServices workbench = AddWorkbenchServices(
            builder,
            microservices.OrdersApi,
            virtualActors.OrderingApi);

        AddObservabilityTopology(
            builder,
            workbench,
            microservices,
            virtualActors);

        builder.Build().Run();
    }

    /// <summary>
    /// Registers the order-processing microservices and their runtime
    /// dependencies.
    /// </summary>
    /// <param name="builder">
    /// The distributed application builder that receives the project
    /// resources.
    /// </param>
    /// <returns>The registered microservice resources.</returns>
    private static Microservices AddMicroservices(
        IDistributedApplicationBuilder builder) {
        IResourceBuilder<DotnetProjectResource> inventoryApi = builder
            .AddDotnetProject(
                ProjectResources.InventoryApi.Name,
                ProjectResources.InventoryApi.Path)
            .WithUrlForEndpoint(
                Endpoints.HttpProtocol,
                static url => url.DisplayText = "Inventory API")
            .WithHttpHealthCheck(
                path: Endpoints.HealthPath,
                endpointName: Endpoints.HttpProtocol)
            .WithConfiguration(
                builder.Configuration,
                ConfigurationSections.Shared);

        IResourceBuilder<DotnetProjectResource> paymentsApi = builder
            .AddDotnetProject(
                ProjectResources.PaymentsApi.Name,
                ProjectResources.PaymentsApi.Path)
            .WithUrlForEndpoint(
                Endpoints.HttpProtocol,
                static url => url.DisplayText = "Payments API")
            .WithHttpHealthCheck(
                path: Endpoints.HealthPath,
                endpointName: Endpoints.HttpProtocol)
            .WithConfiguration(
                builder.Configuration,
                ConfigurationSections.Shared);

        IResourceBuilder<DotnetProjectResource> ordersApi = builder
            .AddDotnetProject(
                ProjectResources.OrdersApi.Name,
                ProjectResources.OrdersApi.Path)
            .WithUrlForEndpoint(
                Endpoints.HttpProtocol,
                static url => url.DisplayText = "Orders API")
            .WithHttpHealthCheck(
                path: Endpoints.HealthPath,
                endpointName: Endpoints.HttpProtocol)
            // Replace configured service URLs with Aspire-managed endpoints.
            .WithEnvironment(
                ConfigurationKeys.InventoryBaseUrl,
                inventoryApi.GetEndpoint(Endpoints.HttpProtocol))
            .WithEnvironment(
                ConfigurationKeys.PaymentsBaseUrl,
                paymentsApi.GetEndpoint(Endpoints.HttpProtocol))
            .WithConfiguration(
                builder.Configuration,
                ConfigurationSections.Shared)
            .WaitFor(inventoryApi)
            .WaitFor(paymentsApi);

        return new Microservices(
            ordersApi,
            inventoryApi,
            paymentsApi);
    }

    /// <summary>
    /// Registers the Orleans-based ordering API and silo.
    /// </summary>
    /// <param name="builder">
    /// The distributed application builder that receives the project
    /// resources.
    /// </param>
    /// <returns>The registered virtual-actor resources.</returns>
    private static VirtualActorServices AddVirtualActorServices(
        IDistributedApplicationBuilder builder) {
        IResourceBuilder<DotnetProjectResource> orderingSilo = builder
            .AddDotnetProject(
                ProjectResources.OrderingSilo.Name,
                ProjectResources.OrderingSilo.Path)
            .WithUrlForEndpoint(
                Endpoints.HttpProtocol,
                static url => {
                    url.Url = Endpoints.OrleansDashboardPath;
                    url.DisplayText = "Orleans Dashboard";
                })
            .WithHttpHealthCheck(
                path: Endpoints.HealthPath,
                endpointName: Endpoints.HttpProtocol)
            .WithConfiguration(
                builder.Configuration,
                ConfigurationSections.Shared);

        IResourceBuilder<DotnetProjectResource> orderingApi = builder
            .AddDotnetProject(
                ProjectResources.OrderingApi.Name,
                ProjectResources.OrderingApi.Path)
            .WithUrlForEndpoint(
                Endpoints.HttpProtocol,
                static url => url.DisplayText = "Ordering API")
            .WithHttpHealthCheck(
                path: Endpoints.HealthPath,
                endpointName: Endpoints.HttpProtocol)
            .WaitFor(orderingSilo)
            .WithConfiguration(
                builder.Configuration,
                ConfigurationSections.Shared);

        return new VirtualActorServices(
            orderingApi,
            orderingSilo);
    }

    /// <summary>
    /// Registers the Workbench gateway and user interface and connects them to
    /// the application APIs.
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
    private static WorkbenchServices AddWorkbenchServices(
        IDistributedApplicationBuilder builder,
        IResourceBuilder<DotnetProjectResource> ordersApi,
        IResourceBuilder<DotnetProjectResource> orderingApi) {
        IResourceBuilder<DotnetProjectResource> workbenchGateway = builder
            .AddDotnetProject(
                ProjectResources.WorkbenchGateway.Name,
                ProjectResources.WorkbenchGateway.Path)
            .WithUrlForEndpoint(
                Endpoints.HttpProtocol,
                static url => url.DisplayText = "Workbench Gateway")
            .WithHttpHealthCheck(
                path: Endpoints.HealthPath,
                endpointName: Endpoints.HttpProtocol)
            // Replace configured API URLs with Aspire-managed endpoints.
            .WithEnvironment(
                ConfigurationKeys.MicroservicesBaseUrl,
                ordersApi.GetEndpoint(Endpoints.HttpProtocol))
            .WithEnvironment(
                ConfigurationKeys.VirtualActorsBaseUrl,
                orderingApi.GetEndpoint(Endpoints.HttpProtocol))
            .WithConfiguration(
                builder.Configuration,
                ConfigurationSections.Shared);

        IResourceBuilder<DotnetProjectResource> workbenchUi = builder
            .AddDotnetProject(
                ProjectResources.WorkbenchUi.Name,
                ProjectResources.WorkbenchUi.Path)
            .WithUrlForEndpoint(
                Endpoints.HttpProtocol,
                static url => url.DisplayText = "Workbench UI")
            .WithHttpHealthCheck(
                path: Endpoints.HealthPath,
                endpointName: Endpoints.HttpProtocol)
            // Replace the configured gateway URL with its Aspire-managed endpoint.
            .WithEnvironment(
                ConfigurationKeys.GatewayBaseUrl,
                workbenchGateway.GetEndpoint(Endpoints.HttpProtocol))
            .WaitFor(workbenchGateway)
            .WithConfiguration(
                builder.Configuration,
                ConfigurationSections.Shared);

        return new WorkbenchServices(
            workbenchUi,
            workbenchGateway);
    }

    /// <summary>
    /// Publishes the application topology for Aspire grouping and Workbench
    /// observability.
    /// </summary>
    /// <param name="builder">The distributed application builder.</param>
    /// <param name="workbench">The registered Workbench resources.</param>
    /// <param name="microservices">
    /// The registered order-processing microservices.
    /// </param>
    /// <param name="virtualActors">
    /// The registered virtual-actor resources.
    /// </param>
    /// <remarks>
    /// The Workbench UI receives the serialized topology and service endpoint
    /// configuration.
    /// </remarks>
    private static void AddObservabilityTopology(
        IDistributedApplicationBuilder builder,
        WorkbenchServices workbench,
        Microservices microservices,
        VirtualActorServices virtualActors) {
        builder.AddTopology(
            workbench.Ui.Resource,
            topology => {
                AddTopologyNodes(
                    topology,
                    workbench,
                    microservices,
                    virtualActors);
                AddTopologyDependencies(
                    topology,
                    workbench,
                    microservices,
                    virtualActors);
                AddTopologyGroups(
                    topology,
                    workbench,
                    microservices,
                    virtualActors);
            });
    }

    /// <summary>
    /// Registers service and storage nodes in the neutral topology.
    /// </summary>
    /// <param name="topology">The topology builder that receives the nodes.</param>
    /// <param name="workbench">The registered Workbench resources.</param>
    /// <param name="microservices">
    /// The registered order-processing microservices.
    /// </param>
    /// <param name="virtualActors">
    /// The registered virtual-actor resources.
    /// </param>
    /// <remarks>
    /// All nodes are registered before dependencies and groups because those
    /// topology references are order-dependent.
    /// </remarks>
    private static void AddTopologyNodes(
        TopologyBuilder topology,
        WorkbenchServices workbench,
        Microservices microservices,
        VirtualActorServices virtualActors) {
        topology
            .AddService(
                workbench.Ui.Resource,
                "Workbench UI")
            .AddService(
                workbench.Gateway.Resource,
                "Workbench API")
            .AddService(
                microservices.OrdersApi.Resource,
                "Orders API")
            .AddService(
                microservices.InventoryApi.Resource,
                "Inventory API")
            .AddService(
                microservices.PaymentsApi.Resource,
                "Payments API")
            .AddService(
                virtualActors.OrderingApi.Resource,
                "Ordering API")
            .AddService(
                virtualActors.OrderingSilo.Resource,
                "Ordering Silo")
            .AddStorage(
                TopologyNodeIds.OrdersDatabase,
                "Orders Database",
                microservices.OrdersApi.Resource,
                TopologyNodeIds.OrdersDatabase)
            .AddStorage(
                TopologyNodeIds.InventoryDatabase,
                "Inventory Database",
                microservices.InventoryApi.Resource,
                TopologyNodeIds.InventoryDatabase)
            .AddStorage(
                TopologyNodeIds.PaymentsDatabase,
                "Payments Database",
                microservices.PaymentsApi.Resource,
                TopologyNodeIds.PaymentsDatabase)
            .AddStorage(
                TopologyNodeIds.OrderingDatabase,
                "Ordering Database",
                virtualActors.OrderingSilo.Resource,
                TopologyNodeIds.OrderingDatabase);
    }

    /// <summary>
    /// Registers directed service and storage dependencies in the neutral
    /// topology.
    /// </summary>
    /// <param name="topology">
    /// The topology builder that receives the dependency edges.
    /// </param>
    /// <param name="workbench">The registered Workbench resources.</param>
    /// <param name="microservices">
    /// The registered order-processing microservices.
    /// </param>
    /// <param name="virtualActors">
    /// The registered virtual-actor resources.
    /// </param>
    private static void AddTopologyDependencies(
        TopologyBuilder topology,
        WorkbenchServices workbench,
        Microservices microservices,
        VirtualActorServices virtualActors) {
        topology
            .AddDependency(
                workbench.Ui.Resource,
                workbench.Gateway.Resource)
            .AddDependency(
                workbench.Gateway.Resource,
                microservices.OrdersApi.Resource)
            .AddDependency(
                workbench.Gateway.Resource,
                virtualActors.OrderingApi.Resource)
            .AddDependency(
                microservices.OrdersApi.Resource,
                microservices.InventoryApi.Resource)
            .AddDependency(
                microservices.OrdersApi.Resource,
                microservices.PaymentsApi.Resource)
            .AddDependency(
                virtualActors.OrderingApi.Resource,
                virtualActors.OrderingSilo.Resource)
            .AddDependency(
                microservices.OrdersApi.Resource,
                TopologyNodeIds.OrdersDatabase,
                TopologyNodeIds.OrdersDatabase)
            .AddDependency(
                microservices.InventoryApi.Resource,
                TopologyNodeIds.InventoryDatabase,
                TopologyNodeIds.InventoryDatabase)
            .AddDependency(
                microservices.PaymentsApi.Resource,
                TopologyNodeIds.PaymentsDatabase,
                TopologyNodeIds.PaymentsDatabase)
            .AddDependency(
                virtualActors.OrderingSilo.Resource,
                TopologyNodeIds.OrderingDatabase,
                TopologyNodeIds.OrderingDatabase);
    }

    /// <summary>
    /// Registers visual groups in the neutral topology.
    /// </summary>
    /// <param name="topology">The topology builder that receives the groups.</param>
    /// <param name="workbench">The registered Workbench resources.</param>
    /// <param name="microservices">
    /// The registered order-processing microservices.
    /// </param>
    /// <param name="virtualActors">
    /// The registered virtual-actor resources.
    /// </param>
    private static void AddTopologyGroups(
        TopologyBuilder topology,
        WorkbenchServices workbench,
        Microservices microservices,
        VirtualActorServices virtualActors) {
        topology
            .AddGroup(
                TopologyGroupIds.Workbench,
                "Workbench",
                workbench.Ui.Resource,
                workbench.Gateway.Resource)
            .AddGroup(
                TopologyGroupIds.Microservices,
                "Microservices",
                new[] {
                    microservices.OrdersApi.Resource.Name,
                    microservices.InventoryApi.Resource.Name,
                    microservices.PaymentsApi.Resource.Name,
                    TopologyNodeIds.OrdersDatabase,
                    TopologyNodeIds.InventoryDatabase,
                    TopologyNodeIds.PaymentsDatabase,
                })
            .AddGroup(
                TopologyGroupIds.VirtualActors,
                "Virtual Actors",
                new[] {
                    virtualActors.OrderingApi.Resource.Name,
                    virtualActors.OrderingSilo.Resource.Name,
                    TopologyNodeIds.OrderingDatabase,
                });
    }

    /// <summary>
    /// Groups the project resources that implement order processing.
    /// </summary>
    /// <param name="OrdersApi">The order orchestration API.</param>
    /// <param name="InventoryApi">The inventory API.</param>
    /// <param name="PaymentsApi">The payments API.</param>
    private sealed record Microservices(
        IResourceBuilder<DotnetProjectResource> OrdersApi,
        IResourceBuilder<DotnetProjectResource> InventoryApi,
        IResourceBuilder<DotnetProjectResource> PaymentsApi);

    /// <summary>
    /// Groups the project resources that implement the virtual-actor workflow.
    /// </summary>
    /// <param name="OrderingApi">The API that communicates with Orleans.</param>
    /// <param name="OrderingSilo">The Orleans silo.</param>
    private sealed record VirtualActorServices(
        IResourceBuilder<DotnetProjectResource> OrderingApi,
        IResourceBuilder<DotnetProjectResource> OrderingSilo);

    /// <summary>
    /// Groups the project resources that expose the Workbench experience.
    /// </summary>
    /// <param name="Ui">The Workbench user interface.</param>
    /// <param name="Gateway">The Workbench gateway.</param>
    private sealed record WorkbenchServices(
        IResourceBuilder<DotnetProjectResource> Ui,
        IResourceBuilder<DotnetProjectResource> Gateway);

    /// <summary>
    /// Contains the Aspire resource name and project path for each registered
    /// .NET project.
    /// </summary>
    private static class ProjectResources {
        public static ProjectDefinition InventoryApi { get; } = new(
            "inventory-api",
            "../../Microservices/Inventory.Api/Inventory.Api.csproj");

        public static ProjectDefinition PaymentsApi { get; } = new(
            "payments-api",
            "../../Microservices/Payments.Api/Payments.Api.csproj");

        public static ProjectDefinition OrdersApi { get; } = new(
            "orders-api",
            "../../Microservices/Orders.Api/Orders.Api.csproj");

        public static ProjectDefinition OrderingSilo { get; } = new(
            "ordering-silo",
            "../../VirtualActors/Ordering.Silo/Ordering.Silo.csproj");

        public static ProjectDefinition OrderingApi { get; } = new(
            "ordering-api",
            "../../VirtualActors/Ordering.Api/Ordering.Api.csproj");

        public static ProjectDefinition WorkbenchGateway { get; } = new(
            "workbench-gateway",
            "../../Workbench/Workbench.Gateway/Workbench.Gateway.csproj");

        public static ProjectDefinition WorkbenchUi { get; } = new(
            "workbench-ui",
            "../../Workbench/Workbench.Ui/Workbench.Ui.csproj");

        public sealed record ProjectDefinition(string Name, string Path);
    }

    /// <summary>
    /// Contains endpoint names and paths shared by project registrations.
    /// </summary>
    private static class Endpoints {
        /// <summary>Identifies the HTTP endpoint exposed by each project.</summary>
        public const string HttpProtocol = EndpointDefaults.HttpEndpointName;

        /// <summary>Identifies the readiness health-check path.</summary>
        public const string HealthPath = EndpointDefaults.ReadinessPath;

        /// <summary>Identifies the Orleans dashboard path.</summary>
        public const string OrleansDashboardPath = "/dashboard";
    }

    /// <summary>
    /// Contains AppHost configuration section names propagated to child
    /// project resources.
    /// </summary>
    private static class ConfigurationSections {
        /// <summary>Identifies the standard .NET logging configuration section.</summary>
        public const string Logging = "Logging";

        /// <summary>
        /// Identifies the shared configuration sections propagated to all
        /// project resources.
        /// </summary>
        public static string[] Shared { get; } = [
            Logging,
            ObservabilityOptions.SectionName,
        ];
    }

    /// <summary>
    /// Contains environment-variable names that override application
    /// configuration with Aspire-managed endpoint references.
    /// </summary>
    private static class ConfigurationKeys {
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

    /// <summary>
    /// Contains stable identifiers for non-project topology nodes.
    /// </summary>
    private static class TopologyNodeIds {
        /// <summary>Identifies the orders database topology node.</summary>
        public const string OrdersDatabase = "orders-database";

        /// <summary>Identifies the inventory database topology node.</summary>
        public const string InventoryDatabase = "inventory-database";

        /// <summary>Identifies the payments database topology node.</summary>
        public const string PaymentsDatabase = "payments-database";

        /// <summary>Identifies the ordering database topology node.</summary>
        public const string OrderingDatabase = "ordering-database";
    }

    /// <summary>
    /// Contains stable identifiers for visual topology groups.
    /// </summary>
    internal static class TopologyGroupIds {
        /// <summary>
        /// Identifies the Workbench topology group.
        /// </summary>
        internal const string Workbench = "workbench";

        /// <summary>
        /// Identifies the microservices topology group.
        /// </summary>
        internal const string Microservices = "microservices";

        /// <summary>
        /// Identifies the virtual actors topology group.
        /// </summary>
        internal const string VirtualActors = "virtual-actors";
    }
}
