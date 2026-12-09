using CompanyScorecard.Domain.Common;

namespace CompanyScorecard.Domain.Jobs;

/// <summary>Dağıtım girdisinin neden kabul edilmediği (alan mesajı seçimi için; değer içermez).</summary>
public enum AllocationError
{
    /// <summary>Eşit taksitte taksit sayısı yok ya da 2–12 dışında.</summary>
    InstallmentsOutOfRange = 1,

    /// <summary>Bir taksit ₺0,01'den küçük kalıyor.</summary>
    InstallmentBelowMinimum,

    /// <summary>Başlangıç dönemi kazanma ayından önce.</summary>
    StartBeforeWinMonth,

    /// <summary>Başlangıç dönemi kazanma ayından 12 aydan fazla ileri.</summary>
    StartTooFarAhead,
}

/// <summary>Planın bir satırı: dönem ve kuruşlu tutar.</summary>
public sealed record AllocationLine(Period Period, decimal Amount);

/// <summary>
/// Dağıtım sonucu: hata yoksa satırlar (Σ = sözleşme tutarı), varsa yalnız hatalar (satır yok).
/// </summary>
public sealed record AllocationPlan(
    IReadOnlyList<AllocationLine> Lines,
    IReadOnlyList<AllocationError> Errors
)
{
    public bool IsValid => Errors.Count == 0;

    public decimal Total => Lines.Sum(l => l.Amount);
}

/// <summary>
/// Saf dağıtım (spec 0011 Req 4, 5, 8; BR-6; plan R1). Tek seferlik: başlangıç döneminde tutarın tamamı
/// tek satır. N eşit aylık taksit (N 2–12): ilk N−1 taksit tutar/N'nin kuruşa <c>AwayFromZero</c>
/// yuvarlanmışı, son taksit tutardan ilk N−1'in toplamı çıkarılarak (kuruş farkı son taksitte); her taksit
/// en az ₺0,01. Satırlar başlangıç döneminden ardışık aylara düşer (gün değil <see cref="Period"/>
/// üzerinden). Başlangıç dönemi kazanma ayından önce olamaz, en fazla 12 ay ileri olabilir. Değişmez:
/// üretilen her planda Σ satır = sözleşme tutarı.
/// </summary>
public static class Allocation
{
    public const int MinInstallments = 2;
    public const int MaxInstallments = 12;
    public const int MaxStartMonthsAhead = 12;
    public const decimal MinimumInstallment = 0.01m;

    /// <summary>Varsayılan başlangıç dönemi: kazanma tarihinin ayı.</summary>
    public static Period DefaultStartPeriod(DateOnly wonDate) => Period.FromDate(wonDate);

    /// <summary>Şablonun satır sayısı: tek seferlikte 1, eşit taksitte N.</summary>
    public static int LineCount(AllocationTemplate template, int? installments) =>
        template == AllocationTemplate.OneTime ? 1 : installments ?? 0;

    /// <summary>
    /// Girdileri doğrular ve planı üretir. <paramref name="installments"/> tek seferlikte dikkate alınmaz.
    /// <paramref name="contractAmount"/> 0'dan büyük ve en çok 2 ondalık olmalı (aksi programlama hatası).
    /// </summary>
    public static AllocationPlan Plan(
        decimal contractAmount,
        AllocationTemplate template,
        int? installments,
        Period startPeriod,
        DateOnly wonDate
    )
    {
        if (contractAmount <= 0m || decimal.Round(contractAmount, 2) != contractAmount)
        {
            throw new ArgumentOutOfRangeException(
                nameof(contractAmount),
                "Sözleşme tutarı 0'dan büyük ve en çok 2 ondalık olmalı."
            );
        }

        if (!Enum.IsDefined(template))
        {
            throw new ArgumentOutOfRangeException(nameof(template), "Dağıtım şablonu geçersiz.");
        }

        var errors = new List<AllocationError>();
        decimal[] amounts = [];
        if (template == AllocationTemplate.OneTime)
        {
            amounts = [contractAmount];
        }
        else if (installments is not { } count || count is < MinInstallments or > MaxInstallments)
        {
            errors.Add(AllocationError.InstallmentsOutOfRange);
        }
        else
        {
            amounts = EqualInstallments(contractAmount, count);
            if (amounts.Any(a => a < MinimumInstallment))
            {
                errors.Add(AllocationError.InstallmentBelowMinimum);
            }
        }

        var winMonth = Period.FromDate(wonDate);
        if (startPeriod < winMonth)
        {
            errors.Add(AllocationError.StartBeforeWinMonth);
        }
        else if (startPeriod > winMonth.AddMonths(MaxStartMonthsAhead))
        {
            errors.Add(AllocationError.StartTooFarAhead);
        }

        if (errors.Count > 0)
        {
            return new AllocationPlan([], errors);
        }

        var lines = amounts
            .Select((amount, index) => new AllocationLine(startPeriod.AddMonths(index), amount))
            .ToList();
        if (lines.Sum(l => l.Amount) != contractAmount)
        {
            // Değişmez 2 (BR-6): eşitliği bozan plan üretilmez.
            throw new InvalidOperationException("Satır toplamı sözleşme tutarına eşit değil.");
        }

        return new AllocationPlan(lines, []);
    }

    private static decimal[] EqualInstallments(decimal amount, int count)
    {
        var share = Math.Round(amount / count, 2, MidpointRounding.AwayFromZero);
        var result = new decimal[count];
        for (var i = 0; i < count - 1; i++)
        {
            result[i] = share;
        }

        result[count - 1] = amount - (share * (count - 1));
        return result;
    }
}
