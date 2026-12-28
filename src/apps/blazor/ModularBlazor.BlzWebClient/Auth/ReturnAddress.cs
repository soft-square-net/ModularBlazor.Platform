namespace soft.square.net.ModularBlazor.BlzWebClient.Auth;

/// <summary>When an address needs signing in first, and how the sign-in page is told where to come back to.</summary>
public static class ReturnAddress
{
    /// <summary>
    /// Signed out, an address that belongs to no known module may be a page of a module the user gets after signing in,
    /// so it asks to sign in too. Signed in, it is simply unknown (404).
    /// </summary>
    public static bool NeedsSignIn(bool signedIn, bool knownModule, bool requiresAuth) => !signedIn && (!knownModule || requiresAuth);

    /// <summary>The sign-in page for <paramref name="address"/> (relative to the app's base), its query and fragment kept.</summary>
    public static string LoginFor(string address) => $"login?returnUrl={Uri.EscapeDataString(address.TrimStart('/'))}";

    /// <summary>
    /// The address to go to after signing in, relative to the app's base. Only addresses inside this app: anything whose
    /// path could name another site or a scheme becomes the home page. The query may hold any character.
    /// </summary>
    public static string Safe(string? returnUrl)
    {
        if (string.IsNullOrWhiteSpace(returnUrl)) return "";
        var end = returnUrl.IndexOfAny(['?', '#']);
        var path = end < 0 ? returnUrl : returnUrl[..end];
        return path.Contains("//") || path.Contains(':') || path.Contains('\\') ? "" : returnUrl.TrimStart('/');
    }
}
