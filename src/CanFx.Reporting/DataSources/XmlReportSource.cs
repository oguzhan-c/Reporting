// DataSources/XmlReportSource.cs: XML kaynağı: belge, dosya veya metin XML'den satır okur; XPath ile düğüm seçimi,
// iç içe yapıyı tabloya düzleştirme, öznitelikleri alan olarak kullanma.
using System.Globalization;
using System.Xml.Linq;
using System.Xml.XPath;

namespace CanFx.Reporting;

/// <summary>
/// XML kaynağı: belge kancadan (metin, dosya, akış) her çalıştırmada okunur; düğümler <c>nodesXPath</c>
/// XPath ifadesiyle seçilir, alanlar eleman ve öznitelik yollarıyla okunur. Tarih alanları ISO 8601 metinden,
/// sayılar InvariantCulture ile ayrıştırılır; tip alan tanımında belirtilir ya da değerlerden otomatik sezilir.
/// </summary>
public sealed class XmlReportSource : RowsReportSource
{
    /// <param name="name">Kaynağın adı.</param>
    /// <param name="fields">Alanlar ve XML yolları.</param>
    /// <param name="xml">XML belgesini getiren kanca (her çalıştırmada).</param>
    /// <param name="nodesXPath">Satırların seçildiği XPath ifadesi (ör. <c>/root/item</c>, <c>//order</c>); boşsa kök elemanın çocukları.</param>
    /// <param name="options">Başlık, yetki, alan başlıkları.</param>
    public XmlReportSource(
        string name, IReadOnlyList<ReportXmlField> fields, Func<ReportSourceContext, CancellationToken, Task<Stream>> xml,
        string? nodesXPath = null, ReportSourceOptions? options = null)
        : base(name, fields.Select(f => f.ToField()).ToArray(), async (context, cancellationToken) =>
        {
            Stream stream = await xml(context, cancellationToken).ConfigureAwait(false);
            await using (stream.ConfigureAwait(false))
            {
                XDocument document = await XDocument.LoadAsync(stream, LoadOptions.None, cancellationToken).ConfigureAwait(false);
                return ReadNodes(document, fields, nodesXPath, name);
            }
        }, options)
    {
    }

    /// <summary>Alanları otomatik sezip alan tanımlarını döndüren yardımcı: ilk N satırdan tip ve yol çıkarılır.</summary>
    public static IReadOnlyList<ReportXmlField> DetectFields(XDocument document, string? nodesXPath = null, int sampleSize = 100)
    {
        ArgumentNullException.ThrowIfNull(document);
        IEnumerable<XElement> nodes = SelectNodes(document, nodesXPath);
        var fieldMap = new Dictionary<string, ReportDataType?>(StringComparer.OrdinalIgnoreCase);
        var fieldOrder = new List<string>();
        int count = 0;

        foreach (XElement node in nodes)
        {
            if (++count > sampleSize) break;

            // Öznitelikler
            foreach (XAttribute attr in node.Attributes().Where(a => !a.IsNamespaceDeclaration))
            {
                string path = "@" + attr.Name.LocalName;
                ReportDataType detected = DetectType(attr.Value);
                MergeType(fieldMap, fieldOrder, path, detected);
            }

            // Çocuk elemanlar (yalnızca yaprak; iç içe elemanlar düzleştirilir)
            CollectLeafPaths(node, "", fieldMap, fieldOrder);
        }

        return fieldOrder.Select(path =>
        {
            ReportDataType type = fieldMap.GetValueOrDefault(path) ?? ReportDataType.String;
            string fieldName = PathToFieldName(path);
            return new ReportXmlField(fieldName, type, path);
        }).ToArray();
    }

    // ================================================================ iç yardımcılar

    /// <summary>XPath ile ya da kök elemanın çocuklarıyla düğüm seçimi.</summary>
    private static IEnumerable<XElement> SelectNodes(XDocument document, string? nodesXPath)
    {
        if (string.IsNullOrWhiteSpace(nodesXPath))
            return document.Root?.Elements() ?? [];

        return document.XPathSelectElements(nodesXPath);
    }

