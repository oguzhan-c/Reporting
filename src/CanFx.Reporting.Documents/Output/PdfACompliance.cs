// Output/PdfACompliance.cs: PDF/A uyumluluk seviyeleri ve sarmalayıcı: PDF/A-1b, PDF/A-2b, PDF/A-3b.
using System.Globalization;
using System.Net;
using System.Text;

namespace CanFx.Reporting.Documents;

/// <summary>PDF/A uyumluluk seviyesi (ISO 19005).</summary>
[System.Text.Json.Serialization.JsonConverter(typeof(System.Text.Json.Serialization.JsonStringEnumConverter<PdfALevel>))]
public enum PdfALevel
{
    /// <summary>Uyumluluk yok: standart PDF 1.7.</summary>
    None,

    /// <summary>PDF/A-1b (ISO 19005-1, B düzeyi): XMP, sRGB çıktı amacı, işaretleme bilgisi. Saydamlık yasak.</summary>
    PdfA1b,

    /// <summary>PDF/A-2b (ISO 19005-2, B düzeyi): 1b + saydamlık ve JPEG2000 desteği.</summary>
    PdfA2b,

    /// <summary>PDF/A-3b (ISO 19005-3, B düzeyi): 2b + gömülü dosya (ek) desteği.</summary>
    PdfA3b,
}

/// <summary>
/// Mevcut PDF üretim akışını PDF/A uyumlu hale getiren sarmalayıcı: seviyeye göre XMP üst verisini,
/// sRGB ICC profili çıktı amacını, işaretleme bilgisini ve katalog girişlerini düzenler.
/// <para>
/// PDF/A-1b: XMP + OutputIntent (sRGB) + MarkInfo + katalog Metadata akışı.
/// PDF/A-2b: 1b + saydamlık grubu desteği (sayfa grubunu ekler).
/// PDF/A-3b: 2b + gömülü dosya (AF ve ilişkilendirilmiş dosya akışları).
/// </para>
/// </summary>
public sealed class PdfAWriter
{
    private readonly PdfALevel _level;
    private readonly string _title;
    private readonly string _producer;
    private readonly DateTimeOffset _created;
    private readonly PdfExportOptions _options;
    private readonly List<PdfAEmbeddedFile> _embeddedFiles = [];

    /// <summary>Yeni PDF/A sarmalayıcısı oluşturur.</summary>
    /// <param name="level">Hedef PDF/A seviyesi.</param>
    /// <param name="title">Belge başlığı.</param>
    /// <param name="created">Oluşturma zamanı.</param>
    /// <param name="options">PDF seçenekleri (yazar, konu vb.).</param>
    /// <param name="producer">Üreten uygulama adı.</param>
    public PdfAWriter(PdfALevel level, string title, DateTimeOffset created, PdfExportOptions options, string producer = "CanFx.Reporting")
    {
        ArgumentNullException.ThrowIfNull(options);
        if (level == PdfALevel.None)
            throw new ArgumentException(ReportText.Get("PdfALevel.None ile PdfAWriter kullanılamaz; standart PDF üreticisini kullanın."), nameof(level));
        _level = level;
        _title = title ?? string.Empty;
        _created = created;
        _options = options;
        _producer = producer;
    }

    /// <summary>Hedef uyumluluk seviyesi.</summary>
    public PdfALevel Level => _level;

    /// <summary>PDF/A-3b'de gömülecek dosya ekler; diğer seviyelerde yok sayılır.</summary>
    /// <param name="name">Dosya adı (ör. <c>fatura.xml</c>).</param>
    /// <param name="mimeType">MIME tipi (ör. <c>application/xml</c>).</param>
    /// <param name="data">Dosya içeriği.</param>
    /// <param name="relationship">İlişki türü (ör. <c>Source</c>, <c>Data</c>, <c>Alternative</c>; varsayılan <c>Data</c>).</param>
    public void AddEmbeddedFile(string name, string mimeType, byte[] data, string relationship = "Data")
    {
        if (_level != PdfALevel.PdfA3b)
            return;
        ArgumentNullException.ThrowIfNull(name);
        ArgumentNullException.ThrowIfNull(data);
        _embeddedFiles.Add(new PdfAEmbeddedFile(name, mimeType, data, relationship));
    }

    /// <summary>Gömülü dosyalar (yalnızca PDF/A-3b).</summary>
    public IReadOnlyList<PdfAEmbeddedFile> EmbeddedFiles => _embeddedFiles;

