// Fonts/ReportFontCollection.cs: raporlarda kullanılacak TrueType yazı tipleri (PDF'e alt küme olarak gömülür).
using System.Collections.Concurrent;

namespace CanFx.Reporting.Documents;

/// <summary>
/// Raporların yazı tipleri. Aile adıyla eklenir (düz, kalın, eğik, kalın eğik); rapor <see cref="ReportDocument.Font"/>,
/// biçim <see cref="ReportStyle.FontFamily"/> ya da öğe <see cref="TextItem.FontFamily"/> ile seçer. Metin bu yazı tipinin
/// ölçüleriyle kaydırılır; PDF'e yalnızca kullanılan glifler gömülür (Type0 / Identity-H, ToUnicode: metin seçilip
/// kopyalanabilir, aranabilir). Eklenmemiş aile istenirse standart Helvetica kullanılır (Türkçe dışı harfler basılamaz).
/// </summary>
/// <example>
/// <code>
/// var fonts = new ReportFontCollection()
///     .AddFile("Noto Sans", "Fonts/NotoSans-Regular.ttf", bold: "Fonts/NotoSans-Bold.ttf");
/// builder.Services.AddCanReporting().AddDocuments(typeof(Program).Assembly).AddFonts(fonts);
/// </code>
/// </example>
public sealed class ReportFontCollection
{
    internal static readonly ReportFontCollection None = new();

    // Çalışırken eklenebilir (Google Fonts arka planda iner): eşzamanlı okuma / yazma.
    private readonly ConcurrentDictionary<string, Family> _families = new(StringComparer.OrdinalIgnoreCase);

    /// <summary>Eklenen aileler.</summary>
    public IReadOnlyCollection<string> Families => [.. _families.Keys];

    /// <summary>Aileyi ekler (aynı ad yeniden eklenirse değiştirilir).</summary>
    /// <exception cref="ReportDefinitionException">Dosya TrueType değil ya da bozuk.</exception>
    public ReportFontCollection Add(string family, byte[] regular, byte[]? bold = null, byte[]? italic = null, byte[]? boldItalic = null)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(family);
        ArgumentNullException.ThrowIfNull(regular);
        _families[family.Trim()] = new Family(
            new TrueTypeFont(regular),
            bold is null ? null : new TrueTypeFont(bold),
            italic is null ? null : new TrueTypeFont(italic),
            boldItalic is null ? null : new TrueTypeFont(boldItalic));
        return this;
    }

    /// <summary>Aileyi dosyalardan ekler.</summary>
    public ReportFontCollection AddFile(string family, string regular, string? bold = null, string? italic = null, string? boldItalic = null)
    {
        ArgumentNullException.ThrowIfNull(regular);
        static byte[]? Read(string? path) => path is null ? null : File.ReadAllBytes(path);
        return Add(family, File.ReadAllBytes(regular), Read(bold), Read(italic), Read(boldItalic));
    }

    /// <summary>
    /// Klasördeki bütün <c>.ttf</c> dosyaları: aile adı ve kesim (kalın, eğik) dosyanın kendisinden okunur (name tablosu).
    /// Aynı ailenin ilk düz kesimi yoksa ilk dosyası düz sayılır. Okunamayan dosya atlanmaz: hata verir.
    /// </summary>
    /// <returns>Eklenen aileler.</returns>
    public IReadOnlyList<string> AddDirectory(string directory)
    {
        ArgumentNullException.ThrowIfNull(directory);
        var faces = new List<TrueTypeFont>();
        foreach (string file in Directory.EnumerateFiles(directory, "*.ttf", SearchOption.TopDirectoryOnly).Order(StringComparer.OrdinalIgnoreCase))
            faces.Add(new TrueTypeFont(File.ReadAllBytes(file)));

        var added = new List<string>();
        foreach (IGrouping<string, TrueTypeFont> family in faces.GroupBy(f => f.FamilyName, StringComparer.OrdinalIgnoreCase))
        {
            TrueTypeFont? Pick(bool bold, bool italic) => family.FirstOrDefault(f => f.IsBold == bold && f.IsItalic == italic);
            TrueTypeFont regular = Pick(false, false) ?? family.First();
            _families[family.Key] = new Family(regular, Pick(true, false), Pick(false, true), Pick(true, true));
            added.Add(family.Key);
        }

        return added;
    }

    public bool Contains(string family) => _families.ContainsKey(family);

    /// <summary>Ailenin istenen kesimi; yoksa en yakını (kalın eğik → kalın → eğik → düz). Aile yoksa <see langword="null"/>.</summary>
    internal TrueTypeFont? Face(string? family, bool bold, bool italic)
    {
        if (string.IsNullOrWhiteSpace(family) || !_families.TryGetValue(family, out Family? found))
            return null;
        return (bold, italic) switch
        {
            (true, true) => found.BoldItalic ?? found.Bold ?? found.Italic ?? found.Regular,
            (true, false) => found.Bold ?? found.Regular,
            (false, true) => found.Italic ?? found.Regular,
            _ => found.Regular,
        };
    }

    private sealed record Family(TrueTypeFont Regular, TrueTypeFont? Bold, TrueTypeFont? Italic, TrueTypeFont? BoldItalic);
}
