// DataSources/ODataReportSource.cs: OData v4 veri kaynağı: HTTP üzerinden OData servisinden veri okur,
// $filter, $select, $orderby, $top, $skip sorgu seçeneklerini destekler.
using System.Globalization;
using System.Text;
using System.Text.Json;

namespace CanFx.Reporting;

/// <summary>
/// OData v4 veri kaynağı: HTTP üzerinden OData servisinden veri okur. <c>$filter</c>, <c>$select</c>,
/// <c>$orderby</c>, <c>$top</c>, <c>$skip</c> sorgu seçeneklerini destekler. Kimlik doğrulaması
/// <see cref="HttpClient"/> yapılandırmasıyla (DI, handler) sağlanır.
/// </summary>
public sealed class ODataReportSource : IReportDataSource, IReportRowSource
{
    private readonly string _name;
    private readonly string _baseUrl;
    private readonly string _entitySet;
    private readonly HttpClient _httpClient;
    private readonly ReportSourceOptions _sourceOptions;

    /// <param name="name">Kaynağın adı.</param>
    /// <param name="fields">Alanlar (OData özellik adlarıyla eşleşmeli).</param>
    /// <param name="httpClient">OData servisine bağlanacak HTTP istemcisi.</param>
    /// <param name="baseUrl">OData servis kök URL'si (ör. <c>https://services.odata.org/V4/Northwind/Northwind.svc</c>).</param>
    /// <param name="entitySet">Varlık kümesi adı (ör. <c>Products</c>).</param>
    /// <param name="options">Başlık, yetki, alan başlıkları.</param>
    public ODataReportSource(
        string name, IReadOnlyList<ReportField> fields, HttpClient httpClient,
        string baseUrl, string entitySet, ReportSourceOptions? options = null)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(name);
        ArgumentNullException.ThrowIfNull(fields);
        ArgumentNullException.ThrowIfNull(httpClient);
        ArgumentException.ThrowIfNullOrWhiteSpace(baseUrl);
        ArgumentException.ThrowIfNullOrWhiteSpace(entitySet);

