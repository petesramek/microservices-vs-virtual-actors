namespace Hosting.AppHost.Internal.Constants;

using Hosting.AppHost.Internal.Models;

/// <summary>
/// Defines the Aspire resource names, project paths, and dashboard display
/// metadata for all registered .NET projects.
/// </summary>
internal static class ProjectCatalog
{
    /// <summary>Gets the inventory microservice definition.</summary>
    public static ProjectDefinition InventoryApi { get; } = new(
        Name: "inventory-api",
        Path: "../../Microservices/Inventory.Api/Inventory.Api.csproj",
        DisplayText: "Inventory API");

    /// <summary>Gets the payments microservice definition.</summary>
    public static ProjectDefinition PaymentsApi { get; } = new(
        Name: "payments-api",
        Path: "../../Microservices/Payments.Api/Payments.Api.csproj",
        DisplayText: "Payments API");

    /// <summary>Gets the orders orchestration microservice definition.</summary>
    public static ProjectDefinition OrdersApi { get; } = new(
        Name: "orders-api",
        Path: "../../Microservices/Orders.Api/Orders.Api.csproj",
        DisplayText: "Orders API");

    /// <summary>Gets the Orleans virtual-actor silo definition.</summary>
    public static ProjectDefinition OrderingSilo { get; } = new(
        Name: "ordering-silo",
        Path: "../../VirtualActors/Ordering.Silo/Ordering.Silo.csproj",
        DisplayText: "Orleans Dashboard",
        DashboardPath: "/dashboard");

    /// <summary>Gets the virtual-actor ordering API definition.</summary>
    public static ProjectDefinition OrderingApi { get; } = new(
        Name: "ordering-api",
        Path: "../../VirtualActors/Ordering.Api/Ordering.Api.csproj",
        DisplayText: "Ordering API");

    /// <summary>Gets the Workbench gateway API definition.</summary>
    public static ProjectDefinition WorkbenchGateway { get; } = new(
        Name: "workbench-gateway",
        Path: "../../Workbench/Workbench.Gateway/Workbench.Gateway.csproj",
        DisplayText: "Workbench Gateway");

    /// <summary>Gets the Workbench user interface definition.</summary>
    public static ProjectDefinition WorkbenchUi { get; } = new(
        Name: "workbench-ui",
        Path: "../../Workbench/Workbench.Ui/Workbench.Ui.csproj",
        DisplayText: "Workbench UI");
}
