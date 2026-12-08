namespace soft.square.net.WebApi.Identity.Server.Mail;

/// <summary>The kinds of email the identity service sends (<see cref="Data.MailOutboxMessage.Kind"/>).</summary>
public static class MailKinds
{
    /// <summary>A new account's set-password link (an invitation that created the account, or a fresh link from an admin).</summary>
    public const string SetPassword = "set-password";
    /// <summary>An existing account invited into one more tenant.</summary>
    public const string Invitation = "invitation";
    /// <summary>A forgot-password link the user asked for.</summary>
    public const string ResetPassword = "reset-password";
}
