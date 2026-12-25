using WeCan.Application.Features.Staff.Accounts;

namespace WeCan.Api.Features.Staff.ListStaff;

/// <summary>The team.</summary>
/// <param name="Items">Open accounts by name, then closed ones.</param>
public sealed record StaffListResponse(IReadOnlyList<StaffMemberResponse> Items)
{
    internal static StaffListResponse From(IReadOnlyList<StaffMember> members) =>
        new([.. members.Select(StaffMemberResponse.From)]);
}
