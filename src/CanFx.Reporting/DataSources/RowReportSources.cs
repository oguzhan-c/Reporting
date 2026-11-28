// DataSources/RowReportSources.cs: Bellekte hesaplanan kaynaklar: koşu başına satır kancası, JSON (metin / dosya / HTTP), SQL (ADO.NET), türetilmiş sorgu.
using System.Data;
using System.Data.Common;
using System.Globalization;
using System.Text.Json;
using Microsoft.Extensions.DependencyInjection;

namespace CanFx.Reporting;

/// <summary>Satırları okuyan kancanın bağlamı: isteğin servisleri ve raporun (çözülmüş) parametre değerleri.</summary>
/// <param name="Services">İsteğin servisleri (DbContext, HttpClient, kullanıcı …).</param>
/// <param name="Parameters">Parametre değerleri (varsayılanlar uygulanmış): veriyi koşuya göre çekmek için.</param>
/// <param name="Fields">Kaynağın alanları.</param>
public sealed record ReportSourceContext(IServiceProvider Services, IReadOnlyDictionary<string, object?> Parameters, IReadOnlyList<ReportField> Fields);

/// <summary>
/// Satırları her çalıştırmada bir kancadan alan kaynak (DevExpress'teki DataSourceDemanded): kanca parametrelere göre
/// veriyi getirir (servis, API, dosya …); filtreler, hesaplanmış alanlar ve özetler bellekte uygulanır.
/// </summary>
public class RowsReportSource : IReportDataSource, IReportRowSource
{
    private readonly Func<ReportSourceContext, CancellationToken, Task<IEnumerable<object?[]>>> _rows;
    private readonly ReportSourceOptions _options;

    /// <param name="name">Kaynağın adı.</param>
    /// <param name="fields">Alanlar (satır dizileri bu sırada).</param>
    /// <param name="rows">Satırları getiren kanca.</param>
    /// <param name="options">Başlık, yetki, alan başlıkları, metrikler, en fazla satır.</param>
    public RowsReportSource(
        string name, IReadOnlyList<ReportField> fields, Func<ReportSourceContext, CancellationToken, Task<IEnumerable<object?[]>>> rows, ReportSourceOptions? options = null)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(name);
        ArgumentNullException.ThrowIfNull(fields);
        ArgumentNullException.ThrowIfNull(rows);
        Name = name;
        _rows = rows;
        _options = options ?? new ReportSourceOptions();
        Fields = fields.Select(_options.Describe).ToArray();
        Caption = _options.Caption ?? name;
    }

    public string Name { get; }

    public string Caption { get; }

    public IReadOnlyList<ReportField> Fields { get; }

    public string? Permission => _options.Permission;

    public IReadOnlyList<ReportMetric> Metrics => _options.Metrics;

    public async Task<ReportResult> RunAsync(ReportDefinition definition, ReportEngine engine, IServiceProvider services, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(definition);
        ArgumentNullException.ThrowIfNull(engine);
        return engine.Run(definition, await LoadAsync(definition, services, cancellationToken).ConfigureAwait(false));
    }

    public async Task<ReportDataSet> ReadRowsAsync(ReportDefinition definition, ReportEngine engine, IServiceProvider services, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(definition);
        ArgumentNullException.ThrowIfNull(engine);
        return engine.Filter(definition, await LoadAsync(definition, services, cancellationToken).ConfigureAwait(false));
    }

    private async Task<ReportDataSet> LoadAsync(ReportDefinition definition, IServiceProvider services, CancellationToken cancellationToken)
    {
        var rows = new List<object?[]>();
        foreach (object?[] row in await _rows(new ReportSourceContext(services, definition.ParameterValues, Fields), cancellationToken).ConfigureAwait(false))
        {
            if (rows.Count >= _options.MaxRows)
                throw new ReportDefinitionException(ReportText.Format("Rapor {0:N0} satırdan fazlasını okuyor: filtreyi daralt.", _options.MaxRows));
            if (row.Length != Fields.Count)
                throw new ReportDefinitionException(ReportText.Format("'{0}' kaynağının satırında {1} değer var, {2} alan bekleniyordu.", Name, row.Length, Fields.Count));
            rows.Add(row);
        }

        return new ReportDataSet(Fields, rows);
    }
}

