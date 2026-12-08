using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.RazorPages;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Localization;
using soft.square.net.WebApi.Identity.Server.Admin;
using soft.square.net.WebApi.Identity.Server.Data;

namespace soft.square.net.WebApi.Identity.Server.Pages.Account;

/// <summary>
/// The page behind a set-password link (<see cref="SetPasswordLinks"/>): an invited account without a password gets
/// one here, then is signed in and sent to its invitations. The token is Identity's password-reset token; it works once
/// and until it expires, and never for an account that has a password already. With <c>reset=true</c> it is an emailed
/// forgot-password link (<see cref="ForgotPasswordTokenProvider"/>), which may replace a password.
/// </summary>
public sealed class SetPasswordModel(UserManager<ApplicationUser> users, SignInManager<ApplicationUser> signIn, IdentityDb db,
    IStringLocalizer<Program> texts) : PageModel
{
    [BindProperty(SupportsGet = true)] public string? UserId { get; set; }
    [BindProperty(SupportsGet = true)] public string? Token { get; set; }
    /// <summary>A forgot-password link (emailed to the account): it may replace a password the account already has.</summary>
    [BindProperty(SupportsGet = true)] public bool Reset { get; set; }
    [BindProperty] public string Password { get; set; } = "";
    [BindProperty] public string ConfirmPassword { get; set; } = "";

    /// <summary>The account's address, shown (read-only) so the user knows which account this is.</summary>
    public string? Email { get; private set; }

    /// <summary>The link can not be used: why, for the user. The form is not shown.</summary>
    public string? Invalid { get; private set; }

    public List<string> Errors { get; } = [];

    /// <summary>The password rules, shown under the field.</summary>
    public string Hint => users.Options.Password is { RequireDigit: true, RequireLowercase: true, RequireUppercase: true, RequireNonAlphanumeric: true } p
        ? texts["At least {0} characters, with an uppercase and a lowercase letter, a digit and a symbol.", p.RequiredLength]
        : texts["At least {0} characters.", users.Options.Password.RequiredLength];

    public async Task<IActionResult> OnGetAsync()
    {
        KeepTokenPrivate();
        var user = await CheckAsync();
        if (user is not null) Email = user.Email;
        return Page();
    }

    public async Task<IActionResult> OnPostAsync(CancellationToken ct)
    {
        KeepTokenPrivate();
        var user = await CheckAsync();
        if (user is null) return Page();
        Email = user.Email;

        if (string.IsNullOrEmpty(Password)) Errors.Add(texts["Enter a password."]);
        else if (Password != ConfirmPassword) Errors.Add(texts["The two passwords are not the same."]);
        if (Errors.Count > 0) return Page();

        // A forgot-password token was checked against its own provider above; the reset itself takes Identity's reset token.
        var resetToken = Reset ? await users.GeneratePasswordResetTokenAsync(user) : SetPasswordLinks.DecodeToken(Token)!;
        var result = await users.ResetPasswordAsync(user, resetToken, Password);
        if (!result.Succeeded)
        {
            if (result.Errors.Any(e => e.Code == nameof(IdentityErrorDescriber.InvalidToken))) Invalid = texts[ExpiredText];
            else Errors.AddRange(result.Errors.Select(Describe));
            return Page();
        }

        // The link came to the account's address: that address works.
        if (Reset && !user.EmailConfirmed)
        {
            user.EmailConfirmed = true;
            await users.UpdateAsync(user);
        }

        // The link is spent (the password changed the security stamp). Sign in, unless an admin locked the account.
        if (await users.IsLockedOutAsync(user)) return RedirectToPage("/Account/Login");
        await signIn.SignInAsync(user, isPersistent: false);
        var pending = await db.TenantMemberships.AnyAsync(m => m.UserId == user.Id && m.Status == MembershipStatus.Invited, ct);
        return pending ? RedirectToPage("/Account/Invitations") : LocalRedirect("/");
    }

    private const string ResetExpiredText = "This link has expired or was used already. Ask for a new one with \"Forgot your password?\" on the sign-in page.";
    private const string ExpiredText = "This link has expired, was used already, or a newer link replaced it. Ask your administrator for a new one.";

    /// <summary>The account, when the link can still set its password; otherwise null with <see cref="Invalid"/> set.</summary>
    private async Task<ApplicationUser?> CheckAsync()
    {
        var token = SetPasswordLinks.DecodeToken(Token);
        var user = string.IsNullOrWhiteSpace(UserId) || token is null ? null : await users.FindByIdAsync(UserId);
        if (user is null)
        {
            Invalid = texts["This link is not complete. Copy the whole link you were given."];
            return null;
        }
        if (Reset)
        {
            if (await users.VerifyUserTokenAsync(user, ForgotPasswordTokenProvider.ProviderName, ForgotPasswordTokenProvider.Purpose, token!))
                return user;
            Invalid = texts[ResetExpiredText];
            return null;
        }
        if (user.PasswordHash is not null)
        {
            Invalid = texts["This account has a password already. Sign in with it."];
            return null;
        }
        if (!await users.VerifyUserTokenAsync(user, users.Options.Tokens.PasswordResetTokenProvider,
                UserManager<ApplicationUser>.ResetPasswordTokenPurpose, token!))
        {
            Invalid = texts[ExpiredText];
            return null;
        }
        return user;
    }

    /// <summary>The token is in the URL: no Referer to other sites, and no copy in caches.</summary>
    private void KeepTokenPrivate()
    {
        Response.Headers["Referrer-Policy"] = "no-referrer";
        Response.Headers.CacheControl = "no-store";
    }

    /// <summary>Identity's password rules in the page's language; anything else as Identity says it.</summary>
    private string Describe(IdentityError error)
    {
        var options = users.Options.Password;
        return error.Code switch
        {
            nameof(IdentityErrorDescriber.PasswordTooShort) => texts["Use at least {0} characters.", options.RequiredLength],
            nameof(IdentityErrorDescriber.PasswordRequiresNonAlphanumeric) => texts["Use at least one symbol (such as ! or #)."],
            nameof(IdentityErrorDescriber.PasswordRequiresDigit) => texts["Use at least one digit (0-9)."],
            nameof(IdentityErrorDescriber.PasswordRequiresLower) => texts["Use at least one lowercase letter (a-z)."],
            nameof(IdentityErrorDescriber.PasswordRequiresUpper) => texts["Use at least one uppercase letter (A-Z)."],
            nameof(IdentityErrorDescriber.PasswordRequiresUniqueChars) => texts["Use at least {0} different characters.", options.RequiredUniqueChars],
            _ => error.Description,
        };
    }
}