    /// <summary>Düğümlerden satırlar: alan sırasında değerler.</summary>
    internal static List<object?[]> ReadNodes(XDocument document, IReadOnlyList<ReportXmlField> fields, string? nodesXPath, string source)
    {
        IEnumerable<XElement> nodes = SelectNodes(document, nodesXPath);
        var rows = new List<object?[]>();

        foreach (XElement node in nodes)
        {
            var row = new object?[fields.Count];
            for (int i = 0; i < fields.Count; i++)
            {
                ReportXmlField field = fields[i];
                string path = field.Path ?? field.Name;

                if (field.Items is { Count: > 0 } items)
                {
                    // İç içe koleksiyon: çocuk elemanlardan ReportDataSet
                    IEnumerable<XElement> children = ResolveElements(node, path);
                    var childRows = new List<object?[]>();
                    foreach (XElement child in children)
                    {
                        var childRow = new object?[items.Count];
                        for (int j = 0; j < items.Count; j++)
                        {
                            string childPath = items[j].Path ?? items[j].Name;
                            childRow[j] = ReadValue(child, childPath, items[j].Type);
                        }
                        childRows.Add(childRow);
                    }
                    row[i] = new ReportDataSet(field.ToField().Items!, childRows);
                }
                else
                {
                    row[i] = ReadValue(node, path, field.Type);
                }
            }
            rows.Add(row);
        }

        return rows;
    }

    /// <summary>Tek bir değer okur: öznitelik (@ad), çocuk eleman yolu (nokta ile ayrılmış) veya doğrudan metin.</summary>
    private static object? ReadValue(XElement element, string path, ReportDataType type)
    {
        string? text = ResolvePath(element, path);
        if (text is null) return null;
        return ConvertValue(text, type);
    }

    /// <summary>Yoldan metin değerini çözümler.</summary>
    private static string? ResolvePath(XElement element, string path)
    {
        if (string.IsNullOrEmpty(path))
            return element.Value;

        // Öznitelik: @attrName (doğrudan)
        if (path.StartsWith('@'))
        {
            return element.Attribute(XName.Get(path[1..]))?.Value;
        }

        // Yolda öznitelik: child.@attr veya child.grandchild.@attr
        int attrIndex = path.IndexOf(".@", StringComparison.Ordinal);
        if (attrIndex >= 0)
        {
            string elemPath = path[..attrIndex];
            string attrName = path[(attrIndex + 2)..];
            XElement? target = ResolveElement(element, elemPath);
            return target?.Attribute(XName.Get(attrName))?.Value;
        }

        // Eleman yolu: child.grandchild
        XElement? resolved = ResolveElement(element, path);
        return resolved?.Value;
    }

    /// <summary>Nokta ayırmalı yoldan tek eleman çözümler.</summary>
    private static XElement? ResolveElement(XElement element, string path)
    {
        XElement? current = element;
        foreach (string part in path.Split('.', StringSplitOptions.RemoveEmptyEntries))
        {
            if (current is null) return null;
            current = current.Element(XName.Get(part));
        }
        return current;
    }

    /// <summary>Nokta ayırmalı yoldan çocuk eleman koleksiyonu çözümler (son segmentin tüm çocukları).</summary>
    private static IEnumerable<XElement> ResolveElements(XElement element, string path)
    {
        string[] parts = path.Split('.', StringSplitOptions.RemoveEmptyEntries);
        if (parts.Length == 0)
            return element.Elements();

        XElement? current = element;
        for (int i = 0; i < parts.Length - 1; i++)
        {
            current = current?.Element(XName.Get(parts[i]));
            if (current is null) return [];
        }

        return current?.Elements(XName.Get(parts[^1])) ?? [];
    }

    /// <summary>Metin değerini belirtilen tipe dönüştürür.</summary>
    private static object? ConvertValue(string text, ReportDataType type)
    {
        if (string.IsNullOrWhiteSpace(text)) return null;

        return type switch
        {
            ReportDataType.Number =>
                decimal.TryParse(text, NumberStyles.Number | NumberStyles.AllowExponent, CultureInfo.InvariantCulture, out decimal number) ? number : null,
            ReportDataType.Boolean =>
                text.Equals("true", StringComparison.OrdinalIgnoreCase) || text == "1" ? (object)true
                : text.Equals("false", StringComparison.OrdinalIgnoreCase) || text == "0" ? false
                : null,
            ReportDataType.Date =>
                DateTime.TryParse(text, CultureInfo.InvariantCulture, DateTimeStyles.RoundtripKind, out DateTime date) ? date : null,
            _ => text,
        };
    }

