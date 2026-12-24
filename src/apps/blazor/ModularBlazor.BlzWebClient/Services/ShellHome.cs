namespace soft.square.net.ModularBlazor.BlzWebClient.Services;

/// <summary>
/// The app's home page, from configuration ("Shell:HomePage", for example "readers/export"). Not set: "/" shows the
/// module list. Set: "/" opens that page for a user whose menu has it, and the module list moves to
/// <see cref="ModuleStatusPage"/> with a menu link of its own.
/// <para>Several pages, separated by commas, give people different homes ("readers/export, contents/desk"): "/" opens the
/// first one the user's menu has, so a page only some may use goes before one that is for the others.</para>
/// </summary>
public sealed class ShellHome(string? pages)
{
  public const string ModuleStatusPage = "module-status";

  /// <summary>The home pages, in the order they are tried; empty when none is set.</summary>
  public IReadOnlyList<string> Pages { get; } =
    [.. (pages ?? "").Split(',').Select(p => p.Trim().Trim('/')).Where(p => p.Length > 0).Distinct(StringComparer.OrdinalIgnoreCase)];

  public bool IsSet => Pages.Count > 0;

  /// <summary>The page "/" opens for a user: the first one <paramref name="inMenu"/> says their menu has; else null.</summary>
  public string? PageFor(Func<string, bool> inMenu) => Pages.FirstOrDefault(inMenu);
}
