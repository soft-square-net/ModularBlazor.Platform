using soft.square.net.Share.All;

namespace soft.square.net.ModularBlazor.Abstractions;

///// <summary>Registered by the host; modules inject it (login page, layouts).</summary>
//public interface IAuthService
//{
//  bool IsAuthenticated { get; }
//  string? UserName { get; }
//  string? Role { get; }
//  event Action? Changed;

//  /// <summary>On success the user's module metadata has been fetched.</summary>
//  Task<bool> LoginAsync(string tenantId, string userName, string password);
//  Task LogoutAsync();
//}

/// <summary>Menu items of every module the user may see (from metadata, before the code is loaded).</summary>
public interface IModuleNavigation
{
  IReadOnlyList<ModuleNavItem> Items { get; }
  /// <summary>Fetches the signed-in user's module metadata from the API (the token decides which modules).</summary>
  Task LoadUserModulesAsync(string? tenantId = null);

  /// <summary>
  /// Raised when the catalog changes and when a module finishes loading (its pages, dialogs and assemblies are then
  /// available).
  /// </summary>
  event Action? Changed;

  /// <summary>
  /// Loads a client module of the signed-in user's catalog now, as its first page or dialog would, and completes when its
  /// assemblies are loaded. For a module that uses another module's code or texts without opening one of its pages, e.g.
  /// <c>IStringLocalizerFactory.Create("i18n", assemblyName)</c> on another module's assembly: a lazy module's assembly is
  /// not there until something loads it.
  /// </summary>
  /// <param name="moduleId">The module's id, e.g. <c>"Module.DynamicFields"</c> (the part before the slash of its dialog ids).</param>
  /// <returns>
  /// True when the module is loaded (or already was); false when the user's catalog has no such module or it could not be
  /// loaded (the reason goes to the browser console). It never throws, except for <paramref name="cancellationToken"/>.
  /// A host from before this method returns false.
  /// </returns>
  Task<bool> EnsureModuleLoadedAsync(string moduleId, CancellationToken cancellationToken = default) => Task.FromResult(false);
}
