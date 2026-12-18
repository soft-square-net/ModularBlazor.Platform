using Microsoft.AspNetCore.Identity;
using Microsoft.Extensions.Localization;

namespace soft.square.net.WebApi.Identity.Server.Pages.Account;

/// <summary>Identity's password rules in the page's language, for the pages that set a password.</summary>
internal static class PasswordTexts
{
    /// <summary>The password rules, shown under the field.</summary>
    public static string Hint(PasswordOptions p, IStringLocalizer texts) =>
        p is { RequireDigit: true, RequireLowercase: true, RequireUppercase: true, RequireNonAlphanumeric: true }
            ? texts["At least {0} characters, with an uppercase and a lowercase letter, a digit and a symbol.", p.RequiredLength]
            : texts["At least {0} characters.", p.RequiredLength];

    public static string Describe(IdentityError error, PasswordOptions p, IStringLocalizer texts) => error.Code switch
    {
        nameof(IdentityErrorDescriber.PasswordTooShort) => texts["Use at least {0} characters.", p.RequiredLength],
        nameof(IdentityErrorDescriber.PasswordRequiresNonAlphanumeric) => texts["Use at least one symbol (such as ! or #)."],
        nameof(IdentityErrorDescriber.PasswordRequiresDigit) => texts["Use at least one digit (0-9)."],
        nameof(IdentityErrorDescriber.PasswordRequiresLower) => texts["Use at least one lowercase letter (a-z)."],
        nameof(IdentityErrorDescriber.PasswordRequiresUpper) => texts["Use at least one uppercase letter (A-Z)."],
        nameof(IdentityErrorDescriber.PasswordRequiresUniqueChars) => texts["Use at least {0} different characters.", p.RequiredUniqueChars],
        _ => error.Description,
    };
}
