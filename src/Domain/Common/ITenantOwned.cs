namespace CompanyScorecard.Domain.Common;

/// <summary>Kiracıya (kuruma) ait varlık; global query filter bu arayüzle süzer.</summary>
public interface ITenantOwned
{
    Guid OrganizationId { get; }
}
