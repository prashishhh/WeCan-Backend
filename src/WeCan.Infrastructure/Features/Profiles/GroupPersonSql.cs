using Npgsql;
using WeCan.Application.Features.Media.Storage;
using WeCan.Application.Features.Profiles.GroupPeople;
using WeCan.Infrastructure.Features.Media;

namespace WeCan.Infrastructure.Features.Profiles;

/// <summary>Names a person in an activity, a community or another group, as <c>@user</c> may see them.</summary>
internal static class GroupPersonSql
{
    /// <summary>The columns <see cref="Read"/> expects, from <see cref="Joins"/>.</summary>
    public static string Columns(string id) =>
        $"{id}, n.display_name, CASE WHEN o.shown THEN u.username END, p.storage_key";

    /// <summary>
    /// The joins that name a person of a group. The username and photo are left out while the person does not appear in
    /// People for the viewer, so a group shows only the display name of somebody hidden.
    /// </summary>
    public static string Joins(string id) => $"""
        LEFT JOIN LATERAL (SELECT {id} = @user OR wecan.can_discover(@user, {id}) AS shown) o ON true
        LEFT JOIN wecan.users u ON u.id = {id}
        LEFT JOIN wecan.user_profiles n ON n.user_id = {id}
        LEFT JOIN LATERAL ({ShownPhoto.MainOf(id)}) p ON o.shown
        """;

    /// <summary>Reads a person whose columns start at the given one.</summary>
    public static GroupPerson Read(NpgsqlDataReader reader, int start, IPhotoStorage storage) => new(
        reader.GetGuid(start), reader.GetString(start + 1),
        reader.IsDBNull(start + 2) ? null : reader.GetString(start + 2), ShownPhoto.Read(reader, start + 3, storage));
}
