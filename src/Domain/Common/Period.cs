using System.Globalization;

namespace CompanyScorecard.Domain.Common;

/// <summary>Takvim ayı dönemi (<c>YYYY-AA</c>). Dönem çıplak string ya da DateTime olarak dolaşmaz.</summary>
public readonly record struct Period : IComparable<Period>
{
    public const int MinYear = 2000;
    public const int MaxYear = 9999;

    public Period(int year, int month)
    {
        if (year is < MinYear or > MaxYear)
        {
            throw new ArgumentOutOfRangeException(
                nameof(year),
                year,
                "Yıl 2000–9999 aralığında olmalı."
            );
        }

        if (month is < 1 or > 12)
        {
            throw new ArgumentOutOfRangeException(
                nameof(month),
                month,
                "Ay 1–12 aralığında olmalı."
            );
        }

        Year = year;
        Month = month;
    }

    public int Year { get; }

    public int Month { get; }

    public static Period FromDate(DateOnly date) => new(date.Year, date.Month);

    public static Period Parse(string value) =>
        TryParse(value, out var period)
            ? period
            : throw new FormatException($"Dönem YYYY-AA biçiminde olmalı: '{value}'.");

    public static bool TryParse(string? value, out Period period)
    {
        period = default;
        if (value is null || value.Length != 7 || value[4] != '-')
        {
            return false;
        }

        if (
            !int.TryParse(
                value.AsSpan(0, 4),
                NumberStyles.None,
                CultureInfo.InvariantCulture,
                out var year
            )
            || !int.TryParse(
                value.AsSpan(5, 2),
                NumberStyles.None,
                CultureInfo.InvariantCulture,
                out var month
            )
        )
        {
            return false;
        }

        if (year is < MinYear or > MaxYear || month is < 1 or > 12)
        {
            return false;
        }

        period = new Period(year, month);
        return true;
    }

    public Period AddMonths(int months)
    {
        var index = (Year * 12) + (Month - 1) + months;
        return new Period(index / 12, (index % 12) + 1);
    }

    public DateOnly FirstDay => new(Year, Month, 1);

    public DateOnly LastDay => new(Year, Month, DateTime.DaysInMonth(Year, Month));

    public int CompareTo(Period other) =>
        ((Year * 12) + Month).CompareTo((other.Year * 12) + other.Month);

    public static bool operator <(Period left, Period right) => left.CompareTo(right) < 0;

    public static bool operator >(Period left, Period right) => left.CompareTo(right) > 0;

    public static bool operator <=(Period left, Period right) => left.CompareTo(right) <= 0;

    public static bool operator >=(Period left, Period right) => left.CompareTo(right) >= 0;

    public override string ToString() =>
        string.Create(CultureInfo.InvariantCulture, $"{Year:D4}-{Month:D2}");
}
