// Definitions/ReportDefinition.Validation.cs: Tanım denetimi: bütün hataları birlikte toplar (tasarımcıda erken gösterim).
namespace CanFx.Reporting;

public sealed partial class ReportDefinition
{
    /// <summary>
    /// Tanımı verilen alanlara göre denetler ve TÜM hataları döndürür (tasarımcıda hepsini birden göstermek için).
    /// Boş liste: tanım geçerli. İfadelerin söz dizimi ve tipleri, parametreler (adlar, varsayılanlar, seçenekler,
    /// döngüsel bağımlılık) ve motorun çalışırken yaptığı denetimler; çalıştırmadan önce erken hata verir.
    /// </summary>
    /// <param name="fields">Veri kaynağının alanları (<see cref="IReportDataSource.Fields"/>).</param>
    /// <param name="limits">İfade sınırları (boşsa varsayılanlar).</param>
    /// <param name="functions">Uygulamanın fonksiyonları (<see cref="CanReportingOptions.Functions"/>).</param>
    public IReadOnlyList<string> Validate(
        IReadOnlyList<ReportField> fields,
        ReportExpressionLimits? limits = null,
        IReadOnlyDictionary<string, ReportFunction>? functions = null)
    {
        ArgumentNullException.ThrowIfNull(fields);
        limits ??= ReportExpressionLimits.Default;
        var errors = new List<string>();
        if (SchemaVersion > ReportDefinitionJson.CurrentVersion)
            errors.Add(ReportDefinitionJson.TooNew(SchemaVersion).Message);

        var known = new Dictionary<string, ReportField>(StringComparer.OrdinalIgnoreCase);
        var order = new List<string>();
        var types = new List<ReportDataType?>();
        foreach (ReportField field in fields)
        {
            if (known.TryAdd(field.Name, field))
            {
                order.Add(field.Name);
                types.Add(field.Type);
            }
        }

        // Hesaplanmış alanların tipi ifadeden bulunur; bilinmiyorsa (ör. Iif'in dalları farklı) tip denetimi yapılmaz.
        var calculatedTypes = new Dictionary<string, ReportDataType?>(StringComparer.OrdinalIgnoreCase);
        Dictionary<string, ReportParameterBinding> bindings = ParameterBindings();
        ReportExpressionScope FieldScope()
        {
            ReportExpressionScope? self = null;
            self = new(name => order.FindIndex(n => string.Equals(n, name, StringComparison.OrdinalIgnoreCase)))
            {
                FieldType = index => index >= 0 && index < types.Count ? types[index] : null,
                Parameters = bindings,
                Limits = limits,
                Functions = functions,
                FieldItems = ReportExpressionScope.ItemsOf(fields, () => self!),
            };
            return self;
        }

        ValidateParameters(errors, known, limits, functions, bindings);

        // Hesaplanmış alanlar: sırayla, yalnızca öncekilere başvurabilir.
        foreach (ReportCalculatedField calculated in CalculatedFields)
        {
            if (string.IsNullOrWhiteSpace(calculated.Name) || known.ContainsKey(calculated.Name))
            {
                errors.Add(ReportText.Format("Hesaplanmış alan adı boş ya da zaten var: '{0}'.", calculated.Name));
                continue;
            }

            ReportDataType? type = null;
            if (string.IsNullOrWhiteSpace(calculated.Expression))
                errors.Add(ReportText.Format("'{0}' hesaplanmış alanının ifadesi boş.", calculated.Name));
            else
                type = Parse(ReportText.Format("'{0}' hesaplanmış alanı", calculated.Name), calculated.Expression, FieldScope())?.ResultType;

            known[calculated.Name] = new ReportField(calculated.Name, type ?? ReportDataType.Number) { IsCalculated = true };
            calculatedTypes[calculated.Name] = type;
            order.Add(calculated.Name);
            types.Add(type);
        }

        // Filtreler.
        foreach (ReportFilter filter in Filters)
        {
            if (!known.ContainsKey(filter.Field))
            {
                errors.Add(ReportText.Format("Filtre: '{0}' alanı yok.", filter.Field));
                continue;
            }

            if (filter.Parameter is { Length: > 0 } parameterName)
            {
                ReportParameter? parameter = Parameters.FirstOrDefault(p => string.Equals(p.Name, parameterName, StringComparison.OrdinalIgnoreCase));
                if (parameter is null)
                    errors.Add(ReportText.Format("'{0}' filtresi: '{1}' parametresi yok.", filter.Field, parameterName));
                else if (parameter.Range)
                {
                    if (filter.Operator != FilterOperator.Between)
                        errors.Add(ReportText.Format("'{0}' filtresi: aralık parametresi '{1}' yalnızca Between ile kullanılabilir.", filter.Field, parameterName));
                }
                else if (parameter.MultiValue && filter.Operator is not (FilterOperator.In or FilterOperator.NotIn))
                    errors.Add(ReportText.Format("'{0}' filtresi: çok değerli '{1}' parametresi yalnızca In / NotIn ile kullanılabilir.", filter.Field, parameterName));
                else if (filter.Operator == FilterOperator.Between)
                    errors.Add(ReportText.Format("'{0}' filtresi: Between parametreyle kullanılamaz; GreaterThanOrEqual ve LessThanOrEqual ile iki filtre kur.", filter.Field));
                continue;
            }

            int count = filter.Values?.Count ?? 0;
            int required = filter.Operator switch
            {
                FilterOperator.IsNull or FilterOperator.IsNotNull or FilterOperator.In or FilterOperator.NotIn => 0,
                FilterOperator.Between => 2,
                _ => 1,
            };
            if (count < required)
                errors.Add(ReportText.Format("'{0}' filtresi ({1}) {2} değer ister.", filter.Field, filter.Operator, required));
        }

        if (!string.IsNullOrWhiteSpace(FilterExpression)
            && Parse("Filtre ifadesi", FilterExpression, FieldScope()) is { ResultType: { } filterType } && filterType != ReportDataType.Boolean)
            errors.Add(ReportText.Get("Filtre ifadesi evet/hayır (koşul) sonuç vermeli."));

        // Değerler.
        ReportMeasure[] measures = Measures.Count > 0 ? [.. Measures] : [new ReportMeasure(null, ReportAggregate.Count) { Name = "count" }];
        var names = new HashSet<string>(StringComparer.Ordinal);
        foreach (ReportMeasure measure in measures)
        {
            if (!names.Add(measure.EffectiveName))
                errors.Add(ReportText.Format("'{0}' değer adı birden fazla kez kullanılmış (aynı alanı iki kez kullanıyorsan Name ver).", measure.EffectiveName));
            if (measure.Field is null && measure.Aggregate != ReportAggregate.Count)
                errors.Add(ReportText.Format("'{0}' için alan gerekli (yalnızca Count alansız olabilir).", measure.Aggregate));
            if (measure.Field is not null && !known.ContainsKey(measure.Field))
                errors.Add(ReportText.Format("Değer: '{0}' alanı yok.", measure.Field));
            if (measure.Aggregate is ReportAggregate.Percentile or ReportAggregate.ApproxPercentile && measure.Percentile is not (>= 0 and <= 1))
                errors.Add(ReportText.Format("'{0}': Percentile 0 ile 1 arasında olmalı (ör. 0.9).", measure.EffectiveName));
        }

        // Gruplama düzeyleri.
        foreach (ReportDimension dimension in Rows.Concat(Columns))
        {
            if (!known.TryGetValue(dimension.Field, out ReportField? field))
            {
                errors.Add(ReportText.Format("Gruplama: '{0}' alanı yok.", dimension.Field));
                continue;
            }

            bool unknownType = field.IsCalculated && calculatedTypes.GetValueOrDefault(field.Name) is null;
            if (dimension.DateGrouping != DateGrouping.None && field.Type != ReportDataType.Date && !unknownType)
                errors.Add(ReportText.Format("'{0}' tarih değil; tarih aralığı kullanılamaz.", field.Name));
            if (dimension.RangeSize is { } size && (size <= 0 || (field.Type != ReportDataType.Number && !unknownType)))
                errors.Add(ReportText.Format("'{0}' için aralık genişliği pozitif bir sayı alanında kullanılabilir.", field.Name));
            if (dimension.SortByMeasure is { } sortBy && !names.Contains(sortBy))
                errors.Add(ReportText.Format("Sıralama değeri '{0}' yok.", sortBy));
            if (dimension.Top is <= 0)
                errors.Add(ReportText.Format("'{0}': Top pozitif olmalı.", field.Name));
        }

        // Gruplama sonrası filtre.
        if (Having.Count > 0 && Rows.Count == 0)
            errors.Add(ReportText.Get("Having yalnızca satır gruplaması varken kullanılabilir (en alt satırlara uygulanır)."));
        foreach (ReportHaving having in Having)
        {
            if (!names.Contains(having.Measure))
                errors.Add(ReportText.Format("Having: '{0}' değeri yok.", having.Measure));
            if (having.Operator is not (FilterOperator.Equal or FilterOperator.NotEqual or FilterOperator.LessThan or FilterOperator.LessThanOrEqual
                or FilterOperator.GreaterThan or FilterOperator.GreaterThanOrEqual or FilterOperator.Between))
                errors.Add(ReportText.Format("Having: {0} kullanılamaz (yalnızca karşılaştırma ve Between).", having.Operator));
            else if (having.Operator == FilterOperator.Between ? (having.Values?.Count ?? 0) < 2 : (having.Values?.Count ?? 0) < 1)
                errors.Add(ReportText.Format("Having: '{0}' ({1}) için değer eksik.", having.Measure, having.Operator));
        }

        return errors;

        ReportExpression? Parse(string owner, string text, ReportExpressionScope scope)
        {
            try
            {
                return ReportExpression.Parse(text, scope);
            }
            catch (ReportDefinitionException ex)
            {
                errors.Add($"{owner}: {ex.Message}");
                return null;
            }
        }
    }

