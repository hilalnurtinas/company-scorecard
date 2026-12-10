namespace CompanyScorecard.Domain.Targets;

/// <summary>Hedefin kapsamı (spec 0015): ay hedefi ya da isteğe bağlı elle çeyrek hedefi (BR-10).</summary>
public enum TargetScope
{
    /// <summary>Ay hedefi: sıra 1–12.</summary>
    Month = 1,

    /// <summary>Elle çeyrek hedefi: sıra 1–4.</summary>
    Quarter = 2,
}
