using System.Security.Claims;
using Microsoft.AspNetCore.Authentication;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.RazorPages;
using Microsoft.Extensions.Localization;
using Microsoft.Extensions.Options;
using QRCoder;
using soft.square.net.WebApi.Identity.Server.Auth;
using soft.square.net.WebApi.Identity.Server.Data;

namespace soft.square.net.WebApi.Identity.Server.Pages.Account;

/// <summary>
/// Two-step sign-in with an authenticator app: turn it on (scan, then prove it with a code), new recovery codes, turn it
/// off. It uses the service's own sign-in cookie, so it is always the person themselves, and every change asks for the
/// password, so an unattended browser is not enough. A tenant that requires MFA sends people here before their first
/// token (<c>?required=true</c>).
/// </summary>
[Authorize]
public sealed class TwoFactorModel(UserManager<ApplicationUser> users, SignInManager<ApplicationUser> signIn,
    IOptions<IdentityServerOptions> options, IStringLocalizer<Program> texts) : PageModel
{
    public const int RecoveryCodes = 10;
    private const string Issuer = "Modular Identity";

    [BindProperty(SupportsGet = true)] public string? ReturnUrl { get; set; }
    [BindProperty(SupportsGet = true)] public bool Required { get; set; }
    [BindProperty] public string Password { get; set; } = "";
    [BindProperty] public string Code { get; set; } = "";

    public bool Enabled { get; private set; }
    public string SharedKey { get; private set; } = "";
    public string QrSvg { get; private set; } = "";
    public int CodesLeft { get; private set; }
    public IReadOnlyList<string> NewCodes { get; private set; } = [];
    public string? Error { get; private set; }
    public string? Back { get; private set; }

    public async Task<IActionResult> OnGetAsync()
    {
        if (await users.GetUserAsync(User) is not { } user) return Challenge();
        await ShowAsync(user);
        return Page();
    }

    public async Task<IActionResult> OnPostEnableAsync()
    {
        if (await users.GetUserAsync(User) is not { } user) return Challenge();
        if (await users.GetTwoFactorEnabledAsync(user)) return await OnGetAsync();
        if (!await PasswordIsRightAsync(user)) { await ShowAsync(user); return Page(); }

        var code = (Code ?? "").Replace(" ", "").Replace("-", "");
        if (code.Length == 0 || !await users.VerifyTwoFactorTokenAsync(user, users.Options.Tokens.AuthenticatorTokenProvider, code))
        {
            await users.AccessFailedAsync(user);
            Error = texts["That code is not right. Enter the code your authenticator app shows now."];
            await ShowAsync(user);
            return Page();
        }

        await users.SetTwoFactorEnabledAsync(user, true);
        NewCodes = [.. await users.GenerateNewTwoFactorRecoveryCodesAsync(user, RecoveryCodes) ?? []];
        // They have just shown the second factor: this browser's sign-in counts as two-step (amr "mfa").
        var persistent = (await HttpContext.AuthenticateAsync(IdentityConstants.ApplicationScheme)).Properties?.IsPersistent ?? false;
        await signIn.SignInWithClaimsAsync(user, persistent, [new Claim(IdentityClaims.Amr, "mfa")]);
        await ShowAsync(user);
        return Page();
    }

    public async Task<IActionResult> OnPostCodesAsync()
    {
        if (await users.GetUserAsync(User) is not { } user) return Challenge();
        if (await users.GetTwoFactorEnabledAsync(user) && await PasswordIsRightAsync(user))
            NewCodes = [.. await users.GenerateNewTwoFactorRecoveryCodesAsync(user, RecoveryCodes) ?? []];
        await ShowAsync(user);
        return Page();
    }

    public async Task<IActionResult> OnPostDisableAsync()
    {
        if (await users.GetUserAsync(User) is not { } user) return Challenge();
        if (await users.GetTwoFactorEnabledAsync(user) && await PasswordIsRightAsync(user))
        {
            await users.SetTwoFactorEnabledAsync(user, false);
            await users.ResetAuthenticatorKeyAsync(user); // the app's old entry stops working
            await users.GenerateNewTwoFactorRecoveryCodesAsync(user, 0);
            await signIn.RefreshSignInAsync(user);
        }
        await ShowAsync(user);
        return Page();
    }

    private async Task<bool> PasswordIsRightAsync(ApplicationUser user)
    {
        if (await users.IsLockedOutAsync(user)) Error = texts["The account is locked. Try again in a few minutes."];
        else if (string.IsNullOrEmpty(Password)) Error = texts["Enter your current password."];
        else if (!await users.CheckPasswordAsync(user, Password))
        {
            await users.AccessFailedAsync(user);
            Error = texts["The current password is not right."];
        }
        else await users.ResetAccessFailedCountAsync(user);
        return Error is null;
    }

    private async Task ShowAsync(ApplicationUser user)
    {
        Response.Headers.CacheControl = "no-store";
        Back = ReturnLinks.Safe(Url, options.Value, ReturnUrl);
        Enabled = await users.GetTwoFactorEnabledAsync(user);
        if (Enabled)
        {
            CodesLeft = await users.CountRecoveryCodesAsync(user);
            return;
        }

        var key = await users.GetAuthenticatorKeyAsync(user);
        if (string.IsNullOrEmpty(key))
        {
            await users.ResetAuthenticatorKeyAsync(user);
            key = await users.GetAuthenticatorKeyAsync(user);
            await signIn.RefreshSignInAsync(user); // the new key changed the security stamp: stay signed in
        }
        SharedKey = string.Join(' ', key!.Chunk(4).Select(c => new string(c))).ToLowerInvariant();
        var uri = $"otpauth://totp/{Uri.EscapeDataString(Issuer)}:{Uri.EscapeDataString(user.Email ?? user.Id)}"
            + $"?secret={key}&issuer={Uri.EscapeDataString(Issuer)}&digits=6";
        using var generator = new QRCodeGenerator();
        using var data = generator.CreateQrCode(uri, QRCodeGenerator.ECCLevel.M);
        using var svg = new SvgQRCode(data);
        QrSvg = svg.GetGraphic(4);
    }
}