    /// <summary>Metin değerinden tipi sezer.</summary>
    private static ReportDataType DetectType(string text)
    {
        if (string.IsNullOrWhiteSpace(text)) return ReportDataType.String;
        if (text.Equals("true", StringComparison.OrdinalIgnoreCase) || text.Equals("false", StringComparison.OrdinalIgnoreCase))
            return ReportDataType.Boolean;
        if (decimal.TryParse(text, NumberStyles.Number | NumberStyles.AllowExponent, CultureInfo.InvariantCulture, out _))
            return ReportDataType.Number;
        if (DateTime.TryParse(text, CultureInfo.InvariantCulture, DateTimeStyles.RoundtripKind, out _))
            return ReportDataType.Date;
        return ReportDataType.String;
    }

    /// <summary>Yaprak elemanların yollarını toplar (iç içe yapıları düzleştirir).</summary>
    private static void CollectLeafPaths(XElement element, string prefix, Dictionary<string, ReportDataType?> fieldMap, List<string> fieldOrder)
    {
        foreach (XElement child in element.Elements())
        {
            string currentPath = string.IsNullOrEmpty(prefix) ? child.Name.LocalName : prefix + "." + child.Name.LocalName;

            if (!child.HasElements)
            {
                // Yaprak eleman
                ReportDataType detected = DetectType(child.Value);
                MergeType(fieldMap, fieldOrder, currentPath, detected);

                // Yaprak elemanın öznitelikleri de alan olur
                foreach (XAttribute attr in child.Attributes().Where(a => !a.IsNamespaceDeclaration))
                {
                    string attrPath = currentPath + ".@" + attr.Name.LocalName;
                    ReportDataType attrType = DetectType(attr.Value);
                    MergeType(fieldMap, fieldOrder, attrPath, attrType);
                }
            }
            else
            {
                // İç içe eleman: öznitelikleri ekle, çocuklarına in
                foreach (XAttribute attr in child.Attributes().Where(a => !a.IsNamespaceDeclaration))
                {
                    string attrPath = currentPath + ".@" + attr.Name.LocalName;
                    ReportDataType attrType = DetectType(attr.Value);
                    MergeType(fieldMap, fieldOrder, attrPath, attrType);
                }
                CollectLeafPaths(child, currentPath, fieldMap, fieldOrder);
            }
        }
    }

    /// <summary>Tip birleştirme: farklı tipler görülürse String'e döner.</summary>
    private static void MergeType(Dictionary<string, ReportDataType?> map, List<string> order, string path, ReportDataType type)
    {
        if (!map.TryGetValue(path, out ReportDataType? existing))
        {
            map[path] = type;
            order.Add(path);
        }
        else if (existing != type)
        {
            map[path] = ReportDataType.String; // karışık tipler: metin
        }
    }

    /// <summary>XML yolundan alan adı üretir: nokta ve @ işaretleri camelCase'e dönüştürülür.</summary>
    private static string PathToFieldName(string path)
    {
        string cleaned = path.Replace("@", "", StringComparison.Ordinal);
        string[] parts = cleaned.Split('.', StringSplitOptions.RemoveEmptyEntries);
        if (parts.Length == 0) return "field";
        string name = parts[0].ToLowerInvariant() + string.Concat(parts.Skip(1).Select(p =>
            p.Length == 0 ? "" : char.ToUpperInvariant(p[0]) + p[1..]));
        return char.IsDigit(name[0]) ? "f" + name : name;
    }
}

/// <summary>XML kaynağının alanı: ad, tip ve XML yolu (<c>child.grandchild</c>, <c>@attrName</c>, <c>child.@attr</c>).</summary>
/// <param name="Name">Raporlardaki adı.</param>
/// <param name="Type">Tipi.</param>
/// <param name="Path">XML yolu; boşsa adın kendisi. Öznitelik için <c>@ad</c> veya <c>eleman.@ad</c>.</param>
public sealed record ReportXmlField(string Name, ReportDataType Type, string? Path = null)
{
    /// <summary>İç içe eleman koleksiyonu (detay raporu DataMember): çocuk elemanların alanları.</summary>
    public IReadOnlyList<ReportXmlField>? Items { get; init; }

    internal ReportField ToField() => new(Name, Type) { Items = Items?.Select(i => i.ToField()).ToArray() };
}
