// Definitions/ReportParameters.cs: Parametreler: tanım, seçenekler, tipine çevirme, varsayılanlar, bağımlılık sırası ve denetim.
using System.Globalization;
using System.Text.Json;
using System.Text.Json.Serialization;

namespace CanFx.Reporting;

/// <summary>
/// Rapor parametresi: rapor çalışırken kullanıcıdan istenen değer (tarih aralığı, ülke listesi ...). İfadelerde
/// <c>?ad</c> ile, yapısal filtrelerde <see cref="ReportFilter.Parameter"/> ile kullanılır. Değer sunucuda tipine çevrilir
/// ve denetlenir (zorunlu mu, seçeneklerden mi, en çok kaç değer); asla metin olarak sorguya eklenmez.
/// </summary>
/// <example>
/// <code>
/// Parameters =
/// {
///     new ReportParameter("baslangic", ReportDataType.Date) { Caption = "Başlangıç", DefaultExpression = "AddMonths(StartOfMonth(Today()), -1)" },
///     new ReportParameter("ulkeler", ReportDataType.String) { MultiValue = true, AllowNull = true, Lookup = new("country") },
///     new ReportParameter("sehirler", ReportDataType.String) { MultiValue = true, AllowNull = true,
///         Lookup = new("city") { FilterExpression = "IsNull(?ulkeler) or [country] in (?ulkeler)" } }, // kademeli
/// },
/// FilterExpression = "[orderDate] >= ?baslangic",
/// Filters = { new ReportFilter("country", FilterOperator.In, []) { Parameter = "ulkeler" } }, // boşsa filtre uygulanmaz
/// </code>
/// </example>
/// <param name="Name">Ad (harf, rakam, alt çizgi; ifadede <c>?ad</c>).</param>
/// <param name="Type">Değer tipi.</param>
public sealed record ReportParameter(string Name, ReportDataType Type)
{
    /// <summary>
    /// Sayı parametresinin türü (DevExpress'teki Int32 / Decimal / Float): <see cref="ReportNumberKind.Integer"/> küsuratlı
    /// değeri kabul etmez; görüntüleyici adımı buna göre seçer. Boş: ondalık.
    /// </summary>
    public ReportNumberKind? NumberKind { get; init; }

    public const int DefaultMaxValues = 1_000;

    public string? Caption { get; init; }

    public string? Description { get; init; }

    /// <summary>Birden çok değer (liste); ifadede yalnızca <c>in (?ad)</c> ve <c>IsNull(?ad)</c> içinde kullanılır.</summary>
    public bool MultiValue { get; init; }

    /// <summary>
    /// Boş bırakılabilir. Boşsa <see cref="ReportFilter.Parameter"/> ile bağlı filtre uygulanmaz ("tümü"); ifadede
    /// <c>IsNull(?ad)</c> ile denetlenir. Kapalıysa (varsayılan) değer zorunludur.
    /// </summary>
    public bool AllowNull { get; init; }

    /// <summary>Varsayılan değer (çok değerlide dizi). <see cref="DefaultExpression"/> verilmişse o kullanılır.</summary>
    public object? DefaultValue { get; init; }

    /// <summary>Varsayılanı hesaplayan ifade (ör. <c>Today()</c>, <c>AddDays(?bitis, -30)</c>); önceki parametrelere başvurabilir.</summary>
    public string? DefaultExpression { get; init; }

    /// <summary>Sabit seçenekler (değer + görünen ad).</summary>
    public List<ReportParameterOption> Options { get; init; } = [];

    /// <summary>Seçenekleri veri kaynağından okur (ör. ülkeler); filtresi başka parametrelere bağlı olabilir (kademeli).</summary>
    public ReportParameterLookup? Lookup { get; init; }

    /// <summary>Seçenek varsa (sabit ya da kaynaktan) verilen değerin seçeneklerden biri olması gerekir. Varsayılan açık.</summary>
    public bool ValidateValues { get; init; } = true;