/// <summary>JSON kaynağının alanı: ad, tip ve satır nesnesindeki yol (<c>musteri.adres.il</c>; boşsa adın kendisi).</summary>
/// <param name="Name">Raporlardaki adı.</param>
/// <param name="Type">Tipi.</param>
/// <param name="Path">Satır nesnesindeki yol (noktalı; dizide sıra: <c>telefonlar.0</c>).</param>
public sealed record ReportJsonField(string Name, ReportDataType Type, string? Path = null)
{
    /// <summary>İç içe dizi alanı (detay raporu <c>DataMember</c>): dizideki nesnelerin alanları.</summary>
    public IReadOnlyList<ReportJsonField>? Items { get; init; }

    internal ReportField ToField() => new(Name, Type) { Items = Items?.Select(i => i.ToField()).ToArray() };
}

/// <summary>
/// JSON kaynağı: belge kancadan (metin, dosya, HTTP) her çalıştırmada okunur; satırlar <c>RowsPath</c>'teki dizi (boşsa
/// kök dizi), alanlar iç içe yollarla. Tarih alanları ISO 8601 metinden, sayılar sayı ya da sayı metninden okunur.
/// </summary>
public sealed class JsonReportSource : RowsReportSource
{
    /// <param name="name">Kaynağın adı.</param>
    /// <param name="fields">Alanlar ve yolları.</param>
    /// <param name="json">JSON belgesini getiren kanca (parametrelere göre adres kurulabilir).</param>
    /// <param name="rowsPath">Satır dizisinin yolu (ör. <c>data.items</c>); boşsa kök.</param>
    /// <param name="options">Başlık, yetki, alan başlıkları.</param>
    public JsonReportSource(
        string name, IReadOnlyList<ReportJsonField> fields, Func<ReportSourceContext, CancellationToken, Task<Stream>> json, string? rowsPath = null,
        ReportSourceOptions? options = null)
        : base(name, fields.Select(f => f.ToField()).ToArray(), async (context, cancellationToken) =>
        {
            Stream stream = await json(context, cancellationToken).ConfigureAwait(false);
            await using (stream.ConfigureAwait(false))
            {
                using JsonDocument document = await JsonDocument.ParseAsync(stream, cancellationToken: cancellationToken).ConfigureAwait(false);
                return Rows(document.RootElement, fields, rowsPath, name);
            }
        }, options)
    {
    }

    /// <summary>JSON'daki satırlar (alan sırasında değerler; iç içe diziler <see cref="ReportDataSet"/>).</summary>
    internal static List<object?[]> Rows(JsonElement root, IReadOnlyList<ReportJsonField> fields, string? rowsPath, string source)
    {
        JsonElement array = string.IsNullOrWhiteSpace(rowsPath) ? root : At(root, rowsPath) ?? default;
        if (array.ValueKind != JsonValueKind.Array)
            throw new ReportDefinitionException(ReportText.Format("'{0}' kaynağında satır dizisi bulunamadı ('{1}').", source, rowsPath ?? "$"));
        var rows = new List<object?[]>(array.GetArrayLength());
        foreach (JsonElement item in array.EnumerateArray())
            rows.Add(fields.Select(f => Value(At(item, f.Path ?? f.Name), f, source)).ToArray());
        return rows;
    }

    private static object? Value(JsonElement? element, ReportJsonField field, string source)
    {
        if (element is not { } value || value.ValueKind is JsonValueKind.Null or JsonValueKind.Undefined)
            return field.Items is null ? null : new ReportDataSet(field.ToField().Items!, []);
        if (field.Items is { } items)
            return new ReportDataSet(field.ToField().Items!, Rows(value, items, null, source));
        return field.Type switch
        {
            ReportDataType.Number => value.ValueKind == JsonValueKind.Number ? value.GetDecimal()
                : value.ValueKind == JsonValueKind.String && decimal.TryParse(value.GetString(), NumberStyles.Number, CultureInfo.InvariantCulture, out decimal number) ? number : null,
            ReportDataType.Boolean => value.ValueKind switch { JsonValueKind.True => true, JsonValueKind.False => false, _ => null },
            ReportDataType.Date => value.ValueKind == JsonValueKind.String && DateTime.TryParse(value.GetString(), CultureInfo.InvariantCulture, DateTimeStyles.RoundtripKind, out DateTime date) ? date : null,
            _ => value.ValueKind == JsonValueKind.String ? value.GetString() : value.GetRawText(),
        };
    }

