using System.Diagnostics.CodeAnalysis;
using CompanyScorecard.Application.Common.Errors;
using CompanyScorecard.Application.Common.Security;
using CompanyScorecard.Domain.Common;
using CompanyScorecard.Domain.Jobs;
using NArchitecture.Core.Application.Rules;
using NArchitecture.Core.CrossCuttingConcerns.Exception.Types;

namespace CompanyScorecard.Application.Features.Jobs.Rules;

/// <summary>Jobs modülünün kuralları (spec 0011): oturum, bulunamadı ve dağıtım girdileri.</summary>
public sealed class JobBusinessRules(ITenantContext tenantContext) : BaseBusinessRules
{
    /// <summary>Alan adları (istekteki <c>installments</c>, <c>startPeriod</c>).</summary>
    public const string InstallmentsField = "Installments";

    public const string StartPeriodField = "StartPeriod";

    public const string InstallmentsRangeMessage = "Taksit sayısı 2 ile 12 arasında olmalı.";

    public const string InstallmentMinimumMessage = "Her taksit en az ₺0,01 olmalı.";

    public const string StartBeforeWinMonthMessage =
        "Başlangıç dönemi kazanma ayından önce olamaz.";

    public const string StartTooFarAheadMessage = "Başlangıç dönemi en fazla 12 ay ileri olabilir.";

    /// <summary>Kurum ve kullanıcı yalnız oturumdan gelir (yasak 6); oturum yoksa 401.</summary>
    public (Guid OrganizationId, Guid UserId) EnsureSession()
    {
        if (
            tenantContext.OrganizationId is not { } organizationId
            || tenantContext.UserId is not { } userId
        )
        {
            throw new UnauthenticatedException();
        }

        return (organizationId, userId);
    }

    /// <summary>Kayıt yok ya da başka kurumun: ikisi aynı yanıttır (varlık sızdırılmaz).</summary>
    public T EnsureFound<T>([NotNull] T? entity)
        where T : class => entity ?? throw new NotFoundException("Kayıt bulunamadı.");

    /// <summary>
    /// Dağıtım girdileri (spec 0011 Req 4, 5): kurala uymayan her alan için Türkçe alan hatası
    /// (<c>installments</c>, <c>startPeriod</c>); uygunsa plan (Σ = sözleşme tutarı).
    /// </summary>
    public AllocationPlan EnsureAllocation(
        decimal contractAmount,
        AllocationTemplate template,
        int? installments,
        Period startPeriod,
        DateOnly wonDate
    )
    {
        var plan = Allocation.Plan(contractAmount, template, installments, startPeriod, wonDate);
        if (plan.IsValid)
        {
            return plan;
        }

        throw new ValidationException([
            .. plan
                .Errors.Select(error =>
                    error switch
                    {
                        AllocationError.InstallmentsOutOfRange => (
                            InstallmentsField,
                            InstallmentsRangeMessage
                        ),
                        AllocationError.InstallmentBelowMinimum => (
                            InstallmentsField,
                            InstallmentMinimumMessage
                        ),
                        AllocationError.StartBeforeWinMonth => (
                            StartPeriodField,
                            StartBeforeWinMonthMessage
                        ),
                        _ => (StartPeriodField, StartTooFarAheadMessage),
                    }
                )
                .GroupBy(e => e.Item1, StringComparer.Ordinal)
                .Select(g => new ValidationExceptionModel
                {
                    Property = g.Key,
                    Errors = [.. g.Select(e => e.Item2)],
                }),
        ]);
    }
}