    /// <summary>Çok değerlide en çok değer sayısı.</summary>
    public int MaxValues { get; init; } = DefaultMaxValues;

    /// <summary>Kullanıcıya gösterilmez (varsayılanı kullanılır; ör. rapor içi sabit).</summary>
    public bool Hidden { get; init; }

    /// <summary>
    /// Aralık parametresi (tarih ya da sayı; DevExpress'teki Date Range): değer <c>[başlangıç, bitiş]</c>, <c>{"start": ..., "end": ...}</c>
    /// ya da tarih için hazır aralığın adı (<c>ThisMonth</c>, <see cref="ReportDateRange"/>). İfadede <c>?ad_Start</c> ve
    /// <c>?ad_End</c> (<c>[orderDate] between (?donem_Start, ?donem_End)</c>), yapısal filtrede <see cref="FilterOperator.Between"/>.
    /// Tarihte bitiş günün sonudur (saatli değerler o gün dahil).
    /// </summary>
    public bool Range { get; init; }

    /// <summary>Tarih aralığının varsayılan hazır aralığı (<c>ThisMonth</c>, <c>Last30Days</c> ...); <see cref="DefaultValue"/> yerine.</summary>
    public string? DefaultRange { get; init; }

    [JsonIgnore]
    public string DisplayName => string.IsNullOrWhiteSpace(Caption) ? Name : Caption;
}

/// <summary>Parametre seçeneği.</summary>
/// <param name="Value">Değer.</param>
/// <param name="Label">Görünen ad (boşsa değer).</param>
public sealed record ReportParameterOption(object? Value, string? Label = null);

/// <summary>Seçenekleri veri kaynağından okuyan parametre (farklı değerler, veritabanında GROUP BY ile).</summary>
/// <param name="ValueField">Değer alanı.</param>
public sealed record ReportParameterLookup(string ValueField)
{
    /// <summary>Veri kaynağı; boşsa raporun kaynağı.</summary>
    public string? DataSource { get; init; }

    /// <summary>Görünen ad alanı (ör. değer <c>customerId</c>, ad <c>customerName</c>); boşsa değer.</summary>
    public string? LabelField { get; init; }

    /// <summary>Seçenek filtresi; <c>?diger</c> ile önceki parametrelere bağlanır (kademeli parametre).</summary>
    public string? FilterExpression { get; init; }
}

/// <summary>Parametrelerin tiplerine çevrilmesi, varsayılanları, sırası ve denetimi.</summary>
internal static class ReportParameterResolver
{
    /// <summary>Tanımdaki parametrelerin ifade bağlamı (değerler <paramref name="values"/>'tan; yoksa boş).</summary>
    public static Dictionary<string, ReportParameterBinding> Bindings(IEnumerable<ReportParameter> parameters, IReadOnlyDictionary<string, object?>? values = null)
    {
        var bindings = new Dictionary<string, ReportParameterBinding>(StringComparer.OrdinalIgnoreCase);
        foreach (ReportParameter parameter in parameters)
        {
            if (string.IsNullOrWhiteSpace(parameter.Name))
                continue;
            object? value = values is not null && values.TryGetValue(parameter.Name, out object? v) ? v : null;
            bindings.TryAdd(parameter.Name, new ReportParameterBinding(parameter.Type, parameter.MultiValue || parameter.Range, value));
            if (parameter.Range)
            {
                // Aralığın uçları: ?ad_Start, ?ad_End.
                IReadOnlyList<object?> ends = AsList(value);
                bindings.TryAdd(parameter.Name + StartSuffix, new ReportParameterBinding(parameter.Type, false, ends.Count == 2 ? ends[0] : null));
                bindings.TryAdd(parameter.Name + EndSuffix, new ReportParameterBinding(parameter.Type, false, ends.Count == 2 ? ends[1] : null));
            }
        }

        return bindings;
    }

    public const string StartSuffix = "_Start";

    public const string EndSuffix = "_End";

