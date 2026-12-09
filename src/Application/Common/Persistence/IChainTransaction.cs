namespace CompanyScorecard.Application.Common.Persistence;

/// <summary>
/// Zincir transaction'ı (docs/architecture.md, Communication rules; spec 0011 plan R2): aynı istek içindeki
/// zincir adımları (ör. teklif kazanma → iş açılması) tek veritabanı transaction'ında yürür — hep-ya-hiç.
/// İçteki repository çağrıları açık transaction'a katılır, kendi transaction'larını açmaz. İş düşerse
/// (istisna) hiçbir şey yazılmaz; istisna aynen yayılır. Zaten açık bir transaction varsa ona katılır.
/// </summary>
public interface IChainTransaction
{
    Task<T> ExecuteAsync<T>(
        Func<CancellationToken, Task<T>> work,
        CancellationToken cancellationToken
    );
}
