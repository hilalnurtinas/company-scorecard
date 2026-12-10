using NArchitecture.Core.CrossCuttingConcerns.Exception.Types;

namespace CompanyScorecard.Application.Common.Errors;

/// <summary>
/// Satır tahsil edilmemiş (spec 0013 Req 10, AC-7): BEKLİYOR ya da GECİKTİ satırda tahsilat geri alınamaz,
/// hiçbir şey yazılmaz.
/// </summary>
public sealed class RevenueLineNotCollectedException : BusinessException
{
    public const string UserMessage = "Bu satırın geri alınacak bir tahsilatı yok.";

    public RevenueLineNotCollectedException()
        : base(UserMessage) { }
}
