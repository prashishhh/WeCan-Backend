using Microsoft.AspNetCore.Mvc;

namespace WeCan.Api.Features.Users.AccountPage;

/// <summary>How a person proves who they are on the account page.</summary>
public sealed class ProveAccountForm
{
    /// <summary>The account's verified email address or phone number, as typed.</summary>
    [FromForm(Name = "login")]
    public string? Login { get; init; }

    /// <summary>The account password. Never logged, stored or written back into the page.</summary>
    [FromForm(Name = "password")]
    public string? Password { get; init; }

    /// <summary>The provider button, google or apple, sent from a form of its own.</summary>
    [FromForm(Name = "provider")]
    public string? Provider { get; init; }
}

/// <summary>The code that was sent to the account's own email address or phone.</summary>
public sealed class AccountCodeForm
{
    /// <summary>The request the code belongs to.</summary>
    [FromForm(Name = "request")]
    public Guid CodeId { get; init; }

    /// <summary>The six digits.</summary>
    [FromForm(Name = "code")]
    public string? Code { get; init; }
}

/// <summary>A step on the open account page.</summary>
public sealed class AccountStepForm
{
    /// <summary>The single-use proof that the page wrote into the form.</summary>
    [FromForm(Name = "visit")]
    public string? Visit { get; init; }

    /// <summary>For a deletion: yes when the person ticked that they understand.</summary>
    [FromForm(Name = "confirm")]
    public string? Confirm { get; init; }

    /// <summary>For an appeal: what the person wrote.</summary>
    [FromForm(Name = "text")]
    public string? Text { get; init; }
}
