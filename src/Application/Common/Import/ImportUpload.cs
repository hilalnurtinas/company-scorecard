namespace CompanyScorecard.Application.Common.Import;

/// <summary>Yüklenen dosya (bellekte; spec 0021 Req 11): içerik ve bayt sayısı.</summary>
public sealed record ImportUpload(Stream File, long Length);

/// <summary>
/// Yüklenen dosyayı okur (review 1 M-2, M-3). Komut, yetki denetiminden <b>sonra</b> çağırır: yetkisiz istek
/// gövdesi okunmadan reddedilir. Okuyucu dosyayı diske yazmaz; 5 MB'ı aşınca ya da çok parçalı gövde bozuksa
/// <c>ImportFileRejectedException</c> fırlatır.
/// </summary>
public delegate Task<ImportUpload> ImportUploadReader(CancellationToken cancellationToken);
