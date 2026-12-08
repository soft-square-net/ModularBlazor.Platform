namespace soft.square.net.WebApi.Contracts.Providers;

/// <summary>
/// A provider (<see cref="ModuleProvider"/>) could not do its work and says why in words for people, e.g. a publish check
/// that could not reach a module it needs: <c>throw new ProviderProblemException("DynamicFields could not be reached to
/// render the post.")</c>. The message becomes the answer's <see cref="ProviderAnswer{T}.Problem"/>, which the desk shows,
/// whether the provider was asked in process or over HTTP (it is then the <c>detail</c> of a 503 ProblemDetails).
/// <para>
/// Write the message in the caller's language (the provider runs in the caller's culture) and keep internals out of it:
/// no stack, no connection strings, no exception dumps. Any other exception a provider throws is never shown; the answer
/// then only says that it failed, and the exception is logged.
/// </para>
/// </summary>
public sealed class ProviderProblemException : Exception
{
    /// <summary>The longest message shown; a longer one is cut.</summary>
    public const int MaxMessageLength = 500;

    /// <param name="message">Why the provider could not answer, for people. Required.</param>
    /// <param name="innerException">The cause, for the log only (never shown).</param>
    public ProviderProblemException(string message, Exception? innerException = null)
        : base(Shown(message ?? throw new ArgumentNullException(nameof(message))), innerException)
    {
        if (string.IsNullOrWhiteSpace(message)) throw new ArgumentException("Say why the provider could not answer.", nameof(message));
    }

    /// <summary><paramref name="text"/> trimmed and cut to <see cref="MaxMessageLength"/> characters.</summary>
    public static string Shown(string text)
    {
        var trimmed = text.Trim();
        return trimmed.Length <= MaxMessageLength ? trimmed : string.Concat(trimmed.AsSpan(0, MaxMessageLength - 1), "…");
    }
}
