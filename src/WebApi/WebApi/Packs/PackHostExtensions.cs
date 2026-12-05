namespace soft.square.net.WebApi.Packs;

public static class PackHostExtensions
{
    /// <summary>The configuration pack orchestrator (needs <c>AddPlatformProviders</c>).</summary>
    public static IServiceCollection AddConfigurationPacks(this IServiceCollection services)
    {
        services.AddScoped<IPackModules, PackModules>();
        services.AddScoped<PackOrchestrator>();
        services.AddScoped<ISeedPackInstaller, SeedPackInstaller>();
        return services;
    }
}
