using System.Text.Json.Serialization;
using CompanyScorecard.Application.Features.Users;
using CompanyScorecard.Domain.Users;

namespace CompanyScorecard.WebAPI.Contracts;

/// <summary>Liste satırının durumu; JSON'da küçük harfli dize.</summary>
[JsonConverter(typeof(JsonStringEnumConverter<UserStatusName>))]
public enum UserStatusName
{
    [JsonStringEnumMemberName("active")]
    Active,

    [JsonStringEnumMemberName("pending")]
    Pending,

    [JsonStringEnumMemberName("expired")]
    Expired,

    [JsonStringEnumMemberName("inactive")]
    Inactive,
}

public static class RoleNames
{
    public static RoleName From(UserRole role) =>
        role switch
        {
            UserRole.Owner => RoleName.Owner,
            UserRole.Sales => RoleName.Sales,
            UserRole.Finance => RoleName.Finance,
            _ => RoleName.Viewer,
        };

    public static UserRole To(RoleName role) =>
        role switch
        {
            RoleName.Owner => UserRole.Owner,
            RoleName.Sales => UserRole.Sales,
            RoleName.Finance => UserRole.Finance,
            _ => UserRole.Viewer,
        };
}

/// <summary><c>contracts/openapi.json</c> → <c>UserListItem</c> (spec 0024 Req 2).</summary>
public sealed class UserListItemBody
{
    public required Guid Id { get; init; }

    /// <summary>Satır bir davet mi (kullanıcı değil).</summary>
    public required bool IsInvitation { get; init; }

    public required string FullName { get; init; }

    public required string Email { get; init; }

    public required RoleName Role { get; init; }

    public required UserStatusName Status { get; init; }

    /// <summary>Yalnız davette: bağlantının son geçerlilik anı.</summary>
    public DateTimeOffset? ExpiresAt { get; init; }

    /// <summary>Oturumdaki kişi.</summary>
    public required bool IsSelf { get; init; }

    public required uint Version { get; init; }

    public static UserListItemBody From(UserListItem item) =>
        new()
        {
            Id = item.Id,
            IsInvitation = item.IsInvitation,
            FullName = item.FullName,
            Email = item.Email,
            Role = RoleNames.From(item.Role),
            Status = item.Status switch
            {
                UserListStatus.Active => UserStatusName.Active,
                UserListStatus.Pending => UserStatusName.Pending,
                UserListStatus.Expired => UserStatusName.Expired,
                _ => UserStatusName.Inactive,
            },
            ExpiresAt = item.ExpiresAt,
            IsSelf = item.IsSelf,
            Version = item.Version,
        };
}

/// <summary><c>contracts/openapi.json</c> → <c>UserList</c>.</summary>
public sealed class UserListBody
{
    public required IReadOnlyList<UserListItemBody> Users { get; init; }
}

/// <summary><c>contracts/openapi.json</c> → <c>InviteUserRequest</c>.</summary>
public sealed class InviteUserRequest
{
    public string? FullName { get; init; }

    public string? Email { get; init; }

    public required RoleName Role { get; init; }
}

/// <summary><c>contracts/openapi.json</c> → <c>InvitationLink</c>: bağlantı yalnız bu yanıtta (spec 0024 Req 3).</summary>
public sealed class InvitationLinkBody
{
    public required Guid InvitationId { get; init; }

    /// <summary>Tek kullanımlık bağlantı değeri; önyüz <c>/davet#&lt;token&gt;</c> adresini kurar.</summary>
    public required string Token { get; init; }

    public required DateTimeOffset ExpiresAt { get; init; }

    public static InvitationLinkBody From(InvitationLinkResponse r) =>
        new()
        {
            InvitationId = r.InvitationId,
            Token = r.Token,
            ExpiresAt = r.ExpiresAt,
        };
}

/// <summary><c>contracts/openapi.json</c> → <c>VersionRequest</c>: iyimser kilit sürümü.</summary>
public sealed class VersionRequest
{
    public required uint Version { get; init; }
}

/// <summary><c>contracts/openapi.json</c> → <c>ChangeUserRoleRequest</c>.</summary>
public sealed class ChangeUserRoleRequest
{
    public required RoleName Role { get; init; }

    public required uint Version { get; init; }
}
