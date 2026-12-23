using Microsoft.Extensions.DependencyInjection.Extensions;
using soft.square.net.WebApi.Contracts.Cdn;
using soft.square.net.WebApi.Contracts.Files;
using soft.square.net.WebApi.Contracts.Indexing;
using soft.square.net.WebApi.Contracts.Keywords;
using soft.square.net.WebApi.Contracts.Publishing;
using soft.square.net.WebApi.Contracts.Security;
using soft.square.net.WebApi.Contracts.Trends;
using soft.square.net.WebApi.Modularity;

namespace soft.square.net.WebApi.Providers;

/// <summary><see cref="IEnvironmentIndexing"/> from <c>Indexing:Indexable</c>; unset, true only in Production.</summary>
internal sealed class EnvironmentIndexing(IConfiguration configuration, IHostEnvironment environment) : IEnvironmentIndexing
{
    public bool Indexable { get; } = configuration.GetValue<bool?>(IEnvironmentIndexing.SettingKey) ?? environment.IsProduction();
}

public static class ProviderHostExtensions
{
    /// <summary>
    /// Contracts that modules provide to each other: publish checks, keyword suggesters, trend sources and access checks
    /// (declared in manifests, asked in process or over <c>Providers:RemoteBaseUrl</c>), CDN purgers (a loaded module's, or none),
    /// and the environment's indexable flag.
    /// </summary>
    public static IServiceCollection AddPlatformProviders(this IServiceCollection services, IConfiguration configuration)
    {
        services.AddHttpContextAccessor();
        services.Configure<ProviderOptions>(configuration.GetSection("Providers"));
        services.AddHttpClient(ModuleProviders.HttpClientName, client => client.Timeout = Timeout.InfiniteTimeSpan); // ProviderOptions.Timeout applies

        services.AddSingleton<ProviderRegistry>();
        services.AddSingleton<IModuleLifecycleObserver>(sp => sp.GetRequiredService<ProviderRegistry>());
        services.AddSingleton<IProviderDirectory, CatalogProviderDirectory>();
        services.AddScoped<ModuleProviders>();
        services.AddScoped<IPublishChecks, PublishChecks>();
        services.AddScoped<IKeywordSuggesters, KeywordSuggesters>();
        services.AddScoped<ITrendSources, TrendSources>();

        services.TryAddSingleton(TimeProvider.System);
        services.AddSingleton<ModuleAccessDirectory>();
        services.AddScoped<IModuleAccessChecks, ModuleAccessChecks>();

        services.AddSingleton<CdnPurgers>();
        services.AddSingleton<IModuleLifecycleObserver>(sp => sp.GetRequiredService<CdnPurgers>());
        services.AddScoped<ICdnCache, CdnCache>();

        services.AddSingleton<FileIngestors>();
        services.AddSingleton<IModuleLifecycleObserver>(sp => sp.GetRequiredService<FileIngestors>());
        services.AddScoped<IFileIngest, FileIngest>();

        services.AddSingleton<IEnvironmentIndexing, EnvironmentIndexing>();
        return services;
    }
}
