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

    /// <summary>Aylık tekrarlıda ay sayısı yok ya da 2–24 dışında (spec 0032 Req 3).</summary>
    MonthsOutOfRange,

    /// <summary>Elle şablonda satır sayısı 1–24 dışında (spec 0032 Req 4).</summary>
    LineCountOutOfRange,

    /// <summary>Elle satırın dönemi yok (Req 5).</summary>
    LinePeriodMissing,

    /// <summary>Elle satırın dönemi kazanma ayından önce.</summary>
    LinePeriodBeforeWinMonth,

    /// <summary>Elle satırın dönemi kazanma ayından 23 aydan fazla ileri.</summary>
    LinePeriodTooFarAhead,

    /// <summary>Dönem birden çok elle satırda (tekrarlanan her satırda raporlanır).</summary>
    DuplicatePeriod,

    /// <summary>Elle satırın tutarı yok ya da ₺0,01'den küçük.</summary>
    LineAmountBelowMinimum,

    /// <summary>Elle satırın tutarı 2'den fazla ondalık.</summary>
    LineAmountScale,

    /// <summary>Elle satırların toplamı sözleşme tutarına eşit değil (Req 6; otomatik düzeltme yok).</summary>
    TotalMismatch,
}

/// <summary>Bir hata ve (elle satır hatasında) satırın istekteki sırası, 0'dan.</summary>
public sealed record AllocationIssue(AllocationError Error, int? LineIndex = null);

/// <summary>Elle şablonun girilen satırı: dönem ve tutar; boş ya da okunamayan değer <c>null</c>.</summary>
public sealed record ManualLineInput(Period? Period, decimal? Amount);

/// <summary>
/// Dağıtım girdisi (spec 0032, plan): şablon; eşit taksitte taksit, aylık tekrarlıda ay sayısı
/// (<see cref="Count"/>; süresizde dikkate alınmaz); başlangıç dönemi (elle şablonda dikkate alınmaz); elle
/// şablonda satırlar (diğerlerinde dikkate alınmaz). Spec 0033: <see cref="CurrentMonth"/> kurumun saat dilimine
/// göre bu ay — yalnız süresiz aylık tekrarlıda zorunlu (ilk planın son ayı), diğerlerinde dikkate alınmaz.
/// </summary>
public sealed record AllocationInput(
    AllocationTemplate Template,
    int? Count,
    Period? StartPeriod,
    IReadOnlyList<ManualLineInput>? Lines = null,
    Period? CurrentMonth = null
);

/// <summary>Planın bir satırı: dönem ve kuruşlu tutar.</summary>
public sealed record AllocationLine(Period Period, decimal Amount);

/// <summary>
/// Dağıtım sonucu: hata yoksa satırlar (Σ = <see cref="ContractAmount"/>), varsa yalnız hatalar (satır yok).
/// Sözleşme tutarı aylık tekrarlıda teklif tutarı × ay sayısı, diğer şablonlarda teklif tutarıdır.
/// <see cref="EnteredLines"/> ve <see cref="EnteredTotal"/> elle şablonun önizlemesi içindir (spec 0032
/// Req 6, plan R3): plan geçersizken de hatasız satırlar (dönem sırasıyla) ve geçerli tutarların toplamı
/// (geçersiz ya da boş tutar 0 sayılır); diğer şablonlarda <see cref="Lines"/> ve <see cref="Total"/>.
/// </summary>
public sealed record AllocationPlan(
    decimal ContractAmount,
    IReadOnlyList<AllocationLine> Lines,
    IReadOnlyList<AllocationIssue> Issues
)
{
    public bool IsValid => Issues.Count == 0;

    /// <summary>Hata türleri, bulunma sırasıyla (satır indeksi olmadan).</summary>
    public IReadOnlyList<AllocationError> Errors => [.. Issues.Select(i => i.Error)];

    public decimal Total => Lines.Sum(l => l.Amount);

    public IReadOnlyList<AllocationLine> EnteredLines { get; init; } = Lines;

    public decimal EnteredTotal { get; init; } = Lines.Sum(l => l.Amount);

    /// <summary>Sözleşme tutarı − girilen toplam: kalan &gt; 0, fazla &lt; 0.</summary>
    public decimal Difference => ContractAmount - EnteredTotal;
}

