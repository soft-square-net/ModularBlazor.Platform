// soft.square.net.ModularBlazor.Module.Sdk: compiled into a module's playground app host (ModulePlayground.targets).
// Watch reload for the dev loop: one "dotnet watch build" resource per ModuleWatch item of the project file.

#nullable enable

using System.Reflection;
using Aspire.Hosting.ApplicationModel;

namespace Aspire.Hosting;

internal static class ModuleWatchExtensions
{
    /// <summary>
    /// Adds a "dotnet watch build" resource for every ModuleWatch item of the app host's project file, started once
    /// <paramref name="webApi"/> runs. A save rebuilds the project; the build ends with .module-built, the WebApi swaps
    /// the server part in without a restart (Modules:Local) and the open page reloads the client part (ClientModules:Local).
    /// Adds none when the configuration says Playground:Watch=false (leave building to the IDE).
    /// </summary>
    public static IReadOnlyList<IResourceBuilder<ExecutableResource>> AddModuleWatch(
        this IDistributedApplicationBuilder builder, IResourceBuilder<IResource> webApi)
    {
        var resources = new List<IResourceBuilder<ExecutableResource>>();
        if (string.Equals(builder.Configuration["Playground:Watch"], "false", StringComparison.OrdinalIgnoreCase))
            return resources;

        var metadata = Assembly.GetEntryAssembly()!.GetCustomAttributes<AssemblyMetadataAttribute>().ToList();
        var configuration = metadata.FirstOrDefault(a => a.Key == "ModuleWatchConfiguration")?.Value ?? "Debug";
        foreach (var watch in metadata.Where(a => a.Key.StartsWith("ModuleWatch:", StringComparison.Ordinal)))
        {
            var project = watch.Value!;
            resources.Add(builder.AddExecutable(watch.Key["ModuleWatch:".Length..], "dotnet", Path.GetDirectoryName(project)!,
                    "watch", "build", "--non-interactive", "--project", project, "--configuration", configuration)
                .WithEnvironment("DOTNET_WATCH_SUPPRESS_EMOJIS", "1")
                .WaitFor(webApi));
        }
        return resources;
    }
}
