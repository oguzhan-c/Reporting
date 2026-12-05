// DataSources/OlapReportSource.cs: OLAP küp veri kaynağı: MDX sorgusuyla çok boyutlu veri okur.
// ADOMD.NET veya HTTP (XMLA) üzerinden bağlanır; MdxBuilder ile sorgu üretir.
using System.Data;
using System.Data.Common;
using System.Globalization;

namespace CanFx.Reporting;

/// <summary>
/// OLAP küp veri kaynağı: <see cref="MdxBuilder"/> ile üretilen MDX sorgusunu çalıştırır ve sonuçları
/// <see cref="ReportDataSet"/> olarak döner. Bağlantı <see cref="DbConnection"/> (ADOMD.NET) veya
/// özel bir MDX çalıştırıcı (<see cref="IMdxExecutor"/>) üzerinden sağlanır.
/// </summary>
public sealed class OlapReportSource : IReportDataSource
{
    private readonly string _name;
    private readonly string _cubeName;
    private readonly OlapCubeSchema _schema;
    private readonly IReadOnlyList<ReportField> _fields;
    private readonly Func<CancellationToken, Task<IMdxExecutor>> _executorFactory;
    private readonly ReportSourceOptions _sourceOptions;

    /// <param name="name">Kaynağın adı.</param>
    /// <param name="cubeName">OLAP küp adı.</param>
    /// <param name="schema">Küp şeması (alan -> boyut/ölçü eşlemeleri).</param>
    /// <param name="fields">Raporlama alanları.</param>
    /// <param name="executorFactory">MDX çalıştırıcı fabrikası (her çalıştırmada yeni bağlantı).</param>
    /// <param name="options">Başlık, yetki.</param>
    public OlapReportSource(
        string name, string cubeName, OlapCubeSchema schema, IReadOnlyList<ReportField> fields,
        Func<CancellationToken, Task<IMdxExecutor>> executorFactory, ReportSourceOptions? options = null)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(name);
        ArgumentException.ThrowIfNullOrWhiteSpace(cubeName);
        ArgumentNullException.ThrowIfNull(schema);
        ArgumentNullException.ThrowIfNull(fields);
        ArgumentNullException.ThrowIfNull(executorFactory);

        _name = name;
        _cubeName = cubeName;
        _schema = schema;
        _fields = fields;
        _executorFactory = executorFactory;
        _sourceOptions = options ?? new ReportSourceOptions();
        Caption = _sourceOptions.Caption ?? name;
    }

    public string Name => _name;
    public string Caption { get; }
    public IReadOnlyList<ReportField> Fields => _fields;
    public string? Permission => _sourceOptions.Permission;
    public IReadOnlyList<ReportMetric> Metrics => _sourceOptions.Metrics;

    public async Task<ReportResult> RunAsync(
        ReportDefinition definition, ReportEngine engine, IServiceProvider services, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(definition);
        ArgumentNullException.ThrowIfNull(engine);

        var builder = new MdxBuilder(_cubeName, _schema);
        string mdx = builder.Build(definition);

        IMdxExecutor executor = await _executorFactory(cancellationToken).ConfigureAwait(false);
        try
        {
            ReportDataSet dataSet = await executor.ExecuteAsync(mdx, _fields, cancellationToken).ConfigureAwait(false);
            return engine.Run(definition, dataSet);
        }
        finally
        {
            if (executor is IAsyncDisposable asyncDisposable)
                await asyncDisposable.DisposeAsync().ConfigureAwait(false);
            else if (executor is IDisposable disposable)
                disposable.Dispose();
        }
    }
}

/// <summary>
/// MDX sorgusu çalıştırıcı arayüzü: ADOMD.NET, XMLA HTTP veya test taklitçisi (mock) olarak uygulanabilir.
/// Her çalıştırma için yeni bir örnek oluşturulur ve sonrasında atılır.
/// </summary>
public interface IMdxExecutor : IAsyncDisposable
{
    /// <summary>MDX sorgusunu çalıştırır ve sonuçları <see cref="ReportDataSet"/> olarak döner.</summary>
    /// <param name="mdx">MDX sorgu metni.</param>
    /// <param name="fields">Beklenen alanlar (sonuç sütunlarıyla eşleştirilir).</param>
    /// <param name="cancellationToken">İptal belirteci.</param>
    Task<ReportDataSet> ExecuteAsync(string mdx, IReadOnlyList<ReportField> fields, CancellationToken cancellationToken = default);
}

/// <summary>
/// ADOMD.NET tabanlı MDX çalıştırıcı: <see cref="DbConnection"/> üzerinden MDX çalıştırır.
/// ADOMD.NET NuGet paketi (Microsoft.AnalysisServices.AdomdClient) gerektirir.
/// </summary>
public sealed class AdomdMdxExecutor : IMdxExecutor
{
    private readonly DbConnection _connection;
    private readonly bool _ownsConnection;

    /// <param name="connection">ADOMD.NET bağlantısı (AdomdConnection).</param>
    /// <param name="ownsConnection">True ise bağlantı Dispose'da kapatılır.</param>
    public AdomdMdxExecutor(DbConnection connection, bool ownsConnection = true)
    {
        ArgumentNullException.ThrowIfNull(connection);
        _connection = connection;
        _ownsConnection = ownsConnection;
    }

