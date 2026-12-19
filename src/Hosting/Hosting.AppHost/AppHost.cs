namespace Hosting.AppHost;

using Hosting.AppHost.Internal.Extensions;
using Hosting.AppHost.Internal.Models;
using System.Diagnostics.CodeAnalysis;

/// <summary>
/// Defines and runs the distributed application model for the Workbench host.
/// </summary>
/// <remarks>
/// Resource registration, service wiring, and topology publication are
/// delegated to domain-specific extension methods so that the composition root
/// remains concise and declarative.
/// </remarks>
[SuppressMessage(
    "Design",
    "MA0048:File name must match type name",
    Justification = "AppHost.cs is default filename for Aspire hosting project.")]
internal static class Program
{
    /// <summary>
    /// Builds the distributed application model and runs the AppHost.
    /// </summary>
    /// <param name="args">
    /// Command-line arguments forwarded to the distributed application
    /// builder.
    /// </param>
    private static void Main(string[] args)
    {
        IDistributedApplicationBuilder builder = DistributedApplication.CreateBuilder(args);

        Microservices microservices = builder.AddMicroservices();
        VirtualActorServices virtualActors = builder.AddVirtualActorServices();
        WorkbenchServices workbench = builder.AddWorkbenchServices(
            microservices.OrdersApi,
            virtualActors.OrderingApi);

        builder.AddWorkbenchTopology(
            workbench,
            microservices,
            virtualActors);

        builder.Build().Run();
    }
}