    /// <summary>
    /// Aralık değeri: iki elemanlı dizi, <c>{start, end}</c> nesnesi ya da (tarihte) hazır aralığın adı. İki uç birlikte
    /// verilir (ikisi de boşsa değer boş); tarihte saatsiz bitiş günün sonuna alınır.
    /// </summary>
    /// <exception cref="ReportDefinitionException">Değer aralık değil ya da başlangıç bitişten sonra.</exception>
    public static object? ConvertRange(ReportParameter parameter, object? raw, DateTime today, DayOfWeek firstDay)
    {
        raw = raw switch
        {
            JsonElement { ValueKind: JsonValueKind.Array } array => array.EnumerateArray().Select(e => (object?)e).ToArray(),
            JsonElement { ValueKind: JsonValueKind.Object } json => new object?[]
            {
                Property(json, "start"),
                Property(json, "end"),
            },
            JsonElement { ValueKind: JsonValueKind.String } text => text.GetString(),
            JsonElement { ValueKind: JsonValueKind.Null or JsonValueKind.Undefined } => null,
            _ => raw,
        };
        if (raw is null || raw is string { Length: 0 })
            return null;

        ReportDefinitionException NotRange() => new(ReportText.Format(
            "'{0}' parametresi: bir aralık bekleniyordu (başlangıç ve bitiş ya da ThisMonth gibi hazır aralık).", parameter.DisplayName));

        if (raw is string name)
        {
            if (parameter.Type == ReportDataType.Date && ReportDateRange.TryResolve(name, today, firstDay, out DateTime start, out DateTime end))
                return new object?[] { start, end.AddDays(1).AddTicks(-1) };
            throw NotRange();
        }

        if (raw is not System.Collections.IEnumerable list)
            throw NotRange();
        List<object?> items = list.Cast<object?>().ToList();
        if (items.Count != 2)
            throw NotRange();

        ReportParameter single = parameter with { MultiValue = false, Range = false };
        object? from = Single(single, items[0]);
        object? to = Single(single, items[1]);
        if (from is null && to is null)
            return null;
        if (from is null || to is null)
            throw new ReportDefinitionException(ReportText.Format("'{0}' parametresi: aralığın iki ucu da verilmeli.", parameter.DisplayName));
        if (to is DateTime date && date.TimeOfDay == TimeSpan.Zero)
            to = date.AddDays(1).AddTicks(-1);
        if (ReportValue.Compare(from, to) > 0)
            throw new ReportDefinitionException(ReportText.Format("'{0}' parametresi: başlangıç bitişten sonra.", parameter.DisplayName));
        return new object?[] { from, to };

        static object? Property(JsonElement json, string name)
        {
            foreach (JsonProperty property in json.EnumerateObject())
            {
                if (string.Equals(property.Name, name, StringComparison.OrdinalIgnoreCase))
                    return property.Value;
            }

            return null;
        }
    }

    /// <summary>Parametre adı geçerli mi (ifadede <c>?ad</c> okunabilmeli).</summary>
    public static bool IsValidName(string? name) =>
        !string.IsNullOrEmpty(name) && (char.IsLetter(name[0]) || name[0] == '_') && name.All(c => char.IsLetterOrDigit(c) || c == '_');

