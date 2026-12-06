using System.Globalization;
using System.Runtime.CompilerServices;

namespace CompanyScorecard.Tests;

/// <summary>
/// Test derlemesi yüklenirken kültür <c>tr-TR</c>, yerel saat dilimi <c>Europe/Istanbul</c> olur
/// (docs/testing.md, Determinizm). Makinenin ayarından bağımsızdır.
/// </summary>
internal static class TestEnvironment
{
    public const string CultureName = "tr-TR";
    public const string TimeZoneId = "Europe/Istanbul";

#pragma warning disable CA2255 // Test derlemesinde bilinçli: her testten önce bir kez çalışmalı.
    [ModuleInitializer]
#pragma warning restore CA2255
    internal static void Initialize()
    {
        Environment.SetEnvironmentVariable("TZ", TimeZoneId);
        TimeZoneInfo.ClearCachedData();
        var culture = CultureInfo.GetCultureInfo(CultureName);
        CultureInfo.DefaultThreadCurrentCulture = culture;
        CultureInfo.DefaultThreadCurrentUICulture = culture;
        CultureInfo.CurrentCulture = culture;
        CultureInfo.CurrentUICulture = culture;
    }
}
