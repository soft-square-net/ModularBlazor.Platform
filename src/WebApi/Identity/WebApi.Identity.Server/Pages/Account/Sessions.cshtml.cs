using Microsoft.AspNetCore.Authentication;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.RazorPages;
using Microsoft.Extensions.Options;
using soft.square.net.WebApi.Identity.Server.Auth;
using soft.square.net.WebApi.Identity.Server.Data;

namespace soft.square.net.WebApi.Identity.Server.Pages.Account;

/// <summary>The person's own sign-ins (<see cref="OwnSessions"/>): see them, end one, or end all the others.</summary>
[Authorize]
public sealed class SessionsModel(UserManager<ApplicationUser> users, SignInManager<ApplicationUser> signIn, OwnSessions sessions,
    IOptions<IdentityServerOptions> options) : PageModel
{
    [BindProperty(SupportsGet = true)] public string? ReturnUrl { get; set; }

    public IReadOnlyList<OwnSession> Sessions { get; private set; } = [];
    public long? CurrentLogin { get; private set; }
    public bool SignedOutOthers { get; private set; }
    public string? Back { get; private set; }

    public async Task<IActionResult> OnGetAsync(CancellationToken ct)
    {
        if (await users.GetUserAsync(User) is not { } user) return Challenge();
        await ShowAsync(user, ct);
        return Page();
    }

    public async Task<IActionResult> OnPostEndAsync(string key, CancellationToken ct)
    {
        if (await users.GetUserAsync(User) is not { } user) return Challenge();
        await sessions.EndAsync(user.Id, key, ct);
        await ShowAsync(user, ct);
        return Page();
    }

    /// <summary>Every sign-in ends, this browser's applications too; this browser stays signed in here.</summary>
    public async Task<IActionResult> OnPostEndAllAsync(CancellationToken ct)
    {
        if (await users.GetUserAsync(User) is not { } user) return Challenge();
        await sessions.EndAllAsync(user, ct);
        // A new login time: this browser's applications sign in silently again, the ended ones may not.
        var current = await HttpContext.AuthenticateAsync(IdentityConstants.ApplicationScheme);
        var amr = User.FindAll(IdentityClaims.Amr).Select(c => new System.Security.Claims.Claim(c.Type, c.Value)).ToList();
        await signIn.SignInWithClaimsAsync(user, current.Properties?.IsPersistent ?? false, amr);
        SignedOutOthers = true;
        await ShowAsync(user, ct);
        return Page();
    }

    private async Task ShowAsync(ApplicationUser user, CancellationToken ct)
    {
        Response.Headers.CacheControl = "no-store";
        Back = ReturnLinks.Safe(Url, options.Value, ReturnUrl);
        CurrentLogin = LoginTime.Read(User);
        Sessions = await sessions.ListAsync(user.Id, ct);
    }
}