    public async Task<ReportDataSet> ExecuteAsync(string mdx, IReadOnlyList<ReportField> fields, CancellationToken cancellationToken = default)
    {
        if (_connection.State != ConnectionState.Open)
            await _connection.OpenAsync(cancellationToken).ConfigureAwait(false);

        using DbCommand command = _connection.CreateCommand();
        command.CommandText = mdx;
        command.CommandType = CommandType.Text;

        using DbDataReader reader = await command.ExecuteReaderAsync(cancellationToken).ConfigureAwait(false);
        var rows = new List<object?[]>();

        // Sütun adlarını alan sırasıyla eşleştir
        int[] columnMap = new int[fields.Count];
        for (int i = 0; i < fields.Count; i++)
        {
            columnMap[i] = -1;
            for (int j = 0; j < reader.FieldCount; j++)
            {
                if (string.Equals(reader.GetName(j), fields[i].Name, StringComparison.OrdinalIgnoreCase))
                {
                    columnMap[i] = j;
                    break;
                }
            }
        }

        while (await reader.ReadAsync(cancellationToken).ConfigureAwait(false))
        {
            var row = new object?[fields.Count];
            for (int i = 0; i < fields.Count; i++)
            {
                if (columnMap[i] >= 0 && !reader.IsDBNull(columnMap[i]))
                {
                    object value = reader.GetValue(columnMap[i]);
                    row[i] = ConvertValue(value, fields[i].Type);
                }
            }
            rows.Add(row);
        }

        return new ReportDataSet(fields, rows);
    }

    public async ValueTask DisposeAsync()
    {
        if (_ownsConnection)
            await _connection.DisposeAsync().ConfigureAwait(false);
    }

    /// <summary>Veritabanı değerini rapor tipine dönüştürür.</summary>
    private static object? ConvertValue(object value, ReportDataType type)
    {
        if (value is DBNull) return null;

        return type switch
        {
            ReportDataType.Number => value is IConvertible c
                ? Convert.ToDecimal(c, CultureInfo.InvariantCulture) : null,
            ReportDataType.Boolean => value is bool b ? b
                : value is IConvertible cb ? Convert.ToBoolean(cb, CultureInfo.InvariantCulture) : null,
            ReportDataType.Date => value is DateTime dt ? dt
                : value is DateTimeOffset dto ? dto.DateTime : null,
            _ => value.ToString(),
        };
    }
}

/// <summary>
/// OLAP küp meta verisi: boyutlar, hiyerarşiler, düzeyler ve ölçüler. Küp şemasını otomatik oluşturmak için
/// sunucudan keşfedilebilir.
/// </summary>
public sealed class OlapMetadata
{
    /// <summary>Küpteki boyutlar.</summary>
    public List<OlapMetadataDimension> Dimensions { get; set; } = [];

    /// <summary>Küpteki ölçüler.</summary>
    public List<OlapMetadataMeasure> Measures { get; set; } = [];

    /// <summary>Meta veriden otomatik <see cref="OlapCubeSchema"/> oluşturur: her boyutun varsayılan hiyerarşisi ve her ölçü eşlenir.</summary>
    public OlapCubeSchema ToSchema()
    {
        var schema = new OlapCubeSchema();
        foreach (OlapMetadataDimension dim in Dimensions)
        {
            if (dim.Hierarchies is not { Count: > 0 })
                continue;
            OlapMetadataHierarchy hierarchy = dim.Hierarchies[0]; // varsayılan hiyerarşi
            string fieldName = dim.Caption ?? dim.Name;
            schema.MapDimension(fieldName, hierarchy.UniqueName ?? $"[{dim.Name}].[{hierarchy.Name}]", caption: dim.Caption);
        }

        foreach (OlapMetadataMeasure measure in Measures)
        {
            string fieldName = measure.Caption ?? measure.Name;
            schema.MapMeasure(fieldName, measure.UniqueName ?? $"[Measures].[{measure.Name}]");
        }

        return schema;
    }
}

/// <summary>OLAP boyutu.</summary>
public sealed class OlapMetadataDimension
{
    public string Name { get; set; } = string.Empty;
    public string? Caption { get; set; }
    public string? UniqueName { get; set; }
    public List<OlapMetadataHierarchy> Hierarchies { get; set; } = [];
}

/// <summary>OLAP hiyerarşisi.</summary>
public sealed class OlapMetadataHierarchy
{
    public string Name { get; set; } = string.Empty;
    public string? Caption { get; set; }
    public string? UniqueName { get; set; }
    public List<OlapMetadataLevel> Levels { get; set; } = [];
}

/// <summary>OLAP hiyerarşi düzeyi.</summary>
public sealed class OlapMetadataLevel
{
    public string Name { get; set; } = string.Empty;
    public string? Caption { get; set; }
    public string? UniqueName { get; set; }
}

/// <summary>OLAP ölçüsü.</summary>
public sealed class OlapMetadataMeasure
{
    public string Name { get; set; } = string.Empty;
    public string? Caption { get; set; }
    public string? UniqueName { get; set; }
    public string? Format { get; set; }
}
