using System.Diagnostics.CodeAnalysis;
using CompanyScorecard.Application.Common.Errors;
using CompanyScorecard.Application.Common.Security;
using CompanyScorecard.Domain.Common;
using CompanyScorecard.Domain.Jobs;
using CompanyScorecard.Domain.Quotes;
using NArchitecture.Core.Application.Rules;
using NArchitecture.Core.CrossCuttingConcerns.Exception.Types;

namespace CompanyScorecard.Application.Features.Jobs.Rules;

/// <summary>
/// Jobs modülünün kuralları (spec 0011): oturum, bulunamadı ve dağıtım girdileri. Spec 0031: geçişte iş AKTİF
/// (<see cref="EnsureActive"/>), sürüm güncel (<see cref="EnsureVersionIsCurrent"/>), tamamlamada tahsil bekleyen satır
/// yok (<see cref="EnsureNoOpenLines"/>); iptal gerekçesi mesajları. Spec 0032: aylık tekrarlı ve elle dağıtım
/// mesajları, elle satır tutarı ayrıştırma. Spec 0033: süresiz aylık tekrarlıda ilk plan kurumun bu ayına göre (ay sayısı
/// dikkate alınmaz). Spec 0034: sonlandırma uygunluğu (<see cref="EnsureCanEnd"/>), sürüm ve son ay sınırları
/// (<see cref="EnsureEndPeriod"/>). Spec 0036: dağıtım mesajlarının çapası (<see cref="AllocationAnchor"/>) — teklifsiz işte
/// "kazanma ayı" yerine "sözleşme ayı"; kazanma metinleri aynen kalır.
/// </summary>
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

    /// <summary>Teklifsiz işte (spec 0036 Req 5): çapa sözleşme ayıdır.</summary>
    public const string StartBeforeContractMonthMessage =
        "Başlangıç dönemi sözleşme ayından önce olamaz.";

    /// <summary>Elle satırların alanı (sayı ve toplam hataları; spec 0032 plan R8).</summary>
    public const string LinesField = "lines";

    public const string MonthsRangeMessage = "Ay sayısı 2 ile 24 arasında olmalı.";

    public const string LineCountMessage = "En az 1, en fazla 24 satır girilebilir.";

    public const string LinePeriodMissingMessage = "Dönem seçin.";

    public const string LinePeriodBeforeWinMonthMessage = "Dönem kazanma ayından önce olamaz.";

    public const string LinePeriodTooFarAheadMessage =
        "Dönem kazanma ayından en fazla 23 ay ileri olabilir.";

    /// <summary>Teklifsiz işte elle satır dönemi (spec 0036 Req 5).</summary>
    public const string LinePeriodBeforeContractMonthMessage =
        "Dönem sözleşme ayından önce olamaz.";

    public const string LinePeriodTooFarAheadOfContractMessage =
        "Dönem sözleşme ayından en fazla 23 ay ileri olabilir.";

    public const string DuplicatePeriodMessage = "Her dönem bir kez kullanılabilir.";

    public const string LineAmountMinimumMessage = "Tutar en az ₺0,01 olmalı.";

    public const string LineAmountScaleMessage = "Tutar en çok 2 ondalık olabilir.";

    /// <summary>Biçim ve üst sınır: teklif tutarının mesajları (<c>QuoteFields</c>).</summary>
    public const string LineAmountFormatMessage = "Tutarı 1.250.000,50 biçiminde girin.";

    public const string LineAmountTooLargeMessage = "Tutar en çok 999.999.999.999,99 olabilir.";

    /// <summary>İptal gerekçesi alanı (istekteki <c>reason</c>; spec 0031 AC-5).</summary>
    public const string ReasonField = "Reason";

    public const string ReasonRequiredMessage = "İptal gerekçesini yazın.";

    public const string ReasonTooLongMessage = "Gerekçe en fazla 500 karakter olabilir.";

    /// <summary>Son ay alanı (istekteki <c>endPeriod</c>; spec 0034 Req 2).</summary>
    public const string EndPeriodField = "EndPeriod";

    public const string EndPeriodMissingMessage = "Son ayı seçin.";

    /// <summary>"Son ay tahsil edilmiş son aydan (Kasım 2026) önce olamaz."</summary>
    public static string EndBeforeCollectedMessage(Period earliest) =>
        $"Son ay tahsil edilmiş son aydan ({JobCodes.MonthLabel(earliest)}) önce olamaz.";

    /// <summary>"Son ay başlangıç döneminden (Ekim 2026) önce olamaz."</summary>
    public static string EndBeforeStartMessage(Period earliest) =>
        $"Son ay başlangıç döneminden ({JobCodes.MonthLabel(earliest)}) önce olamaz.";

    /// <summary>"Son ay en fazla Kasım 2027 olabilir."</summary>
    public static string EndAfterLatestMessage(Period latest) =>
        $"Son ay en fazla {JobCodes.MonthLabel(latest)} olabilir.";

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
    /// Dağıtım girdileri (spec 0011 Req 4, 5; spec 0032 Req 3, 5, 6, 9): değerlendirir; kurala uymayan her alan
    /// için Türkçe alan hatasıyla 400 (<c>installments</c>, <c>startPeriod</c>, <c>lines</c>,
    /// <c>lines[i].period</c>, <c>lines[i].amount</c>); uygunsa değerlendirme (plan Σ = sözleşme tutarı).
    /// <paramref name="currentMonth"/> kurumun bu ayıdır (süresiz ilk planın son ayı; spec 0033 Req 3).
    /// </summary>
    public AllocationEvaluation EnsureAllocation(
        decimal quoteAmount,
        AllocationTemplate template,
        int? installments,
        Period? startPeriod,
        IReadOnlyList<ManualLineRequest>? lines,
        DateOnly wonDate,
        Period currentMonth,
        AllocationAnchor anchor = AllocationAnchor.WinMonth
    )
    {
        var evaluation = EvaluateAllocation(
            quoteAmount,
            template,
            installments,
            startPeriod,
            lines,
            wonDate,
            currentMonth,
            anchor
        );
        if (evaluation.Errors.Count == 0)
        {
            return evaluation;
        }

        throw new ValidationException([
            .. evaluation.Errors.Select(e => new ValidationExceptionModel
            {
                Property = e.Key,
                Errors = e.Value,
            }),
        ]);
    }

    /// <summary>Sınır üstü elle girdide domain'e verilen boş satır (review round 2 I-1).</summary>
    private static readonly ManualLineInput EmptyManualLine = new(null, null);

    /// <summary>
    /// Dağıtım girdilerini atmadan değerlendirir (elle şablon önizlemesi 200 ile hataları da döner; plan R3).
    /// Elle satırda dönem <c>YYYY-AA</c> değilse ya da boşsa "Dönem seçin."; tutar tr-TR biçiminde
    /// (<see cref="QuoteAmount.TryParse"/>) okunur, okunamayan tutar toplamda 0 sayılır. Hatalar alan
    /// anahtarına göre, bulunma sırasıyla. <paramref name="currentMonth"/> kurumun bu ayıdır (süresiz ilk plan).
    /// <paramref name="anchor"/> mesajlarda <paramref name="wonDate"/>'in ayının adıdır (kazanma ya da sözleşme ayı; spec
    /// 0036); hesap aynıdır.
    /// </summary>
    public AllocationEvaluation EvaluateAllocation(
        decimal quoteAmount,
        AllocationTemplate template,
        int? installments,
        Period? startPeriod,
        IReadOnlyList<ManualLineRequest>? lines,
        DateOnly wonDate,
        Period currentMonth,
        AllocationAnchor anchor = AllocationAnchor.WinMonth
    )
    {
        var amountMessages = new Dictionary<int, string>();
        IReadOnlyList<ManualLineInput>? manual = null;
        if (
            template == AllocationTemplate.Manual
            && lines?.Count > Allocation.MaxValidatedManualLines
        )
        {
            // Sınırın belirgin üstü: satırlar ayrıştırılmaz; domain yalnız sayı hatası döndürür (review round 1
            // L-2). Öğeler null değil, paylaşılan boş satırdır (review round 2 I-1).
            manual = [.. Enumerable.Repeat(EmptyManualLine, lines.Count)];
        }
        else if (template == AllocationTemplate.Manual)
        {
            manual =
            [
                .. (lines ?? []).Select(
                    (line, index) =>
                    {
                        var period = Period.TryParse(line?.Period, out var parsed)
                            ? parsed
                            : (Period?)null;
                        var message = ParseLineAmount(line?.Amount, out var amount);
                        if (message is not null)
                        {
                            amountMessages[index] = message;
                        }

                        return new ManualLineInput(period, amount);
                    }
                ),
            ];
        }

        var input = new AllocationInput(
            template,
            installments,
            template == AllocationTemplate.Manual ? null : startPeriod,
            manual,
            currentMonth
        );
        var plan = Allocation.Plan(quoteAmount, input, wonDate);
        var errors = new Dictionary<string, List<string>>(StringComparer.Ordinal);
        foreach (var issue in plan.Issues)
        {
            var (field, message) = Describe(issue, plan, template, anchor);
            if (
                issue is { LineIndex: { } index }
                && IsAmountError(issue.Error)
                && amountMessages.TryGetValue(index, out var parseMessage)
            )
            {
                // Okunamayan tutarın mesajı ayrıştırmadan gelir (biçim, ondalık, üst sınır).
                message = parseMessage;
            }

            if (!errors.TryGetValue(field, out var messages))
            {
                errors[field] = messages = [];
            }

            messages.Add(message);
        }

        return new AllocationEvaluation(
            input,
            plan,
            errors.ToDictionary(e => e.Key, e => e.Value.ToArray(), StringComparer.Ordinal)
        );
    }

    /// <summary>Elle satır dönemi alanı: <c>lines[0].period</c> (istekteki sıra, 0'dan).</summary>
    public static string LinePeriodField(int index) => $"{LinesField}[{index}].period";

    /// <summary>Elle satır tutarı alanı: <c>lines[0].amount</c>.</summary>
    public static string LineAmountField(int index) => $"{LinesField}[{index}].amount";

    /// <summary>
    /// Elle satır tutarı (spec 0032 Req 5): teklif tutarıyla aynı tr-TR ayrıştırma; okunamazsa mesaj ve
    /// <c>null</c> (boş, 0 ve eksi "en az ₺0,01"; ikiden fazla ondalık; biçim ve üst sınır teklif tutarının
    /// mesajlarıyla).
    /// </summary>
    private static string? ParseLineAmount(string? text, out decimal? amount)
    {
        if (QuoteAmount.TryParse(text, out var parsed, out var error))
        {
            amount = parsed.Value;
            return null;
        }

        amount = null;
        return error switch
        {
            QuoteAmountError.Empty or QuoteAmountError.NotPositive => LineAmountMinimumMessage,
            QuoteAmountError.TooManyDecimals => LineAmountScaleMessage,
            QuoteAmountError.TooLarge => LineAmountTooLargeMessage,
            _ => LineAmountFormatMessage,
        };
    }

    private static bool IsAmountError(AllocationError error) =>
        error is AllocationError.LineAmountBelowMinimum or AllocationError.LineAmountScale;

    private static (string Field, string Message) Describe(
        AllocationIssue issue,
        AllocationPlan plan,
        AllocationTemplate template,
        AllocationAnchor anchor
    )
    {
        var index = issue.LineIndex ?? 0;
        var contract = anchor == AllocationAnchor.ContractMonth;
        return issue.Error switch
        {
            AllocationError.InstallmentsOutOfRange => (InstallmentsField, InstallmentsRangeMessage),
            AllocationError.InstallmentBelowMinimum => (
                InstallmentsField,
                InstallmentMinimumMessage
            ),
            AllocationError.MonthsOutOfRange => (InstallmentsField, MonthsRangeMessage),
            AllocationError.StartBeforeWinMonth => (
                StartPeriodField,
                contract ? StartBeforeContractMonthMessage : StartBeforeWinMonthMessage
            ),
            AllocationError.StartTooFarAhead => (StartPeriodField, StartTooFarAheadMessage),
            AllocationError.LineCountOutOfRange => (LinesField, LineCountMessage),
            AllocationError.LinePeriodMissing => (LinePeriodField(index), LinePeriodMissingMessage),
            AllocationError.LinePeriodBeforeWinMonth => (
                LinePeriodField(index),
                contract ? LinePeriodBeforeContractMonthMessage : LinePeriodBeforeWinMonthMessage
            ),
            AllocationError.LinePeriodTooFarAhead => (
                LinePeriodField(index),
                contract ? LinePeriodTooFarAheadOfContractMessage : LinePeriodTooFarAheadMessage
            ),
            AllocationError.DuplicatePeriod => (LinePeriodField(index), DuplicatePeriodMessage),
            AllocationError.LineAmountBelowMinimum => (
                LineAmountField(index),
                LineAmountMinimumMessage
            ),
            AllocationError.LineAmountScale => (LineAmountField(index), LineAmountScaleMessage),
            AllocationError.TotalMismatch => (LinesField, TotalMismatchMessage(plan.Difference)),
            _ => throw new InvalidOperationException(
                $"Tanımsız dağıtım hatası ({template}): {issue.Error}."
            ),
        };
    }

    /// <summary>
    /// Toplam tutmuyor (Req 6): "Satırların toplamı sözleşme tutarına eşit olmalı (kalan ₺500.000,20)." ya da
    /// "(fazla ₺100.000,00)."; fark = sözleşme − toplam.
    /// </summary>
    public static string TotalMismatchMessage(decimal difference) =>
        $"Satırların toplamı sözleşme tutarına eşit olmalı ({(difference > 0m ? "kalan" : "fazla")} {JobCodes.Display(Math.Abs(difference))}).";

    /// <summary>Kapalı işte ikinci geçiş 409 <c>job.closed</c> (spec 0031 Req 1, AC-6); sürümden önce denetlenir.</summary>
    public void EnsureActive(Job job)
    {
        if (job.Status != JobStatus.Active)
        {
            throw new JobClosedException();
        }
    }

    /// <summary>Kullanıcının açtığı sürüm güncel değilse geçiş reddedilir (spec 0031 Req 13).</summary>
    public void EnsureVersionIsCurrent(Job job, uint expectedVersion, JobStatus attempted)
    {
        if (job.Version != expectedVersion)
        {
            throw new JobConcurrencyConflictException(attempted);
        }
    }

    /// <summary>
    /// Sonlandırılmamış süresiz aylık tekrarlı iş tamamlanamaz: 409 <c>job.open_ended</c> (spec 0033 Req 6, plan A-3).
    /// Sonlandırılmış süresiz iş 0031 kuralıyla tamamlanır (spec 0034 Req 5, plan R6).
    /// </summary>
    public void EnsureNotOpenEnded(Job job)
    {
        if (job.Template == AllocationTemplate.RecurringOpenEnded && job.EndedPeriod is null)
        {
            throw new JobOpenEndedException();
        }
    }

    /// <summary>
    /// Yalnız AKTİF, süresiz ve sonlandırılmamış iş sonlandırılır; aksi 409 <c>job.cannot_end</c> (spec 0034 Req 1).
    /// </summary>
    public void EnsureCanEnd(Job job)
    {
        if (!job.CanEnd)
        {
            throw new JobCannotEndException();
        }
    }

    /// <summary>Kullanıcının açtığı sürüm güncel değilse sonlandırma reddedilir (spec 0034 Req 9).</summary>
    public void EnsureEndVersionIsCurrent(Job job, uint expectedVersion)
    {
        if (job.Version != expectedVersion)
        {
            throw JobConcurrencyConflictException.Ending();
        }
    }

    /// <summary>
    /// Son ay (spec 0034 Req 2): <c>YYYY-AA</c> ve işin aralığında (<see cref="Job.EndBounds"/>); değilse
    /// <c>endPeriod</c> alan hatasıyla 400 (mesajda aralığın gerçek dönemi). Uygunsa son ay ve aralık.
    /// <paramref name="lastReversedPeriod"/> tahsilatı geri alınmış son satırın dönemidir.
    /// </summary>
    public (Period EndPeriod, EndPeriodBounds Bounds) EnsureEndPeriod(
        Job job,
        string? endPeriod,
        Period? lastReversedPeriod,
        Period currentMonth
    )
    {
        var bounds = job.EndBounds(lastReversedPeriod, currentMonth);
        if (!Period.TryParse(endPeriod, out var period))
        {
            throw EndPeriodInvalid(EndPeriodMissingMessage);
        }

        var message = Job.CheckEndPeriod(period, bounds) switch
        {
            null => null,
            EndPeriodError.BeforeCollected => EndBeforeCollectedMessage(bounds.Earliest),
            EndPeriodError.BeforeStart => EndBeforeStartMessage(bounds.Earliest),
            EndPeriodError.AfterLatest => EndAfterLatestMessage(bounds.Latest),
            var error => throw new InvalidOperationException($"Tanımsız son ay hatası: {error}."),
        };
        return message is null ? (period, bounds) : throw EndPeriodInvalid(message);
    }

    private static ValidationException EndPeriodInvalid(string message) =>
        new([new ValidationExceptionModel { Property = EndPeriodField, Errors = [message] }]);

    /// <summary>
    /// Sözleşme tarihi handler'ın kendi "bugün"üne göre yeniden doğrulanır (spec 0036 Req 3; review round 1 I-5): doğrulayıcı
    /// ile handler arasında kurumun gece yarısı geçerse domain koruyucusu 500 yerine alan hatası (400) döner.
    /// </summary>
    public void EnsureContractDate(DateOnly date, DateOnly today)
    {
        var error = ContractDate.Validate(date, today);
        if (error is null)
        {
            return;
        }

        throw new ValidationException([
            new ValidationExceptionModel
            {
                Property = nameof(IDirectJobFields.Date),
                Errors =
                [
                    error == ContractDateError.Future
                        ? DirectJobFieldsValidator.DateInFutureMessage
                        : DirectJobFieldsValidator.DateTooOldMessage,
                ],
            },
        ]);
    }

    /// <summary>Tahsil bekleyen (BEKLİYOR ya da GECİKTİ) satır varken tamamlama 409 <c>job.has_open_lines</c> (Req 3).</summary>
    public void EnsureNoOpenLines(Job job)
    {
        if (job.Lines.Any(l => l.Status != RevenueLineStatus.Collected))
        {
            throw new JobHasOpenLinesException();
        }
    }
}

/// <summary>
/// Dağıtım mesajlarının çapası (spec 0036 Req 5): kazanmada "kazanma ayı" (bugünkü metinler aynen), teklifsiz işte
/// "sözleşme ayı". Hesap ve alan anahtarları aynıdır.
/// </summary>
public enum AllocationAnchor
{
    WinMonth = 1,
    ContractMonth,
}

/// <summary>
/// Dağıtım değerlendirmesi: domain girdisi, plan ve alan hataları (alan → mesajlar; boşsa plan geçerli).
/// </summary>
public sealed record AllocationEvaluation(
    AllocationInput Input,
    AllocationPlan Plan,
    IReadOnlyDictionary<string, string[]> Errors
);