    /// <summary>
    /// Bağımlılık sırası: bir parametrenin varsayılanı ya da seçenek filtresi başka parametreye başvuruyorsa o önce
    /// çözülür. Döngü hatadır.
    /// </summary>
    public static IReadOnlyList<ReportParameter> Order(IReadOnlyList<ReportParameter> parameters, Func<ReportParameter, IEnumerable<string>> dependencies)
    {
        var byName = new Dictionary<string, ReportParameter>(StringComparer.OrdinalIgnoreCase);
        foreach (ReportParameter parameter in parameters)
            byName.TryAdd(parameter.Name, parameter);

        var ordered = new List<ReportParameter>(parameters.Count);
        var state = new Dictionary<string, int>(StringComparer.OrdinalIgnoreCase); // 1: ziyarette, 2: bitti

        void Visit(ReportParameter parameter, Stack<string> path)
        {
            if (state.GetValueOrDefault(parameter.Name) == 2)
                return;
            if (state.GetValueOrDefault(parameter.Name) == 1)
                throw new ReportDefinitionException(ReportText.Format("Parametreler birbirine döngüsel bağlı: {0}.", string.Join(" → ", path.Reverse().Append(parameter.Name))));

            state[parameter.Name] = 1;
            path.Push(parameter.Name);
            foreach (string dependency in dependencies(parameter))
            {
                if (!string.Equals(dependency, parameter.Name, StringComparison.OrdinalIgnoreCase) && byName.TryGetValue(dependency, out ReportParameter? other))
                    Visit(other, path);
                else if (string.Equals(dependency, parameter.Name, StringComparison.OrdinalIgnoreCase))
                    throw new ReportDefinitionException(ReportText.Format("'{0}' parametresi kendine başvuruyor.", parameter.Name));
            }

            path.Pop();
            state[parameter.Name] = 2;
            ordered.Add(parameter);
        }

        foreach (ReportParameter parameter in parameters)
            Visit(parameter, new Stack<string>());
        return ordered;
    }

    /// <summary>
    /// Gelen değeri parametrenin tipine çevirir: tek değerde decimal / string / DateTime / bool ya da null; çok değerlide
    /// <c>object?[]</c> (tekrarlar atılır; boş liste null). JSON değerleri (<see cref="JsonElement"/>) ve metinler kabul edilir.
    /// </summary>
    /// <exception cref="ReportDefinitionException">Değer tipine çevrilemiyor.</exception>
    public static object? Convert(ReportParameter parameter, object? raw)
    {
        if (parameter.Range)
            return ConvertRange(parameter, raw, DateTime.Today, CultureInfo.CurrentCulture.DateTimeFormat.FirstDayOfWeek);

        if (raw is JsonElement { ValueKind: JsonValueKind.Array } array)
            raw = array.EnumerateArray().Select(e => (object?)e).ToArray();
        else if (raw is JsonElement { ValueKind: JsonValueKind.Null or JsonValueKind.Undefined })
            raw = null;

        if (raw is System.Collections.IEnumerable list and not string)
        {
            if (!parameter.MultiValue)
                throw new ReportDefinitionException(ReportText.Format("'{0}' parametresi tek değer alır.", parameter.DisplayName));
            var values = new List<object?>();
            foreach (object? item in list)
            {
                object? value = Single(parameter, item);
                if (value is not null && !values.Any(v => ReportValue.AreEqual(v, value)))
                    values.Add(value);
            }

            return values.Count == 0 ? null : values.ToArray();
        }

        object? single = Single(parameter, raw);
        return parameter.MultiValue && single is not null ? new[] { single } : single;
    }

    private static object? Single(ReportParameter parameter, object? raw)
    {
        object? value = ReportValue.Normalize(raw);
        if (value is null || (value is string { Length: 0 } && parameter.Type != ReportDataType.String))
            return null;

        object? converted = parameter.Type switch
        {
            ReportDataType.Number => value switch
            {
                decimal d => Whole(parameter, d),
                string s when decimal.TryParse(s, NumberStyles.Number, CultureInfo.InvariantCulture, out decimal d) => Whole(parameter, d),
                _ => null,
            },
            ReportDataType.Date => ReportValue.ToDate(value),
            ReportDataType.Boolean => value switch
            {
                bool b => b,
                string s when bool.TryParse(s, out bool b) => b,
                decimal d => d != 0,
                _ => null,
            },
            _ => value as string ?? ReportValue.ToText(value, CultureInfo.InvariantCulture),
        };

        return converted ?? throw new ReportDefinitionException(
            ReportText.Format("'{0}' parametresi: '{1}' {2} değil.", parameter.DisplayName, ReportValue.ToText(value, CultureInfo.InvariantCulture), TypeName(parameter.Type)));
    }