/// <summary>
/// Saf dağıtım (spec 0011 Req 4, 5, 8; spec 0032 Req 2–6, 9; BR-6; plan R1). Tek seferlik: başlangıç
/// döneminde tutarın tamamı tek satır. N eşit aylık taksit (N 2–12): ilk N−1 taksit tutar/N'nin kuruşa
/// <c>AwayFromZero</c> yuvarlanmışı, son taksit tutardan ilk N−1'in toplamı çıkarılarak (kuruş farkı son
/// taksitte); her taksit en az ₺0,01. Aylık tekrarlı (2–24 ay): her satır tam teklif tutarı (aylık bedel),
/// sözleşme tutarı = tutar × ay (çarpım tam, yuvarlama yok). Bu üçünde satırlar başlangıç döneminden ardışık
/// aylara düşer (gün değil <see cref="Period"/> üzerinden); başlangıç dönemi kazanma ayından önce olamaz, en
/// fazla 12 ay ileri olabilir. Elle (1–24 satır): her dönem kazanma ayı ile +23 ay arası ve tekil, her tutar
/// en az ₺0,01 ve en çok 2 ondalık, Σ tutar sözleşme tutarına tam eşit (otomatik düzeltme yok); satırlar
/// dönem sırasına dizilir. Süresiz aylık tekrarlı (spec 0033 Req 3): başlangıç döneminden ardışık aylara, her biri
/// tam teklif tutarı; son satırın dönemi başlangıç + 11 ile kurumun bu ayı + 11'in büyüğü (ay sayısı dikkate
/// alınmaz); sözleşme tutarı = tutar × satır sayısı. Değişmez: üretilen her planda Σ satır = sözleşme tutarı.
/// </summary>
public static class Allocation
{
    public const int MinInstallments = 2;
    public const int MaxInstallments = 12;
    public const int MaxStartMonthsAhead = 12;
    public const decimal MinimumInstallment = 0.01m;

    /// <summary>Aylık tekrarlıda ay sayısı sınırları (spec 0032 Req 3).</summary>
    public const int MinMonths = 2;

    public const int MaxMonths = 24;

    /// <summary>
    /// Süresiz planın ufku (spec 0033 Req 3, 4; BR-14): plan kurumun bu ayının 11 ay sonrasına kadar her ayı kapsar;
    /// ilk plan başlangıçtan en az 12 aydır.
    /// </summary>
    public const int OpenEndedHorizonMonths = 11;

    /// <summary>Elle şablonda satır sayısı sınırları ve dönemin kazanma ayından en fazla uzaklığı (Req 4, 5).</summary>
    public const int MinManualLines = 1;

    public const int MaxManualLines = 24;

    public const int MaxManualMonthsAhead = 23;

    /// <summary>
    /// Bundan fazla elle satırda satırlar tek tek doğrulanmaz, yalnız satır sayısı hatası döner (review round 1
    /// L-2): sınırın belirgin üstündeki bir gövde ayrıştırılmaz ve satır başına hata yansıtılmaz.
    /// </summary>
    public const int MaxValidatedManualLines = 100;

    /// <summary>Varsayılan başlangıç dönemi: kazanma tarihinin ayı.</summary>
    public static Period DefaultStartPeriod(DateOnly wonDate) => Period.FromDate(wonDate);

    /// <summary>Şablonun satır sayısı: tek seferlikte 1, eşit taksitte N.</summary>
    public static int LineCount(AllocationTemplate template, int? installments) =>
        template == AllocationTemplate.OneTime ? 1 : installments ?? 0;

    /// <summary>
    /// Tek seferlik ve eşit taksit (spec 0011) için kısa yol: <see cref="Plan(decimal, AllocationInput, DateOnly)"/>.
    /// </summary>
    public static AllocationPlan Plan(
        decimal contractAmount,
        AllocationTemplate template,
        int? installments,
        Period startPeriod,
        DateOnly wonDate
    ) => Plan(contractAmount, new AllocationInput(template, installments, startPeriod), wonDate);

