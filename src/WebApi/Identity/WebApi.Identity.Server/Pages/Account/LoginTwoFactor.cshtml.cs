using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.RazorPages;
using Microsoft.Extensions.Localization;
using soft.square.net.WebApi.Identity.Server.Data;

namespace soft.square.net.WebApi.Identity.Server.Pages.Account;

/// <summary>
/// The second step of a sign-in, after the password: a code from the authenticator app, or one of the recovery codes.
/// The login cookie it makes says <c>amr: mfa</c>. Wrong codes count towards the account's lockout.
/// </summary>
public sealed class LoginTwoFactorModel(SignInManager<ApplicationUser> signIn, UserManager<ApplicationUser> users,
    IStringLocalizer<Program> texts) : PageModel
{
    [BindProperty(SupportsGet = true)] public string? ReturnUrl { get; set; }
    [BindProperty(SupportsGet = true)] public bool RememberMe { get; set; }
    [BindProperty(SupportsGet = true)] public bool Recovery { get; set; }
    [BindProperty] public string Code { get; set; } = "";
    public string? Error { get; private set; }

    public async Task<IActionResult> OnGetAsync() =>
        await signIn.GetTwoFactorAuthenticationUserAsync() is null ? ToLogin() : Page();

    public async Task<IActionResult> OnPostAsync()
    {
        if (await signIn.GetTwoFactorAuthenticationUserAsync() is not { } user) return ToLogin();
        var code = (Code ?? "").Replace(" ", "");
        Microsoft.AspNetCore.Identity.SignInResult result;
        if (await users.IsLockedOutAsync(user)) result = Microsoft.AspNetCore.Identity.SignInResult.LockedOut;
        else if (code.Length == 0) result = Microsoft.AspNetCore.Identity.SignInResult.Failed;
        else if (Recovery)
        {
            result = await signIn.TwoFactorRecoveryCodeSignInAsync(code);
            // Identity counts wrong authenticator codes towards the lockout, not wrong recovery codes.
            if (!result.Succeeded && !result.IsLockedOut) await users.AccessFailedAsync(user);
        }
        else result = await signIn.TwoFactorAuthenticatorSignInAsync(code.Replace("-", ""), RememberMe, rememberClient: false);

        if (result.Succeeded)
            return LocalRedirect(Url.IsLocalUrl(ReturnUrl) ? ReturnUrl! : "/");
        Error = result.IsLockedOut ? texts["The account is locked. Try again in a few minutes."]
              : Recovery ? texts["That recovery code is not right, or was used already."]
              : texts["That code is not right. Enter the code your authenticator app shows now."];
        Code = "";
        ModelState.Remove(nameof(Code));
        return Page();
    }

    private IActionResult ToLogin() => RedirectToPage("/Account/Login", new { returnUrl = ReturnUrl });
}
