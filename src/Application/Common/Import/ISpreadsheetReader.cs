namespace CompanyScorecard.Application.Common.Import;

/// <summary>
/// Güvenilmeyen bir <c>.xlsx</c> dosyasının ilk sayfasını hücre metni olarak okur (spec 0021, hassas alan 5).
/// Excel kütüphanesi yalnız Infrastructure'dadır (mimari yasak 2); Application yalnız bu arayüzü görür.
/// Formül çalıştırılmaz: formül içeren hücre <see cref="SpreadsheetCell.IsFormula"/> ile işaretlenir, metni boştur.
/// </summary>
public interface ISpreadsheetReader
{
    SpreadsheetReadResult Read(Stream file, SpreadsheetLimits limits);
}

/// <summary>
/// Okuma sınırları (spec 0021, review 1 H-1): veri satırı (başlık hariç), açılmış içerik, zip girişi, paylaşılan
/// dize sayısı ve toplam karakteri, satır başına ve toplam hücre, hücre biçimi sayısı. Sınırlar küçük dosyanın
/// bellekte çoğalmasını önler: okuyucu hiçbir parçayı DOM olarak yüklemez, akışla okur.
/// </summary>
public sealed record SpreadsheetLimits(
    int MaxDataRows,
    long MaxUncompressedBytes,
    int MaxEntries,
    int MaxSharedStrings,
    long MaxSharedStringChars,
    int MaxCellsPerRow,
    int MaxCells,
    int MaxCellFormats,
    int MaxXmlDepth,
    int MaxXmlAttributes,
    int MaxXmlAttributeChars
)
{
    /// <summary>
    /// <c>docs/security.md</c>: en fazla 10.000 satır. Açılmış içerik 10 MB (10.000 × 5 sütunluk dosya birkaç MB; review 4 R4-L-1),
    /// 2.000 zip girişi, 100.000 paylaşılan dize ve 5 milyon karakter, satırda 1.000 ve toplam 500.000 dolu hücre,
    /// 10.000 hücre biçimi; XML iç içe derinliği en çok 64 (gerçek SpreadsheetML ~10–20; review 2 R2-H-1), öğe başına
    /// en çok 256 öznitelik ve öznitelik değeri en çok 32.767 karakter (Excel hücre metni sınırı; review 3 R3-M-1).
    /// </summary>
    public static SpreadsheetLimits Default { get; } =
        new(
            10_000,
            10L * 1024 * 1024,
            2_000,
            100_000,
            5_000_000,
            1_000,
            500_000,
            10_000,
            64,
            256,
            32_767
        );
}

/// <summary>Hücrenin türü (spec 0022): sayı ve tarih hücresi metin hücresinden ayrılır (<c>1.250</c> sayı
/// hücresinde 1,25'tir, metinde 1.250).</summary>
public enum SpreadsheetCellKind
{
    Text = 0,
    Number,
    Date,
    Boolean,
}

/// <summary>
/// Bir hücre: görüntülenecek metin ya da formül işareti ve türü. Sayı hücresinin metni değişmez kültür ondalığıdır
/// (<c>1250000.5</c>), tarih hücresininki <c>GG.AA.YYYY</c>.
/// </summary>
public sealed record SpreadsheetCell(
    string Text,
    bool IsFormula,
    SpreadsheetCellKind Kind = SpreadsheetCellKind.Text
);

/// <summary>Bir satır: 1 tabanlı satır numarası ve sütun harfine (<c>A</c>, <c>B</c>, …) göre dolu hücreleri.</summary>
public sealed record SpreadsheetRow(
    int RowNumber,
    IReadOnlyDictionary<string, SpreadsheetCell> Cells
);

public enum SpreadsheetRejection
{
    None = 0,
    NotXlsx,
    MacroEnabled,
    TooLarge,
    TooManyRows,
}

/// <summary>Okuma sonucu: ret nedeni ya da başlık satırı (ilk satır) ve veri satırları.</summary>
public sealed record SpreadsheetReadResult(
    SpreadsheetRejection Rejection,
    SpreadsheetRow? Header,
    IReadOnlyList<SpreadsheetRow> Rows
)
{
    public static SpreadsheetReadResult Rejected(SpreadsheetRejection rejection) =>
        new(rejection, null, []);
}
