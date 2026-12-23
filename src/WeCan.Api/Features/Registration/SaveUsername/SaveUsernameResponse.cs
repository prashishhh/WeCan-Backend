namespace WeCan.Api.Features.Registration.SaveUsername;

/// <summary>The normalized candidate saved on the draft. Final assignment occurs at completion.</summary>
public sealed record SaveUsernameResponse(string Username, string NextStep);
