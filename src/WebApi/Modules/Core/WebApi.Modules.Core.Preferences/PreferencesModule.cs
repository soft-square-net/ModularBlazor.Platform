using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using soft.square.net.WebApi.Contracts;
using soft.square.net.WebApi.Data;

namespace soft.square.net.WebApi.Modules.Core.Preferences;

/// <summary>
/// Core module "preferences" (ships with every WebApi release): each user's own settings, so they follow the user to
/// every device. A value is JSON (at most 16 KiB), addressed by the module that owns it and a key
/// (<c>dynamicfields</c> / <c>form-mode:article.body</c>), kept per tenant and per user (the token's issuer and subject),
/// at most 500 per user and tenant. The Blazor host reads and writes them for modules through <c>IUserPreferences</c>.
/// <para>
/// A preference is a convenience: no module may trust one for a right. Nobody can read another user's values; there is
/// no admin route either.
/// </para>
/// </summary>
public sealed class PreferencesModule : IRuntimeModule
{
    public const string Id = "preferences";

    public ModuleManifest Manifest { get; } = new(Id, "User preferences", "1.0.0", "preferences")
    {
        Description = "Core module: each user's own settings (form modes, panel layouts, sorts) by module and key, kept per tenant so they follow the user to every device.",
    };

    public void ConfigureServices(IServiceCollection services, IConfiguration settings)
    {
        services.AddTenantDbContext<PreferencesDb>();
        services.AddScoped<PreferenceStore>(sp => new PreferenceStore(sp.GetRequiredService<PreferencesDb>()));
    }
}
