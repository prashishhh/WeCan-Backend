namespace WeCan.Api.Features.Profiles;

/// <summary>One value on a list.</summary>
/// <param name="Code">The stable code a profile stores.</param>
/// <param name="Name">The English name.</param>
/// <param name="NameNe">The Nepali name.</param>
public sealed record ChoiceResponse(string Code, string Name, string NameNe);