    /// <summary>Parametrelerin adları, varsayılanları, seçenekleri ve bağımlılık döngüsü.</summary>
    private void ValidateParameters(
        List<string> errors,
        Dictionary<string, ReportField> fields,
        ReportExpressionLimits limits,
        IReadOnlyDictionary<string, ReportFunction>? functions,
        Dictionary<string, ReportParameterBinding> bindings)
    {
        var names = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        var dependencies = new Dictionary<string, HashSet<string>>(StringComparer.OrdinalIgnoreCase);
        var fieldNames = fields.Keys.ToList();
        bool SameSource(ReportParameterLookup lookup) => lookup.DataSource is null || string.Equals(lookup.DataSource, DataSource, StringComparison.OrdinalIgnoreCase);

        foreach (ReportParameter parameter in Parameters)
        {
            string label = $"'{parameter.Name}' parametresi";
            if (!ReportParameterResolver.IsValidName(parameter.Name))
            {
                errors.Add(ReportText.Format("Parametre adı geçersiz: '{0}' (harf, rakam ve alt çizgi; harfle başlar).", parameter.Name));
                continue;
            }

            if (!names.Add(parameter.Name))
                errors.Add(ReportText.Format("{0} birden fazla kez tanımlı.", label));
            if (parameter.MaxValues <= 0)
                errors.Add(ReportText.Format("{0}: MaxValues pozitif olmalı.", label));
            if (parameter.Range)
            {
                if (parameter.Type is not (ReportDataType.Date or ReportDataType.Number))
                    errors.Add(ReportText.Format("{0}: aralık yalnızca tarih ya da sayı olabilir.", label));
                if (parameter.MultiValue || parameter.Options.Count > 0 || parameter.Lookup is not null || !string.IsNullOrWhiteSpace(parameter.DefaultExpression))
                    errors.Add(ReportText.Format("{0}: aralık parametresi çok değerli olamaz, seçenek ve varsayılan ifade almaz.", label));
                if (!string.IsNullOrWhiteSpace(parameter.DefaultRange) && (parameter.Type != ReportDataType.Date || !ReportDateRange.TryResolve(parameter.DefaultRange, DateTime.Today, DayOfWeek.Monday, out _, out _)))
                    errors.Add(ReportText.Format("{0}: '{1}' hazır aralık değil ({2}).", label, parameter.DefaultRange, string.Join(", ", ReportDateRange.Presets.Select(preset => preset.Name))));
            }
            else if (!string.IsNullOrWhiteSpace(parameter.DefaultRange))
            {
                errors.Add(ReportText.Format("{0}: DefaultRange yalnızca aralık parametresinde (Range).", label));
            }

            var used = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            dependencies[parameter.Name] = used;

            if (!string.IsNullOrWhiteSpace(parameter.DefaultExpression))
            {
                try
                {
                    ReportExpression expression = ReportExpression.Parse(parameter.DefaultExpression, new ReportExpressionScope(_ => -1)
                    {
                        Parameters = bindings,
                        Limits = limits,
                        Functions = functions,
                    });
                    used.UnionWith(expression.Parameters);
                    if (expression.ResultType is { } type && type != parameter.Type && !(type == ReportDataType.String && parameter.Type == ReportDataType.Date))
                        errors.Add(ReportText.Format("{0}: varsayılan ifadenin sonucu parametrenin tipinde değil ({1}, beklenen {2}).", label, type, parameter.Type));
                }
                catch (ReportDefinitionException ex)
                {
                    errors.Add(ReportText.Format("{0} varsayılanı: {1}", label, ex.Message));
                }
            }
            else if (parameter.DefaultValue is not null)
            {
                Check(() => ReportParameterResolver.Convert(parameter, parameter.DefaultValue), ReportText.Format("{0} varsayılanı", label));
            }

            foreach (ReportParameterOption option in parameter.Options)
                Check(() => ReportParameterResolver.Convert(parameter with { MultiValue = false }, option.Value), ReportText.Format("{0} seçeneği", label));

            if (parameter.Lookup is { } lookup)
            {
                if (parameter.Options.Count > 0)
                    errors.Add(ReportText.Format("{0}: sabit seçenekler (Options) ya da kaynaktan seçenekler (Lookup), ikisinden biri.", label));
                if (string.IsNullOrWhiteSpace(lookup.ValueField))
                    errors.Add(ReportText.Format("{0}: Lookup.ValueField zorunlu.", label));
                else if (SameSource(lookup))
                {
                    if (!fields.ContainsKey(lookup.ValueField))
                        errors.Add(ReportText.Format("{0}: '{1}' alanı yok.", label, lookup.ValueField));
                    if (lookup.LabelField is { Length: > 0 } labelField && !fields.ContainsKey(labelField))
                        errors.Add(ReportText.Format("{0}: '{1}' alanı yok.", label, labelField));
                }

                if (!string.IsNullOrWhiteSpace(lookup.FilterExpression))
                {
                    try
                    {
                        // Başka kaynakta alanlar burada bilinmez: yalnızca söz dizimi ve parametreler (alanlar çalışırken denetlenir).
                        Func<string, int> index = _ => 0;
                        Func<int, ReportDataType?>? fieldType = null;
                        if (SameSource(lookup))
                        {
                            index = name => fieldNames.FindIndex(n => string.Equals(n, name, StringComparison.OrdinalIgnoreCase));
                            fieldType = i => i >= 0 && i < fieldNames.Count ? fields[fieldNames[i]].Type : (ReportDataType?)null;
                        }

                        ReportExpression expression = ReportExpression.Parse(lookup.FilterExpression, new ReportExpressionScope(index)
                        {
                            FieldType = fieldType,
                            Parameters = bindings,
                            Limits = limits,
                            Functions = functions,
                        });
                        used.UnionWith(expression.Parameters);
                    }
                    catch (ReportDefinitionException ex)
                    {
                        errors.Add(ReportText.Format("{0} seçenek filtresi: {1}", label, ex.Message));
                    }
                }
            }
        }

        try
        {
            ReportParameterResolver.Order(
                Parameters.Where(p => ReportParameterResolver.IsValidName(p.Name)).ToList(),
                p => dependencies.GetValueOrDefault(p.Name) ?? []);
        }
        catch (ReportDefinitionException ex)
        {
            errors.Add(ex.Message);
        }

        void Check(Action action, string owner)
        {
            try
            {
                action();
            }
            catch (ReportDefinitionException ex)
            {
                errors.Add($"{owner}: {ex.Message}");
            }
        }
    }

    /// <summary><see cref="Validate"/> hata bulursa hepsini tek mesajda fırlatır.</summary>
    /// <exception cref="ReportDefinitionException">Tanım geçersiz.</exception>
    public void EnsureValid(
        IReadOnlyList<ReportField> fields,
        ReportExpressionLimits? limits = null,
        IReadOnlyDictionary<string, ReportFunction>? functions = null)
    {
        IReadOnlyList<string> errors = Validate(fields, limits, functions);
        if (errors.Count > 0)
            throw new ReportDefinitionException(string.Join(Environment.NewLine, errors)) { Errors = errors };
    }
}
