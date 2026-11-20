// TestCulture.cs: Testler makinenin dilinden bağımsız: mesajlar Türkçe (kaynak dil) beklenir.
using System.Globalization;
using System.Runtime.CompilerServices;

namespace CanFx.Reporting.AspNetCore.Tests;

internal static class TestCulture
{
#pragma warning disable CA2255 // test assembly'si: bütün testlerden önce bir kez çalışmalı
    [ModuleInitializer]
#pragma warning restore CA2255
    internal static void Initialize() => CultureInfo.DefaultThreadCurrentUICulture = CultureInfo.GetCultureInfo("tr-TR");
}
