using System.Reflection;
using PdfSharp.Fonts;

namespace CompanyScorecard.Infrastructure.Documents;

/// <summary>
/// Belge yazı tipini derlemeye gömülü Inter 4.1'den verir (ADR-0009; SIL OFL 1.1, <c>Fonts/OFL.txt</c>).
/// Sistem yazı tipine bakılmaz: belge her ortamda aynı çizilir ve Türkçe harfler (ç ğ ı İ ö ş ü) her zaman vardır.
/// Hangi aile istenirse istensin Inter verilir; kalın istenirse Bold, italik yoktur.
/// </summary>
internal sealed class EmbeddedFontResolver : IFontResolver
{
    public const string FamilyName = "Inter";
    private const string RegularFace = "Inter-Regular";
    private const string BoldFace = "Inter-Bold";

    private static readonly Lazy<byte[]> Regular = new(() => Load(RegularFace));
    private static readonly Lazy<byte[]> Bold = new(() => Load(BoldFace));

    public FontResolverInfo? ResolveTypeface(string familyName, bool isBold, bool isItalic) =>
        new(isBold ? BoldFace : RegularFace);

    public byte[]? GetFont(string faceName) =>
        faceName switch
        {
            BoldFace => Bold.Value,
            _ => Regular.Value,
        };

    private static byte[] Load(string face)
    {
        var assembly = typeof(EmbeddedFontResolver).Assembly;
        var name = assembly
            .GetManifestResourceNames()
            .Single(n => n.EndsWith($".{face}.ttf", StringComparison.Ordinal));
        using var stream = assembly.GetManifestResourceStream(name)
            ?? throw new InvalidOperationException($"Gömülü yazı tipi yok: {face}");
        using var buffer = new MemoryStream();
        stream.CopyTo(buffer);
        return buffer.ToArray();
    }

    /// <summary>PDFsharp'ın süreç geneli çözücüsü bir kez atanır (ADR-0009, Bedel).</summary>
    public static void EnsureRegistered() => Registration.Value.ToString();

    private static readonly Lazy<bool> Registration = new(
        () =>
        {
            GlobalFontSettings.FontResolver = new EmbeddedFontResolver();
            return true;
        },
        LazyThreadSafetyMode.ExecutionAndPublication
    );
}
