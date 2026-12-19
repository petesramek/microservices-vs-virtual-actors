namespace Hosting.AppHost.Internal.Resources;

using Aspire.Hosting.ApplicationModel;

/// <summary>
/// Represents a visual-only resource group in the Aspire Dashboard.
/// </summary>
internal sealed class VisualGroupResource : Resource
{
    /// <summary>
    /// Initializes a visual-only resource group.
    /// </summary>
    /// <param name="name">The resource name used by Aspire.</param>
    /// <param name="displayName">The name displayed in the Dashboard.</param>
    public VisualGroupResource(string name, string displayName)
        : base(name)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(displayName);
        DisplayName = displayName;
    }

    /// <summary>
    /// Gets the name displayed in the Aspire Dashboard.
    /// </summary>
    public string DisplayName { get; }
}