        _name = name;
        _httpClient = httpClient;
        _baseUrl = baseUrl.TrimEnd('/');
        _entitySet = entitySet;
        _sourceOptions = options ?? new ReportSourceOptions();
        Fields = fields.Select(_sourceOptions.Describe).ToArray();
        Caption = _sourceOptions.Caption ?? name;
    }

    public string Name => _name;
    public string Caption { get; }
    public IReadOnlyList<ReportField> Fields { get; }
    public string? Permission => _sourceOptions.Permission;
    public IReadOnlyList<ReportMetric> Metrics => _sourceOptions.Metrics;

    public async Task<ReportResult> RunAsync(
        ReportDefinition definition, ReportEngine engine, IServiceProvider services, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(definition);
        ArgumentNullException.ThrowIfNull(engine);
        ReportDataSet dataSet = await LoadAsync(definition, cancellationToken).ConfigureAwait(false);
        return engine.Run(definition, dataSet);
    }

    public async Task<ReportDataSet> ReadRowsAsync(
        ReportDefinition definition, ReportEngine engine, IServiceProvider services, CancellationToken cancellationToken = default)
    {
        return await LoadAsync(definition, cancellationToken).ConfigureAwait(false);
    }

    /// <summary>OData servisinden veri yükler.</summary>
    private async Task<ReportDataSet> LoadAsync(ReportDefinition definition, CancellationToken cancellationToken)
    {
        string url = BuildUrl(definition);
        using HttpResponseMessage response = await _httpClient.GetAsync(url, cancellationToken).ConfigureAwait(false);
        response.EnsureSuccessStatusCode();

        using JsonDocument json = await JsonDocument.ParseAsync(
            await response.Content.ReadAsStreamAsync(cancellationToken).ConfigureAwait(false),
            cancellationToken: cancellationToken).ConfigureAwait(false);

        return ParseResponse(json);
    }

    // ================================================================ URL oluşturma

    private string BuildUrl(ReportDefinition definition)
    {
        var sb = new StringBuilder($"{_baseUrl}/{_entitySet}");
        var queryParts = new List<string>();

        // $select: yalnızca tanımlı alanlar
        string select = string.Join(",", Fields.Where(f => !f.IsCalculated).Select(f => f.Name));
        if (!string.IsNullOrEmpty(select))
            queryParts.Add($"$select={select}");

        // $filter: rapor filtrelerinden OData $filter ifadesi
        if (definition.Filters is { Count: > 0 } filters)
        {
            string? filter = BuildFilter(filters);
            if (!string.IsNullOrEmpty(filter))
                queryParts.Add($"$filter={Uri.EscapeDataString(filter)}");
        }

        // $top
        if (definition.Rows is { Count: > 0 } rows)
        {
            ReportDimension first = rows[0];
            if (first.Top is > 0 and var top)
                queryParts.Add($"$top={top}");
        }

        // $orderby
        if (definition.Rows is { Count: > 0 } rowDims)
        {
            var orderParts = new List<string>();
            foreach (ReportDimension dim in rowDims)
            {
                string direction = dim.Sort is DimensionSort.KeyDescending or DimensionSort.MeasureDescending ? " desc" : "";
                orderParts.Add($"{dim.Field}{direction}");
            }
            if (orderParts.Count > 0)
                queryParts.Add($"$orderby={string.Join(",", orderParts)}");
        }

        if (queryParts.Count > 0)
            sb.Append('?').Append(string.Join("&", queryParts));

        return sb.ToString();
    }

    /// <summary>Rapor filtrelerinden OData $filter ifadesi üretir.</summary>
    private static string? BuildFilter(IReadOnlyList<ReportFilter> filters)
    {
        var parts = new List<string>();
        foreach (ReportFilter filter in filters)
        {
            string? part = filter.Operator switch
            {
                FilterOperator.Equal when filter.Values is [{ } v] =>
                    $"{filter.Field} eq {FormatValue(v)}",
                FilterOperator.NotEqual when filter.Values is [{ } v] =>
                    $"{filter.Field} ne {FormatValue(v)}",
                FilterOperator.GreaterThan when filter.Values is [{ } v] =>
                    $"{filter.Field} gt {FormatValue(v)}",
                FilterOperator.GreaterThanOrEqual when filter.Values is [{ } v] =>
                    $"{filter.Field} ge {FormatValue(v)}",
                FilterOperator.LessThan when filter.Values is [{ } v] =>
                    $"{filter.Field} lt {FormatValue(v)}",
                FilterOperator.LessThanOrEqual when filter.Values is [{ } v] =>
                    $"{filter.Field} le {FormatValue(v)}",
                FilterOperator.Between when filter.Values is [{ } from, { } to] =>
                    $"{filter.Field} ge {FormatValue(from)} and {filter.Field} le {FormatValue(to)}",
                FilterOperator.Contains when filter.Values is [{ } v] =>
                    $"contains({filter.Field},{FormatValue(v)})",
                FilterOperator.StartsWith when filter.Values is [{ } v] =>
                    $"startswith({filter.Field},{FormatValue(v)})",
                FilterOperator.In when filter.Values is { Count: > 0 } =>
                    $"{filter.Field} in ({string.Join(",", filter.Values.Where(v => v is not null).Select(v => FormatValue(v!)))})",
                FilterOperator.IsNull => $"{filter.Field} eq null",
                FilterOperator.IsNotNull => $"{filter.Field} ne null",
                _ => null,
            };

            if (part is not null)
                parts.Add(part);
        }

        return parts.Count > 0 ? string.Join(" and ", parts) : null;
    }

    /// <summary>OData değer biçimlendirme: metin tek tırnak, sayı doğrudan, tarih ISO 8601.</summary>
    private static string FormatValue(object value) => value switch
    {
        string s => $"'{s.Replace("'", "''")}'",
        DateTime dt => dt.ToString("yyyy-MM-ddTHH:mm:ssZ", CultureInfo.InvariantCulture),
        DateTimeOffset dto => dto.ToString("yyyy-MM-ddTHH:mm:ssZ", CultureInfo.InvariantCulture),
        bool b => b ? "true" : "false",
        IConvertible c => c.ToString(CultureInfo.InvariantCulture),
        _ => $"'{value}'",
    };

    // ================================================================ yanıt ayrıştırma

    /// <summary>OData JSON yanıtını ayrıştırır: <c>value</c> dizisinden satırlar.</summary>
    private ReportDataSet ParseResponse(JsonDocument json)
    {
        var rows = new List<object?[]>();

        if (json.RootElement.TryGetProperty("value", out JsonElement valueArray) && valueArray.ValueKind == JsonValueKind.Array)
        {
            foreach (JsonElement item in valueArray.EnumerateArray())
            {
                var row = new object?[Fields.Count];
                for (int i = 0; i < Fields.Count; i++)
                {
                    ReportField field = Fields[i];
                    if (field.IsCalculated)
                        continue;

                    if (item.TryGetProperty(field.Name, out JsonElement prop))
                        row[i] = ConvertJsonValue(prop, field.Type);
                }
                rows.Add(row);
            }
        }

        return new ReportDataSet(Fields, rows);
    }

    /// <summary>JSON değerini rapor tipine dönüştürür.</summary>
    private static object? ConvertJsonValue(JsonElement element, ReportDataType type)
    {
        if (element.ValueKind == JsonValueKind.Null || element.ValueKind == JsonValueKind.Undefined)
            return null;

        return type switch
        {
            ReportDataType.Number => element.ValueKind == JsonValueKind.Number
                ? element.GetDecimal()
                : decimal.TryParse(element.GetString(), NumberStyles.Any, CultureInfo.InvariantCulture, out decimal d) ? d : null,
            ReportDataType.Boolean => element.ValueKind == JsonValueKind.True || element.ValueKind == JsonValueKind.False
                ? element.GetBoolean()
                : null,
            ReportDataType.Date => element.ValueKind == JsonValueKind.String
                && DateTime.TryParse(element.GetString(), CultureInfo.InvariantCulture, DateTimeStyles.RoundtripKind, out DateTime dt)
                ? dt : null,
            _ => element.GetString(),
        };
    }
}
