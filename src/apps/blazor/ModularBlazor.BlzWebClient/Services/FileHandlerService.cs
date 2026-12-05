using soft.square.net.ModularBlazor.Abstractions;
using soft.square.net.ModularBlazor.Abstractions.Files;
using soft.square.net.ModularBlazor.Abstractions.Shell;

namespace soft.square.net.ModularBlazor.BlzWebClient.Services;

/// <summary>
/// The "open with" registry (IFileHandlers) over the user's catalog: the file handlers the modules declare, already left
/// out by the server when the user holds none of their permissions, checked again against <see cref="IUserPermissions"/>.
/// Handlers open through <see cref="IModuleDialogs"/>, which loads their module on first use.
/// </summary>
public sealed class FileHandlerService : FileHandlerRegistry, IDisposable
{
  private readonly ModuleManager _modules;
  private readonly IUserPermissions _permissions;

  public FileHandlerService(ModuleManager modules, IModuleDialogs dialogs, IUserPermissions permissions)
    : base(() => modules.Catalog.SelectMany(m => m.FileHandlers), dialogs, permissions)
  {
    _modules = modules;
    _permissions = permissions;
    _modules.Changed += NotifyChanged;
    _permissions.Changed += NotifyChanged;
  }

  public void Dispose()
  {
    _modules.Changed -= NotifyChanged;
    _permissions.Changed -= NotifyChanged;
  }
}