    /// <summary>
    /// Girdileri doğrular ve planı üretir. <paramref name="quoteAmount"/> teklifin geçerli tutarıdır: 0'dan
    /// büyük ve en çok 2 ondalık olmalı (aksi programlama hatası). Elle şablon dışında başlangıç dönemi
    /// zorunludur (aksi programlama hatası).
    /// </summary>
    public static AllocationPlan Plan(decimal quoteAmount, AllocationInput input, DateOnly wonDate)
    {
        ArgumentNullException.ThrowIfNull(input);
        if (quoteAmount <= 0m || decimal.Round(quoteAmount, 2) != quoteAmount)
        {
            throw new ArgumentOutOfRangeException(
                nameof(quoteAmount),
                "Sözleşme tutarı 0'dan büyük ve en çok 2 ondalık olmalı."
            );
        }

        if (!Enum.IsDefined(input.Template))
        {
            throw new ArgumentOutOfRangeException(nameof(input), "Dağıtım şablonu geçersiz.");
        }

        var winMonth = Period.FromDate(wonDate);
        if (input.Template == AllocationTemplate.Manual)
        {
            return Manual(quoteAmount, input.Lines ?? [], winMonth);
        }

        if (input.StartPeriod is not { } startPeriod)
        {
            throw new ArgumentException("Başlangıç dönemi zorunludur.", nameof(input));
        }

        var errors = new List<AllocationIssue>();
        decimal[] amounts = [];
        var contractAmount = quoteAmount;
        switch (input.Template)
        {
            case AllocationTemplate.OneTime:
                amounts = [quoteAmount];
                break;
            case AllocationTemplate.Recurring:
                if (input.Count is not { } months || months is < MinMonths or > MaxMonths)
                {
                    errors.Add(new AllocationIssue(AllocationError.MonthsOutOfRange));
                }
                else
                {
                    // Her satır tam aylık bedel; sözleşme = bedel × ay (kuruş farkı oluşmaz).
                    amounts = [.. Enumerable.Repeat(quoteAmount, months)];
                    contractAmount = quoteAmount * months;
                }

                break;
            case AllocationTemplate.RecurringOpenEnded:
                if (input.CurrentMonth is not { } currentMonth)
                {
                    throw new ArgumentException(
                        "Süresiz planda kurumun bu ayı zorunludur.",
                        nameof(input)
                    );
                }

                // Her satır tam aylık bedel; ay sayısı dikkate alınmaz. Sözleşme = bedel × satır (kuruş farkı yok).
                var openEndedMonths = OpenEndedLineCount(startPeriod, currentMonth);
                amounts = [.. Enumerable.Repeat(quoteAmount, openEndedMonths)];
                contractAmount = quoteAmount * openEndedMonths;
                break;
            default:
                if (input.Count is not { } count || count is < MinInstallments or > MaxInstallments)
                {
                    errors.Add(new AllocationIssue(AllocationError.InstallmentsOutOfRange));
                }
                else
                {
                    amounts = EqualInstallments(quoteAmount, count);
                    if (amounts.Any(a => a < MinimumInstallment))
                    {
                        errors.Add(new AllocationIssue(AllocationError.InstallmentBelowMinimum));
                    }
                }

                break;
        }

        if (startPeriod < winMonth)
        {
            errors.Add(new AllocationIssue(AllocationError.StartBeforeWinMonth));
        }
        else if (startPeriod > winMonth.AddMonths(MaxStartMonthsAhead))
        {
            errors.Add(new AllocationIssue(AllocationError.StartTooFarAhead));
        }

        if (errors.Count > 0)
        {
            return new AllocationPlan(contractAmount, [], errors);
        }

        var lines = amounts
            .Select((amount, index) => new AllocationLine(startPeriod.AddMonths(index), amount))
            .ToList();
        return Valid(contractAmount, lines);
    }