    /// <summary>Seviyeye uygun XMP üst verisini üretir.</summary>
    public string BuildXmpMetadata()
    {
        string date = _created.UtcDateTime.ToString("yyyy-MM-dd'T'HH:mm:ss'Z'", CultureInfo.InvariantCulture);
        static string X(string value) => WebUtility.HtmlEncode(value);

        (int part, string conformance) = _level switch
        {
            PdfALevel.PdfA1b => (1, "B"),
            PdfALevel.PdfA2b => (2, "B"),
            PdfALevel.PdfA3b => (3, "B"),
            _ => (2, "B"),
        };

        var xmp = new StringBuilder()
            .Append("<?xpacket begin=\"\uFEFF\" id=\"W5M0MpCehiHzreSzNTczkc9d\"?>\n")
            .Append("<x:xmpmeta xmlns:x=\"adobe:ns:meta/\"><rdf:RDF xmlns:rdf=\"http://www.w3.org/1999/02/22-rdf-syntax-ns#\">")
            .Append("<rdf:Description rdf:about=\"\"")
            .Append(" xmlns:pdfaid=\"http://www.aiim.org/pdfa/ns/id/\"")
            .Append(" xmlns:dc=\"http://purl.org/dc/elements/1.1/\"")
            .Append(" xmlns:xmp=\"http://ns.adobe.com/xap/1.0/\"")
            .Append(" xmlns:pdf=\"http://ns.adobe.com/pdf/1.3/\"")
            .Append(" xmlns:pdfaExtension=\"http://www.aiim.org/pdfa/ns/extension/\"")
            .Append(" xmlns:pdfaSchema=\"http://www.aiim.org/pdfa/ns/schema#\"")
            .Append(" xmlns:pdfaProperty=\"http://www.aiim.org/pdfa/ns/property#\"")
            .Append('>');

        // PDF/A kimlik bilgisi
        xmp.Append(CultureInfo.InvariantCulture, $"<pdfaid:part>{part}</pdfaid:part>");
        xmp.Append($"<pdfaid:conformance>{conformance}</pdfaid:conformance>");

        // Dublin Core
        xmp.Append("<dc:format>application/pdf</dc:format>");
        xmp.Append("<dc:title><rdf:Alt><rdf:li xml:lang=\"x-default\">").Append(X(_title)).Append("</rdf:li></rdf:Alt></dc:title>");
        if (!string.IsNullOrWhiteSpace(_options.Author))
            xmp.Append("<dc:creator><rdf:Seq><rdf:li>").Append(X(_options.Author)).Append("</rdf:li></rdf:Seq></dc:creator>");
        if (!string.IsNullOrWhiteSpace(_options.Subject))
            xmp.Append("<dc:description><rdf:Alt><rdf:li xml:lang=\"x-default\">").Append(X(_options.Subject)).Append("</rdf:li></rdf:Alt></dc:description>");

        // PDF ve XMP
        if (!string.IsNullOrWhiteSpace(_options.Keywords))
            xmp.Append("<pdf:Keywords>").Append(X(_options.Keywords)).Append("</pdf:Keywords>");
        if (!string.IsNullOrWhiteSpace(_options.Creator))
            xmp.Append("<xmp:CreatorTool>").Append(X(_options.Creator)).Append("</xmp:CreatorTool>");
        xmp.Append("<pdf:Producer>").Append(X(_producer)).Append("</pdf:Producer>");
        xmp.Append("<xmp:CreateDate>").Append(date).Append("</xmp:CreateDate>");
        xmp.Append("<xmp:ModifyDate>").Append(date).Append("</xmp:ModifyDate>");

        return xmp.Append("</rdf:Description></rdf:RDF></x:xmpmeta>\n<?xpacket end=\"w\"?>").ToString();
    }

    /// <summary>sRGB ICC profili (sürüm 2.1): <see cref="PdfArchive.SrgbProfile"/> ile aynı profil.</summary>
    public byte[] BuildSrgbProfile() => PdfArchive.SrgbProfile();

    /// <summary>Katalog sözlüğüne eklenecek OutputIntent dizisi (PDF operatör dizesi).</summary>
    /// <param name="profileObjectNumber">ICC profil akışının nesne numarası.</param>
    public string BuildOutputIntentEntry(int profileObjectNumber) =>
        string.Create(CultureInfo.InvariantCulture,
            $"/OutputIntents [<< /Type /OutputIntent /S /GTS_PDFA1 /OutputConditionIdentifier (sRGB IEC61966-2.1) /Info (sRGB IEC61966-2.1) /DestOutputProfile {profileObjectNumber} 0 R >>]");

    /// <summary>MarkInfo sözlüğü (kataloga eklenir).</summary>
    public static string BuildMarkInfoEntry() => "/MarkInfo << /Marked true >>";

