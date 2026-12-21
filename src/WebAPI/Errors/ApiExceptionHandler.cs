using CompanyScorecard.Application.Common.Errors;
using CompanyScorecard.Persistence;
using CompanyScorecard.WebAPI.Security;
using Microsoft.AspNetCore.Diagnostics;
using Microsoft.EntityFrameworkCore;
using NArchitecture.Core.CrossCuttingConcerns.Exception.Types;

namespace CompanyScorecard.WebAPI.Errors;

/// <summary>
/// İstisnaları ProblemDetails'e çevirir (NArchitecture ExceptionMiddleware yerine). Beklenmeyen hata
/// trace id ile loglanır; yanıtta iç ayrıntı yok.
/// </summary>
public sealed class ApiExceptionHandler(ILogger<ApiExceptionHandler> logger) : IExceptionHandler
{
    public async ValueTask<bool> TryHandleAsync(
        HttpContext httpContext,
        Exception exception,
        CancellationToken cancellationToken
    )
    {
        switch (exception)
        {
            case InvalidCredentialsException:
                await ApiProblemWriter.WriteAsync(
                    httpContext,
                    StatusCodes.Status401Unauthorized,
                    ErrorCodes.InvalidCredentials,
                    InvalidCredentialsException.UserMessage
                );
                break;
            // Spec 0039: yenileme reddedildi — bütün durumlar aynı yanıt; geçersiz cookie de silinir.
            case RefreshSessionInvalidException:
                RefreshCookie.Delete(httpContext.Response);
                await ApiProblemWriter.WriteAsync(
                    httpContext,
                    StatusCodes.Status401Unauthorized,
                    ErrorCodes.RefreshInvalid,
                    RefreshSessionInvalidException.UserMessage
                );
                break;
            case UnauthenticatedException:
            case AuthorizationException when httpContext.User.Identity?.IsAuthenticated != true:
                await ApiProblemWriter.WriteAsync(
                    httpContext,
                    StatusCodes.Status401Unauthorized,
                    ErrorCodes.Unauthenticated,
                    ProblemTitles.Unauthenticated
                );
                break;
            case AuthorizationException:
                await ApiProblemWriter.WriteAsync(
                    httpContext,
                    StatusCodes.Status403Forbidden,
                    ErrorCodes.Forbidden,
                    ProblemTitles.Forbidden
                );
                break;
            case ValidationException validation:
                await ApiProblemWriter.WriteAsync(
                    httpContext,
                    StatusCodes.Status400BadRequest,
                    ErrorCodes.ValidationFailed,
                    ProblemTitles.ValidationFailed,
                    validation
                        .Errors.GroupBy(
                            e => ToCamelCase(e.Property ?? string.Empty),
                            StringComparer.Ordinal
                        )
                        .ToDictionary(
                            g => g.Key,
                            g => g.SelectMany(e => e.Errors ?? []).ToArray(),
                            StringComparer.Ordinal
                        )
                );
                break;
            case NotFoundException:
                await ApiProblemWriter.WriteAsync(
                    httpContext,
                    StatusCodes.Status404NotFound,
                    ErrorCodes.NotFound,
                    ProblemTitles.NotFound
                );
                break;
            case DuplicateCustomerTitleException duplicate:
                await ApiProblemWriter.WriteAsync(
                    httpContext,
                    StatusCodes.Status409Conflict,
                    ErrorCodes.CustomerDuplicateTitle,
                    ProblemTitles.CustomerDuplicateTitle,
                    existingCustomerId: duplicate.ExistingCustomerId,
                    existingTitle: duplicate.ExistingTitle
                );
                break;
            // Güvenlik ağı: repository bunları zaten çevirir; çevrilmemiş bir yol kalırsa 500 olmasın.
            case DbUpdateException database
                when PersistenceErrors.IsDuplicateCustomerTitle(database):
                await ApiProblemWriter.WriteAsync(
                    httpContext,
                    StatusCodes.Status409Conflict,
                    ErrorCodes.CustomerDuplicateTitle,
                    ProblemTitles.CustomerDuplicateTitle
                );
                break;
            // Yalnız müşteri yolu: CustomerRepository DbUpdateConcurrencyException'ı buna çevirir;
            // başka yerden kaçan DbUpdateConcurrencyException genel 500 yoluna düşer.
            case CustomerConcurrencyConflictException:
                await ApiProblemWriter.WriteAsync(
                    httpContext,
                    StatusCodes.Status409Conflict,
                    ErrorCodes.CustomerConcurrencyConflict,
                    ProblemTitles.CustomerConcurrencyConflict
                );
                break;
            // Yalnız teklif yolu: QuoteRepository DbUpdateConcurrencyException'ı buna çevirir.
            case QuoteConcurrencyConflictException:
                await ApiProblemWriter.WriteAsync(
                    httpContext,
                    StatusCodes.Status409Conflict,
                    ErrorCodes.QuoteConcurrencyConflict,
                    ProblemTitles.QuoteConcurrencyConflict
                );
                break;
            case QuoteInvalidTransitionException:
                await ApiProblemWriter.WriteAsync(
                    httpContext,
                    StatusCodes.Status409Conflict,
                    ErrorCodes.QuoteInvalidTransition,
                    ProblemTitles.QuoteInvalidTransition
                );
                break;
            case QuoteNotEditableException:
                await ApiProblemWriter.WriteAsync(
                    httpContext,
                    StatusCodes.Status409Conflict,
                    ErrorCodes.QuoteNotEditable,
                    ProblemTitles.QuoteNotEditable
                );
                break;
            // Yalnız satır yolu: RevenueLineRepository DbUpdateConcurrencyException'ı buna çevirir.
            case RevenueLineConcurrencyConflictException:
                await ApiProblemWriter.WriteAsync(
                    httpContext,
                    StatusCodes.Status409Conflict,
                    ErrorCodes.RevenueLineConcurrencyConflict,
                    ProblemTitles.RevenueLineConcurrencyConflict
                );
                break;
            case RevenueLineAlreadyCollectedException:
                await ApiProblemWriter.WriteAsync(
                    httpContext,
                    StatusCodes.Status409Conflict,
                    ErrorCodes.RevenueLineAlreadyCollected,
                    ProblemTitles.RevenueLineAlreadyCollected
                );
                break;
            case RevenueLineNotCollectedException:
                await ApiProblemWriter.WriteAsync(
                    httpContext,
                    StatusCodes.Status409Conflict,
                    ErrorCodes.RevenueLineNotCollected,
                    ProblemTitles.RevenueLineNotCollected
                );
                break;
            // Spec 0031: kapalı işin satırında tahsilat ve geri alma; ileti işleme göre (tahsil / geri al).
            case RevenueLineJobClosedException jobClosed:
                await ApiProblemWriter.WriteAsync(
                    httpContext,
                    StatusCodes.Status409Conflict,
                    ErrorCodes.RevenueLineJobClosed,
                    jobClosed.Message
                );
                break;
            // İş geçişleri (spec 0031): kapalı iş, tahsil bekleyen satır, çakışma (ileti denenen geçişe göre). Gerekçe
            // hiçbir iletiye girmez.
            case JobClosedException:
                await ApiProblemWriter.WriteAsync(
                    httpContext,
                    StatusCodes.Status409Conflict,
                    ErrorCodes.JobClosed,
                    ProblemTitles.JobClosed
                );
                break;
            case JobHasOpenLinesException:
                await ApiProblemWriter.WriteAsync(
                    httpContext,
                    StatusCodes.Status409Conflict,
                    ErrorCodes.JobHasOpenLines,
                    ProblemTitles.JobHasOpenLines
                );
                break;
            case JobOpenEndedException:
                await ApiProblemWriter.WriteAsync(
                    httpContext,
                    StatusCodes.Status409Conflict,
                    ErrorCodes.JobOpenEnded,
                    ProblemTitles.JobOpenEnded
                );
                break;
            // Spec 0034: süresiz olmayan, sonlandırılmış ya da kapalı iş sonlandırılamaz.
            case JobCannotEndException:
                await ApiProblemWriter.WriteAsync(
                    httpContext,
                    StatusCodes.Status409Conflict,
                    ErrorCodes.JobCannotEnd,
                    ProblemTitles.JobCannotEnd
                );
                break;
            case JobConcurrencyConflictException jobConflict:
                await ApiProblemWriter.WriteAsync(
                    httpContext,
                    StatusCodes.Status409Conflict,
                    ErrorCodes.JobConcurrencyConflict,
                    jobConflict.Message
                );
                break;
            // Yalnız hedef yolu (spec 0015): TargetRepository sürüm uyuşmazlığını ve aynı dönemin eşzamanlı
            // ilk konmasını (23505) buna çevirir.
            case TargetConcurrencyConflictException:
                await ApiProblemWriter.WriteAsync(
                    httpContext,
                    StatusCodes.Status409Conflict,
                    ErrorCodes.TargetConcurrencyConflict,
                    ProblemTitles.TargetConcurrencyConflict
                );
                break;
            // Giderler (spec 0019): sürüm uyuşmazlığı, öneri zaten onaylandı, kategori adı ve kullanımdaki kategori.
            // Kullanıcı yönetimi (spec 0024): geçersiz davet bağlantısı 400, diğerleri 409; ileti olduğu gibi.
            case UserConflictException user:
                await ApiProblemWriter.WriteAsync(
                    httpContext,
                    user.Code == ErrorCodes.InvitationInvalid
                        ? StatusCodes.Status400BadRequest
                        : StatusCodes.Status409Conflict,
                    user.Code,
                    user.Message
                );
                break;
            // Müşteri teklif bağlantısı (spec 0029): gönderilmemiş teklif ve eşzamanlı oluşturma 409; ileti olduğu gibi.
            case QuoteShareConflictException share:
                await ApiProblemWriter.WriteAsync(
                    httpContext,
                    StatusCodes.Status409Conflict,
                    share.Code,
                    share.Message
                );
                break;
            case ExpenseConflictException conflict:
                await ApiProblemWriter.WriteAsync(
                    httpContext,
                    StatusCodes.Status409Conflict,
                    conflict.Code,
                    conflict.Message
                );
                break;
            // Excel aktarımı (spec 0021 Req 3–5): dosya bütünüyle reddedildi; ileti kullanıcıya olduğu gibi.
            case ImportFileRejectedException rejected:
                await ApiProblemWriter.WriteAsync(
                    httpContext,
                    StatusCodes.Status400BadRequest,
                    ErrorCodes.ImportFileRejected,
                    rejected.Message
                );
                break;
            // Aktarımda unvan çakıştı ve yeniden doğrulama çakışan satırı bulamadı (yarış): hiçbir şey yazılmadı.
            case CustomerTitleTakenException:
                await ApiProblemWriter.WriteAsync(
                    httpContext,
                    StatusCodes.Status409Conflict,
                    ErrorCodes.CustomerTitleTaken,
                    ProblemTitles.CustomerTitleTaken
                );
                break;
            case BusinessException business:
                await ApiProblemWriter.WriteAsync(
                    httpContext,
                    StatusCodes.Status400BadRequest,
                    ErrorCodes.BusinessRule,
                    business.Message
                );
                break;
            default:
                logger.LogError(
                    exception,
                    "Beklenmeyen hata. TraceId: {TraceId}",
                    httpContext.TraceIdentifier
                );
                await ApiProblemWriter.WriteAsync(
                    httpContext,
                    StatusCodes.Status500InternalServerError,
                    ErrorCodes.ServerError,
                    ProblemTitles.ServerError
                );
                break;
        }

        return true;
    }

    private static string ToCamelCase(string name) =>
        string.IsNullOrEmpty(name) ? name : char.ToLowerInvariant(name[0]) + name[1..];
}