    private static AllocationPlan Manual(
        decimal contractAmount,
        IReadOnlyList<ManualLineInput> input,
        Period winMonth
    )
    {
        var errors = new List<AllocationIssue>();
        var countInRange = input.Count is >= MinManualLines and <= MaxManualLines;
        if (!countInRange)
        {
            errors.Add(new AllocationIssue(AllocationError.LineCountOutOfRange));
        }

        if (input.Count > MaxValidatedManualLines)
        {
            return new AllocationPlan(contractAmount, [], errors);
        }

        var periodCounts = input
            .Where(l => l.Period is not null)
            .GroupBy(l => l.Period!.Value)
            .ToDictionary(g => g.Key, g => g.Count());
        var lastAllowed = winMonth.AddMonths(MaxManualMonthsAhead);
        var entered = new List<AllocationLine>();
        var enteredTotal = 0m;
        for (var index = 0; index < input.Count; index++)
        {
            var line = input[index];
            var lineErrors = new List<AllocationError>();
            if (line.Period is not { } period)
            {
                lineErrors.Add(AllocationError.LinePeriodMissing);
            }
            else if (period < winMonth)
            {
                lineErrors.Add(AllocationError.LinePeriodBeforeWinMonth);
            }
            else if (period > lastAllowed)
            {
                lineErrors.Add(AllocationError.LinePeriodTooFarAhead);
            }
            else if (periodCounts[period] > 1)
            {
                lineErrors.Add(AllocationError.DuplicatePeriod);
            }

            if (line.Amount is not { } amount)
            {
                lineErrors.Add(AllocationError.LineAmountBelowMinimum);
            }
            else if (decimal.Round(amount, 2) != amount)
            {
                lineErrors.Add(AllocationError.LineAmountScale);
            }
            else if (amount < MinimumInstallment)
            {
                lineErrors.Add(AllocationError.LineAmountBelowMinimum);
            }
            else
            {
                // Geçersiz ya da boş tutar toplamda 0 sayılır (Req 6).
                enteredTotal += amount;
            }

            if (lineErrors.Count == 0)
            {
                entered.Add(new AllocationLine(line.Period!.Value, line.Amount!.Value));
            }

            errors.AddRange(lineErrors.Select(e => new AllocationIssue(e, index)));
        }

        if (countInRange && enteredTotal != contractAmount)
        {
            errors.Add(new AllocationIssue(AllocationError.TotalMismatch));
        }

        var sorted = entered.OrderBy(l => l.Period).ToList();
        if (errors.Count > 0)
        {
            return new AllocationPlan(contractAmount, [], errors)
            {
                EnteredLines = sorted,
                EnteredTotal = enteredTotal,
            };
        }

        return Valid(contractAmount, sorted);
    }

    /// <summary>
    /// Süresiz ilk planın satır sayısı: başlangıçtan max(başlangıç + 11, bu ay + 11)'e kadar ardışık aylar.
    /// </summary>
    private static int OpenEndedLineCount(Period start, Period currentMonth)
    {
        var horizon = currentMonth.AddMonths(OpenEndedHorizonMonths);
        var last = start.AddMonths(OpenEndedHorizonMonths);
        if (horizon > last)
        {
            last = horizon;
        }

        return MonthsBetween(start, last) + 1;
    }

    /// <summary><paramref name="from"/>'dan <paramref name="to"/>'ya ay farkı (aynı ay 0).</summary>
    internal static int MonthsBetween(Period from, Period to) =>
        ((to.Year * 12) + to.Month) - ((from.Year * 12) + from.Month);

    private static AllocationPlan Valid(decimal contractAmount, List<AllocationLine> lines)
    {
        if (lines.Count == 0 || lines.Sum(l => l.Amount) != contractAmount)
        {
            // Değişmez 2 (BR-6): eşitliği bozan plan üretilmez.
            throw new InvalidOperationException("Satır toplamı sözleşme tutarına eşit değil.");
        }

        return new AllocationPlan(contractAmount, lines, []);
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
