namespace Hosting.AppHost.Internal.Resources;

using Aspire.Hosting;
using Aspire.Hosting.ApplicationModel;

/// <summary>
/// Adds visual-only parent resources for grouping Aspire resources.
/// </summary>
internal static class VisualGroupResourceExtensions
{
    /// <summary>
    /// Adds a group resource and assigns the supplied resources to it as children.
    /// </summary>
    /// <typeparam name="TResource">The child resource type.</typeparam>
    /// <param name="builder">The distributed application builder.</param>
    /// <param name="name">The resource name used by the application model.</param>
    /// <param name="displayName">The name displayed in the Aspire Dashboard.</param>
    /// <param name="children">The resources to include in the group.</param>
    /// <returns>The builder for the added visual group resource.</returns>
    /// <remarks>
    /// The group is excluded from the deployment manifest and reports only a
    /// neutral <code>Group</code> state, without lifecycle or health aggregation. Each child
    /// is assigned the group as its parent.
    /// </remarks>
    /// <exception cref="ArgumentNullException">
    /// <paramref name="builder"/> or <paramref name="children"/> is
    /// <see langword="null"/>.
    /// </exception>
    /// <exception cref="ArgumentException">
    /// <paramref name="name"/> or <paramref name="displayName"/> is empty or
    /// whitespace, or <paramref name="children"/> contains no resources.
    /// </exception>
    public static IResourceBuilder<VisualGroupResource> AddVisualGroup<TResource>(
        this IDistributedApplicationBuilder builder,
        string name,
        string displayName,
        params IResourceBuilder<TResource>[] children)
        where TResource : IResource
    {
        ArgumentNullException.ThrowIfNull(builder);
        ArgumentException.ThrowIfNullOrWhiteSpace(name);
        ArgumentException.ThrowIfNullOrWhiteSpace(displayName);
        ArgumentNullException.ThrowIfNull(children);

        if (children.Length == 0)
        {
            throw new ArgumentException(
                "A resource group must contain at least one child resource.",
                nameof(children));
        }

        var resource = new VisualGroupResource(name, displayName);
        IResourceBuilder<VisualGroupResource> groupBuilder = builder
            .AddResource(resource)
            .WithInitialState(new CustomResourceSnapshot
            {
                ResourceType = displayName,
                State = "Group",
                Properties = [
                    new(
                        CustomResourceKnownProperties.Source,
                        "Aspire resource group"),
                ],
            })
            .ExcludeFromManifest();

        foreach (IResourceBuilder<TResource> child in children)
        {
            child.WithParentRelationship(resource);
        }

        return groupBuilder;
    }
}
