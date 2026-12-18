using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.RazorPages;
using Microsoft.Extensions.Localization;
using Microsoft.Extensions.Options;
using soft.square.net.WebApi.Identity.Server.Data;

namespace soft.square.net.WebApi.Identity.Server.Pages.Account;

/// <summary>
/// A signed-in user changes their password: the current one, then the new one. It lives here, on the identity service,
/// so passwords never pass through the apps; the apps link to it (with <c>?returnUrl=</c> for the way back). The page
/// uses the service's own sign-in cookie, so it is always the person themselves, never a member they act as. A wrong
/// current password counts towards the lockout.
/// </summary>
[Authorize]
public sealed class ChangePasswordModel(UserManager<ApplicationUser> users, SignInManager<ApplicationUser> signIn,
    IOptions<IdentityServerOptions> options, IStringLocalizer<Program> texts) : PageModel
{
    [BindProperty(SupportsGet = true)] public string? ReturnUrl { get; set; }
    [BindProperty] public string CurrentPassword { get; set; } = "";
    [BindProperty] public string NewPassword { get; set; } = "";
    [BindProperty] public string ConfirmPassword { get; set; } = "";

    public string? Email { get; private set; }
    public bool Changed { get; private set; }
    public List<string> Errors { get; } = [];

    /// <summary><see cref="ReturnUrl"/> when it points into this service or one of the app's own origins.</summary>
    public string? Back { get; private set; }

    public string Hint => PasswordTexts.Hint(users.Options.Password, texts);

    public async Task<IActionResult> OnGetAsync()
    {
        var user = await users.GetUserAsync(User);
        if (user is null) return Challenge();
        Prepare(user);
        return Page();
    }

    public async Task<IActionResult> OnPostAsync()
    {
        var user = await users.GetUserAsync(User);
        if (user is null) return Challenge();
        Prepare(user);

        if (string.IsNullOrEmpty(CurrentPassword)) Errors.Add(texts["Enter your current password."]);
        else if (string.IsNullOrEmpty(NewPassword)) Errors.Add(texts["Enter a password."]);
        else if (NewPassword != ConfirmPassword) Errors.Add(texts["The two passwords are not the same."]);
        else if (await users.IsLockedOutAsync(user)) Errors.Add(texts["The account is locked. Try again in a few minutes."]);
        if (Errors.Count > 0) return Page();

        var result = await users.ChangePasswordAsync(user, CurrentPassword, NewPassword);
        if (!result.Succeeded)
        {
            if (result.Errors.Any(e => e.Code == nameof(IdentityErrorDescriber.PasswordMismatch)))
            {
                await users.AccessFailedAsync(user);
                Errors.Add(texts["The current password is not right."]);
            }
            else Errors.AddRange(result.Errors.Select(e => PasswordTexts.Describe(e, users.Options.Password, texts)));
            return Page();
        }

        await users.ResetAccessFailedCountAsync(user);
        // The new password changed the security stamp: this browser stays signed in, others sign in again.
        await signIn.RefreshSignInAsync(user);
        Changed = true;
        return Page();
    }

    private void Prepare(ApplicationUser user)
    {
        Response.Headers.CacheControl = "no-store";
        Email = user.Email;
        Back = Url.IsLocalUrl(ReturnUrl) || IsAppUrl(ReturnUrl) ? ReturnUrl : null;
    }

    private bool IsAppUrl(string? url) =>
        Uri.TryCreate(url, UriKind.Absolute, out var target)
        && options.Value.BlazorClient.RedirectUris.Any(r => Uri.TryCreate(r, UriKind.Absolute, out var app)
            && string.Equals(app.GetLeftPart(UriPartial.Authority), target.GetLeftPart(UriPartial.Authority), StringComparison.OrdinalIgnoreCase));
}
