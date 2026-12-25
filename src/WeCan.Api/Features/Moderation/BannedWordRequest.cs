using System.Text.Json.Serialization;

namespace WeCan.Api.Features.Moderation;

/// <summary>A change of the banned word list.</summary>
/// <param name="Word">A word or short phrase with at least two letters, up to 60 characters.</param>
/// <param name="Language">en or ne. It only sorts the list: every entry applies to every text.</param>
/// <param name="Reason">Why, up to 500 characters. It is kept on record.</param>
[JsonUnmappedMemberHandling(JsonUnmappedMemberHandling.Disallow)]
public sealed record BannedWordRequest([property: JsonRequired] string Word, [property: JsonRequired] string Language,
    [property: JsonRequired] string Reason);