    /// <summary>Noktalı yol: nesnede özellik (büyük/küçük harf duyarsız), dizide sıra.</summary>
    internal static JsonElement? At(JsonElement element, string path)
    {
        JsonElement current = element;
        foreach (string part in path.Split('.', StringSplitOptions.RemoveEmptyEntries))
        {
            if (current.ValueKind == JsonValueKind.Object)
            {
                JsonElement? next = null;
                foreach (JsonProperty property in current.EnumerateObject())
                {
                    if (string.Equals(property.Name, part, StringComparison.OrdinalIgnoreCase))
                    {
                        next = property.Value;
                        break;
                    }
                }

                if (next is null)
                    return null;
                current = next.Value;
            }
            else if (current.ValueKind == JsonValueKind.Array && int.TryParse(part, NumberStyles.None, CultureInfo.InvariantCulture, out int index) && index < current.GetArrayLength())
            {
                current = current[index];
            }
            else
            {
                return null;
            }
        }

        return current;
    }
}

/// <summary>
/// SQL kaynağı (ADO.NET; sağlayıcıdan bağımsız): sorgu koddan gelir (rapor tanımından değil), raporun parametreleri
/// <c>@ad</c> komut parametresi olarak bağlanır (metin birleştirme yok). Filtreler ve özetler bellekte uygulanır.
/// </summary>
public sealed class SqlReportSource : RowsReportSource
{
    /// <param name="name">Kaynağın adı.</param>
    /// <param name="fields">Alanlar; sonuç sütunları adla eşlenir (büyük/küçük harf duyarsız).</param>
    /// <param name="connection">Bağlantıyı veren kanca (isteğin servislerinden; kaynak açar ve kapatır).</param>
    /// <param name="sql">Sorgu (<c>SELECT … WHERE tarih &gt;= @baslangic</c>).</param>
    /// <param name="options">Başlık, yetki, alan başlıkları, en fazla satır.</param>
    /// <param name="commandTimeout">Komut zaman aşımı (saniye); boşsa sağlayıcının varsayılanı.</param>
    public SqlReportSource(
        string name, IReadOnlyList<ReportField> fields, Func<IServiceProvider, DbConnection> connection, string sql, ReportSourceOptions? options = null,
        int? commandTimeout = null)
        : base(name, fields, (context, cancellationToken) => ReadAsync(context, connection, sql, commandTimeout, cancellationToken), options)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(sql);
    }

    private static async Task<IEnumerable<object?[]>> ReadAsync(
        ReportSourceContext context, Func<IServiceProvider, DbConnection> factory, string sql, int? timeout, CancellationToken cancellationToken)
    {
        DbConnection connection = factory(context.Services);
        await using (connection.ConfigureAwait(false))
        {
            if (connection.State != ConnectionState.Open)
                await connection.OpenAsync(cancellationToken).ConfigureAwait(false);
            DbCommand command = connection.CreateCommand();
            await using (command.ConfigureAwait(false))
            {
                command.CommandText = sql;
                if (timeout is { } seconds)
                    command.CommandTimeout = seconds;
                foreach ((string name, object? value) in context.Parameters)
                {
                    if (!sql.Contains("@" + name, StringComparison.OrdinalIgnoreCase))
                        continue; // sorguda geçmeyen parametre eklenmez (bazı sağlayıcılar fazlasını reddeder)
                    DbParameter parameter = command.CreateParameter();
                    parameter.ParameterName = "@" + name;
                    parameter.Value = ReportValue.Normalize(value) switch
                    {
                        null => DBNull.Value,
                        System.Collections.IEnumerable list and not string => throw new ReportDefinitionException(
                            ReportText.Format("'{0}' parametresi çok değerli: SQL kaynağında tek değer kullanılabilir.", name)),
                        object single => single,
                    };
                    command.Parameters.Add(parameter);
                }

                DbDataReader reader = await command.ExecuteReaderAsync(cancellationToken).ConfigureAwait(false);
                await using (reader.ConfigureAwait(false))
                {
                    int[] ordinals = context.Fields.Select(f => Ordinal(reader, f.Name)).ToArray();
                    var rows = new List<object?[]>();
                    while (await reader.ReadAsync(cancellationToken).ConfigureAwait(false))
                    {
                        var row = new object?[ordinals.Length];
                        for (int i = 0; i < ordinals.Length; i++)
                            row[i] = ordinals[i] < 0 || reader.IsDBNull(ordinals[i]) ? null : reader.GetValue(ordinals[i]);
                        rows.Add(row);
                    }

                    return rows;
                }
            }
        }
    }

    private static int Ordinal(DbDataReader reader, string name)
    {
        for (int i = 0; i < reader.FieldCount; i++)
        {
            if (string.Equals(reader.GetName(i), name, StringComparison.OrdinalIgnoreCase))
                return i;
        }

        return -1;
    }
}