    /// <summary>Katalog Metadata referansı.</summary>
    /// <param name="metadataObjectNumber">XMP akışının nesne numarası.</param>
    public static string BuildMetadataEntry(int metadataObjectNumber) =>
        string.Create(CultureInfo.InvariantCulture, $"/Metadata {metadataObjectNumber} 0 R");

    /// <summary>
    /// PDF/A-2b ve 3b'de sayfa grubu kaynağına saydamlık grubu (transparency group) eklenmeli:
    /// sayfa sözlüğüne <c>/Group</c> girişi.
    /// </summary>
    public string BuildPageGroupEntry() => _level != PdfALevel.PdfA1b
        ? "/Group << /Type /Group /S /Transparency /CS /DeviceRGB >>"
        : string.Empty;

    /// <summary>Saydamlık desteği var mı (PDF/A-2b, 3b).</summary>
    public bool SupportsTransparency => _level != PdfALevel.PdfA1b;

    /// <summary>Gömülü dosya desteği var mı (yalnızca PDF/A-3b).</summary>
    public bool SupportsEmbeddedFiles => _level == PdfALevel.PdfA3b;

    /// <summary>
    /// PDF/A-3b'de gömülü dosyalar için katalog girişlerini üretir:
    /// <c>/AF</c> (ilişkilendirilmiş dosyalar dizisi) ve <c>/Names &lt;&lt; /EmbeddedFiles ... &gt;&gt;</c>.
    /// </summary>
    /// <param name="firstFileObjectNumber">İlk dosya belirtim sözlüğünün nesne numarası.</param>
    public string BuildEmbeddedFilesCatalogEntries(int firstFileObjectNumber)
    {
        if (_level != PdfALevel.PdfA3b || _embeddedFiles.Count == 0)
            return string.Empty;

        var af = new StringBuilder("/AF [");
        var names = new StringBuilder("/Names << /EmbeddedFiles << /Names [");
        for (int i = 0; i < _embeddedFiles.Count; i++)
        {
            int specNumber = firstFileObjectNumber + (i * 2); // her dosya: belirtim + akış
            af.Append(CultureInfo.InvariantCulture, $"{specNumber} 0 R ");
            names.Append(CultureInfo.InvariantCulture, $"({_embeddedFiles[i].Name}) {specNumber} 0 R ");
        }

        af.Append(']');
        names.Append("] >> >>");
        return $"{af} {names}";
    }

    /// <summary>Seviyeye göre PDF sürümü: 1b -> 1.4, 2b/3b -> 1.7.</summary>
    public string PdfVersion => _level == PdfALevel.PdfA1b ? "1.4" : "1.7";

    /// <summary>
    /// Doğrulama: PDF/A için bütün yazı tiplerinin gömülü olması, şifreleme olmaması gerekir.
    /// Başarısızsa <see cref="ReportDefinitionException"/> fırlatır.
    /// </summary>
    /// <param name="hasUnembeddedFonts">Gömülmeyen yazı tipi var mı.</param>
    /// <param name="encrypted">Şifreleme etkin mi.</param>
    public void Validate(bool hasUnembeddedFonts, bool encrypted)
    {
        if (encrypted)
            throw new ReportDefinitionException(ReportText.Get("PDF/A parola ya da izin kısıtlamasıyla birlikte kullanılamaz."));
        if (hasUnembeddedFonts)
            throw new ReportDefinitionException(ReportText.Get("PDF/A için bütün yazı tipleri gömülü olmalı: rapora TrueType yazı tipi verin (Font, AddFonts)."));
    }
}

/// <summary>PDF/A-3b'de gömülecek dosya.</summary>
/// <param name="Name">Dosya adı.</param>
/// <param name="MimeType">MIME tipi.</param>
/// <param name="Data">Dosya içeriği.</param>
/// <param name="Relationship">AFRelationship değeri (<c>Source</c>, <c>Data</c>, <c>Alternative</c> vb.).</param>
public sealed record PdfAEmbeddedFile(string Name, string MimeType, byte[] Data, string Relationship = "Data");

/// <summary><see cref="PdfExportOptions"/> için PDF/A seviye uzantıları.</summary>
public static class PdfExportOptionsPdfAExtensions
{
    /// <summary>Seçeneklerdeki PDF/A seviyesini belirler: eski <c>PdfA = true</c> geriye uyumlu olarak <see cref="PdfALevel.PdfA2b"/> döner.</summary>
    public static PdfALevel GetPdfALevel(this PdfExportOptions options)
    {
        ArgumentNullException.ThrowIfNull(options);
        if (options.PdfALevel != PdfALevel.None)
            return options.PdfALevel;
        // Geriye uyumluluk: eski PdfA = true ise PdfA2b olarak davran.
        return options.PdfA == true ? PdfALevel.PdfA2b : PdfALevel.None;
    }
}