    /// <summary>Tam sayı parametresinde küsurat hata; değilse aynısı.</summary>
    private static decimal Whole(ReportParameter parameter, decimal value) =>
        parameter.NumberKind != ReportNumberKind.Integer || decimal.Truncate(value) == value
            ? value
            : throw new ReportDefinitionException(ReportText.Format("'{0}' parametresi: '{1}' tam sayı değil.", parameter.DisplayName, value.ToString(CultureInfo.InvariantCulture)));

    /// <summary>Seçenek kaynağıyla denetim: verilen değerlerden kaynakta bulunanlar.</summary>
    public delegate Task<IReadOnlyList<object?>> LookupMatches(
        ReportParameter parameter, IReadOnlyDictionary<string, object?> resolved, IReadOnlyList<object?> values, CancellationToken cancellationToken);

    /// <summary>
    /// Parametre değerlerini çözer: bağımlılık sırasıyla gelen değer tipine çevrilir, yoksa varsayılan (ifade ya da sabit)
    /// hesaplanır; zorunluluk, en çok değer sayısı ve seçenekler denetlenir. <paramref name="lenient"/>: hatalar atlanır
    /// (seçenek listesini doldururken önceki parametreler eksik olabilir).
    /// </summary>
    /// <exception cref="ReportDefinitionException">Tüm hatalar (<see cref="ReportDefinitionException.Errors"/>).</exception>
    public static async Task<Dictionary<string, object?>> ResolveAsync(
        ReportDefinition definition,
        IReadOnlyDictionary<string, object?>? supplied,
        ReportEngineOptions options,
        LookupMatches? lookupMatches,
        bool lenient,
        CancellationToken cancellationToken)
    {
        var errors = new List<string>();
        var values = new Dictionary<string, object?>(StringComparer.OrdinalIgnoreCase);
        var given = new Dictionary<string, object?>(StringComparer.OrdinalIgnoreCase);
        foreach ((string key, object? value) in supplied ?? new Dictionary<string, object?>())
        {
            if (definition.Parameters.Any(p => string.Equals(p.Name, key, StringComparison.OrdinalIgnoreCase)))
                given[key] = value;
            else if (!lenient)
                errors.Add(ReportText.Format("'{0}' parametresi raporda yok.", key));
        }

        Dictionary<string, ReportParameterBinding> types = Bindings(definition.Parameters);
        IEnumerable<string> Dependencies(ReportParameter parameter)
        {
            var used = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            foreach (string? text in new[] { parameter.DefaultExpression, parameter.Lookup?.FilterExpression })
            {
                if (string.IsNullOrWhiteSpace(text))
                    continue;
                try
                {
                    used.UnionWith(ReportExpression.Parse(text, new ReportExpressionScope(_ => 0) { Parameters = types, Limits = options.ExpressionLimits, Functions = options.Functions }).Parameters);
                }
                catch (ReportDefinitionException)
                {
                    // tanım denetimi bildirir
                }
            }

            return used;
        }

        foreach (ReportParameter parameter in Order(definition.Parameters, Dependencies))
        {
            object? value;
            try
            {
                bool isGiven = given.TryGetValue(parameter.Name, out object? raw);
                value = !isGiven ? null : parameter.Range ? ConvertRange(parameter, raw, Today(options), options.Culture.DateTimeFormat.FirstDayOfWeek) : Convert(parameter, raw);
                if (IsEmpty(value) && (!isGiven || !parameter.AllowNull))
                    value = Default(definition, parameter, values, options);
            }
            catch (ReportDefinitionException ex)
            {
                errors.Add(ex.Message);
                values[parameter.Name] = null;
                continue;
            }

            if (IsEmpty(value))
            {
                if (!parameter.AllowNull)
                    errors.Add(ReportText.Format("'{0}' parametresi zorunlu.", parameter.DisplayName));
                values[parameter.Name] = null;
                continue;
            }

            IReadOnlyList<object?> list = AsList(value);
            if (parameter.MultiValue && list.Count > parameter.MaxValues)
                errors.Add(ReportText.Format("'{0}' parametresi en çok {1:N0} değer alır ({2:N0} verildi).", parameter.DisplayName, parameter.MaxValues, list.Count));

            if (parameter.ValidateValues && !lenient)
            {
                IReadOnlyList<object?>? allowed = null;
                if (parameter.Options.Count > 0)
                    allowed = parameter.Options.Select(o => Single(parameter, o.Value)).ToArray();
                else if (parameter.Lookup is not null && lookupMatches is not null)
                    allowed = await lookupMatches(parameter, values, list, cancellationToken).ConfigureAwait(false);

                if (allowed is not null && list.Where(v => !allowed.Any(a => ReportValue.AreEqual(a, v))).ToArray() is { Length: > 0 } invalid)
                {
                    string shown = string.Join(", ", invalid.Take(5).Select(v => $"'{ReportValue.ToText(v, CultureInfo.InvariantCulture)}'"));
                    errors.Add(ReportText.Format("'{0}': {1} geçerli seçeneklerden değil.", parameter.DisplayName, shown));
                }
            }

            values[parameter.Name] = value;
        }

        if (errors.Count > 0 && !lenient)
            throw new ReportDefinitionException(string.Join(Environment.NewLine, errors)) { Errors = errors };
        return values;
    }

