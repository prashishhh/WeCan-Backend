namespace WeCan.Application.Features.Staff.CloseStaffAccount;

/// <summary>The outcome of closing a staff account. Contains no HTTP types.</summary>
public abstract record CloseStaffAccountResult
{
    private CloseStaffAccountResult() { }

    /// <summary>The account is closed and signed out everywhere.</summary>
    public sealed record Closed : CloseStaffAccountResult;

    /// <summary>A field is missing or not usable.</summary>
    public sealed record Invalid(string Field) : CloseStaffAccountResult;

    /// <summary>Managers cannot close their own account, so the team always keeps one.</summary>
    public sealed record Oneself : CloseStaffAccountResult;

    /// <summary>There is no such open account.</summary>
    public sealed record NotFound : CloseStaffAccountResult;

    /// <summary>The last code from the authenticator app is too old for this.</summary>
    public sealed record ConfirmationRequired : CloseStaffAccountResult;

    /// <summary>The caller is not a manager.</summary>
    public sealed record Forbidden : CloseStaffAccountResult;
}
