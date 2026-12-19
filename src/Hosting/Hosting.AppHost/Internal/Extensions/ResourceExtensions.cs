namespace Hosting.AppHost.Internal.Extensions;

using Aspire.Hosting.Dotnet;
using Hosting.AppHost.Internal.Constants;
using Hosting.AppHost.Internal.Models;
using Hosting.ServiceDefaults.Extensions;
using Microsoft.Extensions.Configuration;

/// <summary>
/// Provides extensions for registering Workbench .NET project resources and
/// copying AppHost configuration sections into resource environments.
/// </summary>
/// <remarks>
/// Configuration is flattened into environment-variable names that use
/// double underscores to represent the .NET configuration hierarchy.
/// </remarks>
internal static class ResourceExtensions
{
    /// <summary>
    /// Registers a .NET project resource with standard HTTP endpoint metadata,
    /// readiness health checks, and shared AppHost configuration.
    /// </summary>
    /// <param name="builder">
    /// The distributed application builder that receives the project resource.
    /// </param>
    /// <param name="project">
    /// The project metadata describing the resource name, path, and endpoint
    /// display settings.
    /// </param>
    /// <returns>The configured project resource builder.</returns>
    /// <exception cref="ArgumentNullException">
    /// <paramref name="builder"/> or <paramref name="project"/> is
    /// <see langword="null"/>.
    /// </exception>
    public static IResourceBuilder<DotnetProjectResource> AddWorkbenchProject(
        this IDistributedApplicationBuilder builder,
        ProjectDefinition project)
    {
        ArgumentNullException.ThrowIfNull(builder);
        ArgumentNullException.ThrowIfNull(project);

        return builder
            .AddDotnetProject(project.Name, project.Path)
            .WithUrlForEndpoint(
                EndpointDefaults.HttpEndpointName,
                url =>
                {
                    url.DisplayText = project.DisplayText;
                    if (!string.IsNullOrWhiteSpace(project.DashboardPath))
                    {
                        url.Url = project.DashboardPath;
                    }
                })
            .WithHttpHealthCheck(
                path: EndpointDefaults.ReadinessPath,
                endpointName: EndpointDefaults.HttpEndpointName)
            .WithConfiguration(
                builder.Configuration,
                AppHostConfigurationKeys.SharedSections);
    }

    /// <summary>
    /// Adds the specified configuration sections to a resource as environment
    /// variables.
    /// </summary>
    /// <typeparam name="TResource">
    /// The type of resource that supports environment variables.
    /// </typeparam>
    /// <param name="resourceBuilder">
    /// The resource builder to configure.
    /// </param>
    /// <param name="configuration">
    /// The AppHost configuration containing the sections to copy.
    /// </param>
    /// <param name="sectionNames">
    /// The top-level configuration section names to copy into the resource
    /// environment.
    /// </param>
    /// <returns>
    /// The supplied resource builder.
    /// </returns>
    /// <remarks>
    /// Only sections listed in <paramref name="sectionNames"/> are copied,
    /// avoiding accidental propagation of host-specific environment variables
    /// such as <c>ASPNETCORE_URLS</c>. Nested keys are separated by <c>__</c>,
    /// and only non-null leaf values are added. Missing sections, empty
    /// sections, and null-valued leaves produce no environment variable.
    ///
    /// <para>
    /// Values are copied when this method executes; subsequent configuration
    /// changes are not propagated automatically.
    /// </para>
    /// </remarks>
    /// <exception cref="ArgumentNullException">
    /// <paramref name="resourceBuilder"/>, <paramref name="configuration"/>,
    /// or <paramref name="sectionNames"/> is <see langword="null"/>.
    /// </exception>
    public static IResourceBuilder<TResource> WithConfiguration<TResource>(
        this IResourceBuilder<TResource> resourceBuilder,
        IConfiguration configuration,
        params string[] sectionNames)
        where TResource : IResourceWithEnvironment
    {
        ArgumentNullException.ThrowIfNull(resourceBuilder);
        ArgumentNullException.ThrowIfNull(configuration);
        ArgumentNullException.ThrowIfNull(sectionNames);

        foreach (var sectionName in sectionNames)
        {
            if (string.IsNullOrWhiteSpace(sectionName))
            {
                continue;
            }

            var section = configuration.GetSection(sectionName);

            if (section.Exists())
            {
                AddSection(
                    resourceBuilder,
                    section,
                    environmentVariablePrefix: section.Key);
            }
        }

        return resourceBuilder;
    }

    /// <summary>
    /// Recursively adds the non-null leaves of a configuration section as
    /// environment variables on a resource.
    /// </summary>
    /// <typeparam name="TResource">
    /// The type of resource that supports environment variables.
    /// </typeparam>
    /// <param name="resourceBuilder">
    /// The resource builder that receives the environment variables.
    /// </param>
    /// <param name="section">
    /// The current configuration section to flatten.
    /// </param>
    /// <param name="environmentVariablePrefix">
    /// The environment-variable name assigned to the current section; child
    /// keys are appended with <c>__</c>.
    /// </param>
    /// <remarks>
    /// A section with children contributes only its descendants. A leaf is
    /// added only when its value is non-null.
    /// </remarks>
    private static void AddSection<TResource>(
        IResourceBuilder<TResource> resourceBuilder,
        IConfigurationSection section,
        string environmentVariablePrefix)
        where TResource : IResourceWithEnvironment
    {
        var children = section.GetChildren().ToArray();

        if (children.Length == 0)
        {
            if (section.Value is not null)
            {
                resourceBuilder.WithEnvironment(
                    environmentVariablePrefix,
                    section.Value);
            }

            return;
        }

        foreach (var child in children)
        {
            AddSection(
                resourceBuilder,
                child,
                $"{environmentVariablePrefix}__{child.Key}");
        }
    }
}
