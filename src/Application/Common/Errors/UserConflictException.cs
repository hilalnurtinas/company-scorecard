using NArchitecture.Core.CrossCuttingConcerns.Exception.Types;

namespace CompanyScorecard.Application.Common.Errors;

/// <summary>Kullanıcı yönetiminin 409 durumları (spec 0024 Req 9, 11) ve geçersiz davet bağlantısı (Req 4).</summary>
public sealed class UserConflictException : BusinessException
{
    private UserConflictException(string code, string message)
        : base(message) => Code = code;

    public string Code { get; }

    public const string ConcurrencyMessage =
        "Bu kullanıcı başka biri tarafından değiştirildi. Liste yenilendi.";

    public const string SelfChangeMessage =
        "Kendi rolünüzü ya da erişiminizi değiştiremezsiniz; başka bir sahip değiştirebilir.";

    public const string LastOwnerMessage = "Kurumda en az bir etkin sahip kalmalı.";

    public const string InvitationInvalidMessage =
        "Bu davet bağlantısı geçerli değil. Davet edenden yeni bağlantı isteyin.";

    public static UserConflictException Concurrency() =>
        new(ErrorCodes.UserConcurrencyConflict, ConcurrencyMessage);

    public static UserConflictException SelfChange() =>
        new(ErrorCodes.UserSelfChange, SelfChangeMessage);

    public static UserConflictException LastOwner() =>
        new(ErrorCodes.UserLastOwner, LastOwnerMessage);

    public static UserConflictException InvitationInvalid() =>
        new(ErrorCodes.InvitationInvalid, InvitationInvalidMessage);
}
