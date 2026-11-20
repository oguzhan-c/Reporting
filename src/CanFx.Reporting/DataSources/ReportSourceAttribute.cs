// DataSources/ReportSourceAttribute.cs: Veri kaynağının satır tipi ve alanlarının açıklaması (tasarımcı ve çalışma zamanı ortak okur).
namespace CanFx.Reporting;

/// <summary>
/// Sınıfı (ya da record'u) bir rapor veri kaynağının satır tipi olarak işaretler. Rider tasarımcısı (canfxgen) alan
/// listesini kodu derlemeden bu işaretten okur; <see cref="CanReportingBuilder"/>'ın adsız <c>AddSource&lt;T&gt;(query)</c>
/// aşırı yüklemesi kaynağın adını ve başlığını buradan alır.
/// </summary>
/// <example>
/// <code>
/// [ReportSource("sales", Caption = "Satışlar")]
/// public sealed record SalesRow(
///     [property: ReportField(Caption = "Sipariş tarihi")] DateTime OrderDate,
///     string Category,
///     [property: ReportField(Caption = "Tutar", Format = "N2")] decimal Amount,
///     [property: ReportField(Hidden = true)] Guid TenantId);
/// </code>
/// </example>
/// <param name="name">Kaynağın adı (raporlarda <c>dataSource</c>).</param>
[AttributeUsage(AttributeTargets.Class | AttributeTargets.Struct, Inherited = false)]
public sealed class ReportSourceAttribute(string name) : Attribute
{
    public string Name { get; } = name;

    /// <summary>Görünen ad (boşsa <see cref="Name"/>).</summary>
    public string? Caption { get; init; }
}

/// <summary>Satır tipinin bir özelliğinin rapordaki başlığı, biçimi ya da gizliliği.</summary>
[AttributeUsage(AttributeTargets.Property, Inherited = true)]
public sealed class ReportFieldAttribute : Attribute
{
    /// <summary>Görünen ad.</summary>
    public string? Caption { get; init; }

    /// <summary>Varsayılan biçim (.NET biçim dizesi: <c>N2</c>, <c>d</c>).</summary>
    public string? Format { get; init; }

    /// <summary>Raporlarda kullanılamaz (ör. Id, TenantId, şifre hash'i).</summary>
    public bool Hidden { get; init; }
}