    private static DateTime Today(ReportEngineOptions options) => options.TimeProvider.GetLocalNow().DateTime.Date;

    private static object? Default(ReportDefinition definition, ReportParameter parameter, IReadOnlyDictionary<string, object?> resolved, ReportEngineOptions options)
    {
        if (parameter.Range)
        {
            DayOfWeek firstDay = options.Culture.DateTimeFormat.FirstDayOfWeek;
            object? preset = string.IsNullOrWhiteSpace(parameter.DefaultRange) ? parameter.DefaultValue : parameter.DefaultRange;
            return preset is null ? null : ConvertRange(parameter, preset, Today(options), firstDay);
        }

        if (!string.IsNullOrWhiteSpace(parameter.DefaultExpression))
        {
            ReportExpression expression = ReportExpression.Parse(parameter.DefaultExpression, new ReportExpressionScope(_ => -1)
            {
                Parameters = Bindings(definition.Parameters, resolved),
                Culture = options.Culture,
                Limits = options.ExpressionLimits,
                Functions = options.Functions,
            });
            object? value;
            try
            {
                value = expression.Evaluate([], options.TimeProvider);
            }
            catch (ReportDefinitionException ex)
            {
                throw new ReportDefinitionException(ReportText.Format("'{0}' parametresinin varsayılanı hesaplanamadı: {1}", parameter.DisplayName, ex.Message));
            }

            return Convert(parameter, value);
        }

        return parameter.DefaultValue is null ? null : Convert(parameter, parameter.DefaultValue);
    }

    public static IReadOnlyList<object?> AsList(object? value) => value switch
    {
        null => [],
        IReadOnlyList<object?> list => list,
        _ => [value],
    };

    public static bool IsEmpty(object? value) => value is null || value is IReadOnlyList<object?> { Count: 0 };

    private static string TypeName(ReportDataType type) => type switch
    {
        ReportDataType.Number => ReportText.Get("sayı"),
        ReportDataType.Date => ReportText.Get("tarih (ör. 2026-01-31)"),
        ReportDataType.Boolean => "true / false",
        _ => ReportText.Get("metin"),
    };
}

/// <summary>Sayı parametresinin türü.</summary>
[System.Text.Json.Serialization.JsonConverter(typeof(System.Text.Json.Serialization.JsonStringEnumConverter<ReportNumberKind>))]
public enum ReportNumberKind
{
    Decimal,
    Integer,
    Float,
}