/// <summary>
/// Türetilmiş (adlı) sorgu: başka bir kaynağın üstüne sabit filtreler ve hesaplanmış alanlar (ör. "aktif müşteriler",
/// "bu yılın siparişleri"). Raporun kendi filtreleri bunlara eklenir; yetki temel kaynağınkidir (ve varsa kendininki).
/// </summary>
public sealed class DerivedReportSource : IReportDataSource, IReportRowSource
{
    private readonly string _baseSource;
    private readonly IReadOnlyList<ReportFilter> _filters;
    private readonly IReadOnlyList<ReportCalculatedField> _calculated;
    private readonly string? _permission;
    private IReadOnlyList<ReportField>? _fields;
    private readonly Func<string, IReportDataSource?> _resolve;

    /// <param name="name">Kaynağın adı.</param>
    /// <param name="baseSource">Temel kaynağın adı.</param>
    /// <param name="resolve">Adla kaynak (kayıtlı kaynaklar).</param>
    /// <param name="filters">Her zaman uygulanan filtreler.</param>
    /// <param name="calculated">Eklenen hesaplanmış alanlar.</param>
    /// <param name="caption">Başlık.</param>
    /// <param name="permission">Ek yetki.</param>
    public DerivedReportSource(
        string name, string baseSource, Func<string, IReportDataSource?> resolve, IReadOnlyList<ReportFilter>? filters = null,
        IReadOnlyList<ReportCalculatedField>? calculated = null, string? caption = null, string? permission = null)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(name);
        ArgumentException.ThrowIfNullOrWhiteSpace(baseSource);
        ArgumentNullException.ThrowIfNull(resolve);
        if (string.Equals(name, baseSource, StringComparison.OrdinalIgnoreCase))
            throw new ArgumentException(ReportText.Format("'{0}' kaynağı kendinden türetilemez.", name), nameof(baseSource));
        Name = name;
        Caption = caption ?? name;
        _baseSource = baseSource;
        _resolve = resolve;
        _filters = filters ?? [];
        _calculated = calculated ?? [];
        _permission = permission;
    }

    public string Name { get; }

    public string Caption { get; }

    /// <summary>Temel kaynağın alanları + hesaplanmış alanlar (tipleri ifadeden; boş veriyle bir kez bulunur).</summary>
    public IReadOnlyList<ReportField> Fields => _fields ??= _calculated.Count == 0
        ? Base.Fields
        : new ReportEngine().Filter(new ReportDefinition { DataSource = _baseSource, CalculatedFields = [.. _calculated] }, new ReportDataSet(Base.Fields, [])).Fields;

    /// <summary>Kendi yetkisi, yoksa temel kaynağınki.</summary>
    public string? Permission => _permission ?? Base.Permission;

    public IReadOnlyList<ReportMetric> Metrics => Base.Metrics;

    private IReportDataSource Base => _resolve(_baseSource)
        ?? throw new ReportDefinitionException(ReportText.Format("'{0}' veri kaynağı yok.", _baseSource));

    public Task<ReportResult> RunAsync(ReportDefinition definition, ReportEngine engine, IServiceProvider services, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(definition);
        return Base.RunAsync(Extend(definition), engine, services, cancellationToken);
    }

    public Task<ReportDataSet> ReadRowsAsync(ReportDefinition definition, ReportEngine engine, IServiceProvider services, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(definition);
        return Base is IReportRowSource rows
            ? rows.ReadRowsAsync(Extend(definition), engine, services, cancellationToken)
            : throw new ReportDefinitionException(ReportText.Format("'{0}' veri kaynağı satır okumayı desteklemiyor (IReportRowSource).", _baseSource));
    }

    /// <summary>Tanımın kopyası: kaynak temel kaynak, filtreler ve hesaplanmış alanlar önde.</summary>
    private ReportDefinition Extend(ReportDefinition definition)
    {
        ReportDefinition extended = definition.Copy();
        extended.DataSource = _baseSource;
        extended.Filters = [.. _filters, .. definition.Filters];
        extended.CalculatedFields = [.. _calculated.Where(c => !definition.CalculatedFields.Any(d => string.Equals(d.Name, c.Name, StringComparison.OrdinalIgnoreCase))), .. definition.CalculatedFields];
        return extended;
    }
}
