using soft.square.net.WebApi.Identity.Server.Admin;

namespace soft.square.net.WebApi.Identity.Server.Account;

/// <summary>What a profile value may look like, for the account API and the admin APIs alike. "" means "clear".</summary>
internal static class ProfileRules
{
    public const int MaxName = 100;
    public const int MaxJobTitle = 100;
    public const int MaxPhone = 32;

    public static string? Name(string value)
    {
        var name = Text(value, "displayName", MaxName);
        // An address is never shown as a name (Memberships.NameOf), so one saved as a name would hide the member.
        if (name is not null && name.Contains('@')) throw Invalid("displayName", "A display name can't contain '@'.");
        return name;
    }

    public static string? JobTitle(string value) => Text(value, "jobTitle", MaxJobTitle);

    public static string? Phone(string value)
    {
        var phone = Text(value, "phoneNumber", MaxPhone);
        if (phone is null) return null;
        if (phone.Count(char.IsDigit) < 3 || !phone.All(c => char.IsAsciiDigit(c) || c is ' ' or '+' or '-' or '(' or ')' or '.'))
            throw Invalid("phoneNumber", "Write the phone number with digits (0-9), spaces and + - ( ) . only.");
        return phone;
    }

    private static string? Text(string value, string field, int max)
    {
        var text = value.Trim();
        if (text.Length == 0) return null;
        if (text.Length > max) throw Invalid(field, $"At most {max} characters.");
        // No control characters, and none of the marks that reorder the text around a name.
        if (text.Any(c => char.IsControl(c) || c is >= '\u202A' and <= '\u202E' or >= '\u2066' and <= '\u2069'))
            throw Invalid(field, "The text has characters that are not allowed.");
        return text;
    }

    private static MembershipException Invalid(string field, string message) => new(StatusCodes.Status400BadRequest, field, message);
}
