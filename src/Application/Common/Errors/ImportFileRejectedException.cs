namespace CompanyScorecard.Application.Common.Errors;

/// <summary>
/// Aktarım dosyası bütünüyle reddedildi (spec 0021 Req 3–5): biçim, boyut, satır sayısı ya da başlık. İleti
/// kullanıcıya olduğu gibi gösterilir ve hücre içeriği taşımaz. 400 <see cref="ErrorCodes.ImportFileRejected"/>.
/// </summary>
public sealed class ImportFileRejectedException(string message) : Exception(message);
