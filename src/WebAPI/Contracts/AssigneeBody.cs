namespace CompanyScorecard.WebAPI.Contracts;

/// <summary><c>contracts/openapi.json</c> → <c>Assignee</c>: yalnız kimlik ve ad (e-posta yok, KVKK).</summary>
public sealed class AssigneeBody
{
    public required Guid Id { get; init; }

    public required string Name { get; init; }
}
