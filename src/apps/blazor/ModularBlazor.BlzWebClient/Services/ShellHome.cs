namespace soft.square.net.ModularBlazor.BlzWebClient.Services;

/// <summary>
/// The app's home page, from configuration ("Shell:HomePage", for example "readers/export"). Not set: "/" shows the
/// module list. Set: "/" opens that page for a user whose menu has it, and the module list moves to
/// <see cref="ModuleStatusPage"/> with a menu link of its own.
/// </summary>
public sealed class ShellHome(string? page)
{
  public const string ModuleStatusPage = "module-status";

  public string? Page { get; } = string.IsNullOrWhiteSpace(page) ? null : page.Trim().Trim('/');
}
