using CompanyScorecard.Application.Features.Jobs.Commands.CreateDirectJob;

namespace CompanyScorecard.WebAPI.Contracts;

/// <summary>
/// <c>contracts/openapi.json</c> → <c>CreatedDirectJob</c> (spec 0036 Req 8): açılan işin kimliği, numarası ve dönem
/// sırasıyla ilk gelir planı satırının kimliği (önyüz o satırın panelini açar).
/// </summary>
public sealed class CreatedDirectJobBody
{
    public required Guid Id { get; init; }

    /// <summary>İŞ-NNN</summary>
    public required string Number { get; init; }

    public required Guid FirstLineId { get; init; }

    public static CreatedDirectJobBody From(CreatedDirectJobResponse job) =>
        new()
        {
            Id = job.Id,
            Number = job.Number,
            FirstLineId = job.FirstLineId,
        };
}
