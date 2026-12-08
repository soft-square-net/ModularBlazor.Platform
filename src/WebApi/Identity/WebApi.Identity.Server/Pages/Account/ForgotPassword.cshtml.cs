using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.RazorPages;
using soft.square.net.WebApi.Identity.Server.Admin;
using soft.square.net.WebApi.Identity.Server.Data;
using soft.square.net.WebApi.Identity.Server.Mail;

namespace soft.square.net.WebApi.Identity.Server.Pages.Account;

/// <summary>
/// "Forgot your password?": emails a link to choose a new one (<see cref="SetPasswordLinks.ForForgottenPasswordAsync"/>).
/// The answer is the same whether or not the address has an account, so the page does not tell who has one. One
/// message per address every few minutes at most. Without a mail server the page says to ask an administrator.
/// </summary>
public sealed class ForgotPasswordModel(UserManager<ApplicationUser> users, SetPasswordLinks links, IdentityMail mail,
    Microsoft.Extensions.Options.IOptions<IdentityServerOptions> options, TimeProvider time) : PageModel
{
    private static readonly TimeSpan Interval = TimeSpan.FromMinutes(2);

    [BindProperty(SupportsGet = true)] public string Email { get; set; } = "";

    /// <summary>The request was taken: the page shows "check your inbox" instead of the form.</summary>
    public bool Sent { get; private set; }

    public bool MailEnabled => mail.IsEnabled;

    public void OnGet() { }

    public async Task<IActionResult> OnPostAsync(CancellationToken ct)
    {
        if (!MailEnabled || string.IsNullOrWhiteSpace(Email) || !Email.Contains('@')) return Page();
        Email = Email.Trim();
        Sent = true;

        var user = await users.FindByEmailAsync(Email);
        if (user?.Email is null || await users.IsLockedOutAsync(user)) return Page();
        if (await mail.SentRecentlyAsync(user.Email, MailKinds.ResetPassword, time.GetUtcNow() - Interval, ct)) return Page();

        var link = await links.ForForgottenPasswordAsync(user, Request);
        await mail.ResetPasswordAsync(user, link.Url, options.Value.ForgotPasswordLinkLifetime, ct);
        return Page();
    }
}
