namespace Hosting.AppHost.Internal.Constants;

/// <summary>
/// Contains stable identifiers and display names for topology nodes and visual
/// groups.
/// </summary>
internal static class TopologyIds
{
    /// <summary>
    /// Contains display labels for service nodes in the topology graph.
    /// </summary>
    internal static class ServiceLabels
    {
        public const string WorkbenchUi = "Workbench UI";
        public const string WorkbenchGateway = "Workbench API";
        public const string OrdersApi = "Orders API";
        public const string InventoryApi = "Inventory API";
        public const string PaymentsApi = "Payments API";
        public const string OrderingApi = "Ordering API";
        public const string OrderingSilo = "Ordering Silo";
    }

    /// <summary>
    /// Contains identifiers and display names for non-project storage nodes.
    /// </summary>
    internal static class Storage
    {
        public const string OrdersDatabaseId = "orders-database";
        public const string OrdersDatabaseLabel = "Orders Database";

        public const string InventoryDatabaseId = "inventory-database";
        public const string InventoryDatabaseLabel = "Inventory Database";

        public const string PaymentsDatabaseId = "payments-database";
        public const string PaymentsDatabaseLabel = "Payments Database";

        public const string OrderingDatabaseId = "ordering-database";
        public const string OrderingDatabaseLabel = "Ordering Database";
    }

    /// <summary>
    /// Contains identifiers and display names for visual topology groups.
    /// </summary>
    internal static class Groups
    {
        public const string WorkbenchId = "workbench";
        public const string WorkbenchLabel = "Workbench";

        public const string MicroservicesId = "microservices";
        public const string MicroservicesLabel = "Microservices";

        public const string VirtualActorsId = "virtual-actors";
        public const string VirtualActorsLabel = "Virtual Actors";
    }
}
