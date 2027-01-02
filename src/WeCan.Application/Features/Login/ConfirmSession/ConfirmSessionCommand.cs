namespace WeCan.Application.Features.Login.ConfirmSession;

/// <summary>A step on the sign-in page opened to confirm who is using a session.</summary>
/// <param name="Confirmation">The value from the app's request. Anything malformed is answered as expired.</param>
/// <param name="CodeChallenge">The request's PKCE S256 challenge, which binds the code to the app.</param>
/// <param name="Proof">What the person brings, or null when the page is only opened.</param>
public sealed record ConfirmSessionCommand(string? Confirmation, string? CodeChallenge, ConfirmationProof? Proof)
{
    /// <summary>Keeps the secrets out of any log line that formats the command.</summary>
    public override string ToString() => nameof(ConfirmSessionCommand);
}

/// <summary>How a person proves who they are.</summary>
public abstract record ConfirmationProof
{
    private ConfirmationProof() { }

    /// <summary>An email address or phone number and a password.</summary>
    /// <param name="Login">The email address or phone number, as typed.</param>
    /// <param name="Value">The password. Never stored, logged or returned.</param>
    /// <param name="ClientAddress">The caller's network address, used only as a rate-limit partition.</param>
    public sealed record Password(string? Login, string? Value, string ClientAddress) : ConfirmationProof
    {
        /// <summary>Keeps the password out of any log line that formats the proof.</summary>
        public override string ToString() => nameof(Password);
    }

    /// <summary>A return from Google or Apple.</summary>
    /// <param name="Ticket">The ticket from the browser's cookie.</param>
    /// <param name="RequestBinding">The digest of the current authorization request.</param>
    public sealed record Provider(string Ticket, byte[] RequestBinding) : ConfirmationProof
    {
        /// <summary>Keeps the ticket out of any log line that formats the proof.</summary>
        public override string ToString() => nameof(Provider);
    }
}
