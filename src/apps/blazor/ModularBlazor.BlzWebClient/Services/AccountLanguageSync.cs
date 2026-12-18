using Microsoft.AspNetCore.Components.Authorization;
using soft.square.net.ModularBlazor.Abstractions.Auth;

namespace soft.square.net.ModularBlazor.BlzWebClient.Services;

/// <summary>
/// Keeps the language on the account and the app's language together: signing in applies the account's language (so it
/// follows the user to another browser), and switching the language saves it on the account. While acting as another
/// member nothing is read or saved: the screen stays in the person's own language. A server without the account API, or
/// one that can't be reached, leaves the browser's own choice.
/// </summary>
public sealed class AccountLanguageSync(AccountApi api, AuthenticationStateProvider authentication, LocaleService locale, IIdentitySwitch acting)
{
  private string? _user;  // whose language is known
  private string? _saved; // the language on their account

  public void Start()
  {
    authentication.AuthenticationStateChanged += task => _ = ApplyAsync(task);
    locale.Changed += () => _ = SaveAsync();
    _ = ApplyAsync(authentication.GetAuthenticationStateAsync());
  }

  private async Task ApplyAsync(Task<AuthenticationState> state)
  {
    try
    {
      var user = (await state).User;
      if (user.Identity?.IsAuthenticated is not true)
      {
        (_user, _saved) = (null, null);
        return;
      }
      if (acting.Current is not null || user.FindFirst("sub")?.Value is not { } sub || sub == _user) return;
      _saved = (await api.GetAsync()).Language;
      _user = sub;
      if (_saved is not null) await locale.SetCultureAsync(_saved);
    }
    catch (Exception e)
    {
      Console.Error.WriteLine($"The account's language could not be read: {e.Message}");
    }
  }

  private async Task SaveAsync()
  {
    var culture = locale.Culture;
    if (_user is null || acting.Current is not null || culture.Equals(_saved, StringComparison.OrdinalIgnoreCase)) return;
    try
    {
      _saved = (await api.SaveAsync(null, culture)).Language;
    }
    catch (Exception e)
    {
      Console.Error.WriteLine($"The language could not be saved on the account: {e.Message}");
    }
  }
}
