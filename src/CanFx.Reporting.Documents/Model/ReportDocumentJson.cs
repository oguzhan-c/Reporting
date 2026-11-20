// Model/ReportDocumentJson.cs: .cfxreport JSON biçimi, sürümleri ve rapor denetimi.
using System.Text.Json;
using System.Text.Json.Nodes;

namespace CanFx.Reporting.Documents;

/// <summary>
/// Belge raporunun JSON biçimi (<c>.cfxreport</c>) ve sürümleri: kaydederken güncel sürüm yazılır, okurken eski sürüm
/// sırayla taşınır, daha yeni sürüm reddedilir (<see cref="ReportDefinitionJson"/> ile aynı yaklaşım).
/// </summary>
public static class ReportDocumentJson
{
    public const int CurrentVersion = 1;

    /// <summary>Dosya uzantısı.</summary>
    public const string Extension = ".cfxreport";

    /// <remarks>Elle yazılmış dosyada öğenin <c>type</c> alanı başta olmak zorunda değil.</remarks>
    public static JsonSerializerOptions Options { get; } = new(JsonSerializerDefaults.Web) { WriteIndented = true, AllowOutOfOrderMetadataProperties = true };

    /// <summary>Sürüm n'den n+1'e taşıma adımları.</summary>
    private static readonly SortedDictionary<int, Action<JsonObject>> Migrations = new();

    public static string Serialize(ReportDocument document)
    {
        ArgumentNullException.ThrowIfNull(document);
        document.SchemaVersion = CurrentVersion;
        return JsonSerializer.Serialize(document, Options);
    }

    /// <exception cref="ReportDefinitionException">JSON bozuk ya da bu CanFx sürümünden yeni.</exception>
    public static ReportDocument Deserialize(string json)
    {
        ArgumentNullException.ThrowIfNull(json);
        JsonNode? node;
        try
        {
            node = JsonNode.Parse(json, documentOptions: new JsonDocumentOptions { CommentHandling = JsonCommentHandling.Skip, AllowTrailingCommas = true });
        }
        catch (JsonException ex)
        {
            throw new ReportDefinitionException(ReportText.Format("Rapor dosyası okunamadı (JSON hatalı): {0}", ex.Message), ex);
        }

        if (node is not JsonObject root)
            throw new ReportDefinitionException(ReportText.Get("Rapor dosyası bir JSON nesnesi olmalı."));

        int version = root.TryGetPropertyValue("schemaVersion", out JsonNode? v) && v is JsonValue value && value.TryGetValue(out int number) ? number : 1;
        if (version > CurrentVersion)
            throw new ReportDefinitionException(ReportText.Format("Rapor dosyası daha yeni bir CanFx sürümüyle kaydedilmiş (şema {0}; bu sürüm en çok {1} okur).", version, CurrentVersion));
        for (; version < CurrentVersion; version++)
            Migrations[version](root);
        root["schemaVersion"] = CurrentVersion;

        try
        {
            return root.Deserialize<ReportDocument>(Options) ?? throw new ReportDefinitionException(ReportText.Get("Rapor dosyası boş."));
        }
        catch (JsonException ex)
        {
            throw new ReportDefinitionException(ReportText.Format("Rapor dosyası okunamadı: {0}", ex.Message), ex);
        }
    }

    /// <summary>
    /// Raporu denetler ve TÜM hataları döndürür: veri tanımı (alanlar, filtreler, parametreler), her bandın ve öğenin
    /// ifadeleri, grup ve sıralama ifadeleri, sayfa ölçüleri. Rider tasarımcısı ve <c>canfxgen report validate</c> bunu kullanır.
    /// </summary>
    /// <param name="document">Rapor.</param>
    /// <param name="fields">Veri kaynağının alanları.</param>
    /// <param name="limits">İfade sınırları.</param>
    /// <param name="functions">Uygulamanın fonksiyonları.</param>
    public static IReadOnlyList<string> Validate(
        ReportDocument document,
        IReadOnlyList<ReportField> fields,
        ReportExpressionLimits? limits = null,
        IReadOnlyDictionary<string, ReportFunction>? functions = null)
    {
        ArgumentNullException.ThrowIfNull(document);
        ArgumentNullException.ThrowIfNull(fields);
        var errors = new List<string>();
        if (document.SchemaVersion > CurrentVersion)
            errors.Add(ReportText.Format("Rapor dosyası daha yeni bir CanFx sürümüyle kaydedilmiş (şema {0}).", document.SchemaVersion));

        ReportDefinition definition = document.ToDefinition();
        IReadOnlyList<string> documentErrors = definition.Validate(fields, limits, functions);
        errors.AddRange(documentErrors);

        (double paperWidth, double paperHeight) = document.Page.PaperMillimeters;
        if (paperWidth <= 0 || paperHeight <= 0)
            errors.Add(ReportText.Get("Sayfa: kağıt ölçüsü pozitif olmalı (Custom için Width ve Height)."));
        else if (document.Page.ContentWidth <= 0 || paperHeight - document.Page.MarginTop - document.Page.MarginBottom <= 0)
            errors.Add(ReportText.Get("Sayfa: kenar boşlukları kağıttan büyük."));

        DocumentScope scope = DocumentScope.Create(document, fields, ReportParameterResolver.Bindings(document.Parameters), System.Globalization.CultureInfo.InvariantCulture, limits ?? ReportExpressionLimits.Default, functions);

        for (int i = 0; i < document.Groups.Count; i++)
            Check($"Groups[{i}].Expression", document.Groups[i].Expression, scope.Plain);
        for (int i = 0; i < document.Sort.Count; i++)
            Check($"Sort[{i}]", document.Sort[i].Expression, scope.Plain);

        foreach ((string name, ReportBand band) in document.Bands)
        {
            bool pageBand = name is "PageHeader" or "PageFooter";
            if (band.Height < 0)
                errors.Add(ReportText.Format("{0}: yükseklik negatif olamaz.", name));
            if (!string.IsNullOrWhiteSpace(band.Visible))
                Check($"{name}.Visible", band.Visible, pageBand ? scope.Full : scope.Aggregates);

            for (int j = 0; j < band.Items.Count; j++)
            {
                ReportItem item = band.Items[j];
                string owner = $"{name}.Items[{j}]{(item.Name is { Length: > 0 } n ? $" ({n})" : string.Empty)}";
                if (item.Width < 0 || item.Height < 0)
                    errors.Add(ReportText.Format("{0}: genişlik ve yükseklik negatif olamaz.", owner));
                if (item.Style is { Length: > 0 } style && !document.Styles.ContainsKey(style))
                    errors.Add(ReportText.Format("{0}: '{1}' biçimi yok.", owner, style));
                if (!string.IsNullOrWhiteSpace(item.Visible))
                    Check($"{owner}.Visible", item.Visible, pageBand ? scope.Full : scope.Aggregates);
                if (item is TextItem text)
                {
                    try
                    {
                        TextTemplate.Parse(text.Text, scope.Full);
                    }
                    catch (ReportDefinitionException ex)
                    {
                        errors.Add($"{owner}: {ex.Message}");
                    }
                }

                if (item is TableItem table)
                {
                    if (table.Columns.Any(w => w <= 0))
                        errors.Add(ReportText.Format("{0}: sütun genişlikleri pozitif olmalı.", owner));
                    for (int r = 0; r < table.Rows.Count; r++)
                    {
                        for (int c = 0; c < table.Rows[r].Cells.Count; c++)
                        {
                            TableCell cell = table.Rows[r].Cells[c];
                            string cellOwner = $"{owner}.Rows[{r}].Cells[{c}]";
                            if (cell.ColSpan < 1)
                                errors.Add(ReportText.Format("{0}: ColSpan en az 1 olmalı.", cellOwner));
                            try
                            {
                                TextTemplate.Parse(cell.Text, scope.Full);
                            }
                            catch (ReportDefinitionException ex)
                            {
                                errors.Add($"{cellOwner}: {ex.Message}");
                            }
                        }
                    }
                }

                if (item is MatrixItem matrix)
                {
                    // Matrix raporun hesaplanmış alanlarını da kullanabilir; onların hataları yukarıda bir kez yazıldı.
                    ReportDefinition pivot = matrix.ToDefinition();
                    pivot.CalculatedFields = document.CalculatedFields;
                    foreach (string error in pivot.Validate(fields, limits, functions).Except(documentErrors))
                        errors.Add($"{owner}: {error}");
                }
            }
        }

        CheckCulture("Culture", document.Culture);
        foreach ((string language, Dictionary<string, string> texts) in document.Translations)
        {
            string owner = $"Translations[{language}]";
            if (!CheckCulture(owner, language))
                continue;
            foreach ((string name, ReportBand band) in document.Bands)
            {
                foreach (string source in band.Items.OfType<TextItem>().Select(t => t.Text)
                             .Concat(band.Items.OfType<TableItem>().SelectMany(t => t.Rows).SelectMany(r => r.Cells).Select(c => c.Text)))
                {
                    if (!texts.TryGetValue(source, out string? translated))
                        continue;
                    try
                    {
                        TextTemplate.Parse(translated, scope.Full);
                    }
                    catch (ReportDefinitionException ex)
                    {
                        errors.Add($"{owner} ({name}): {ex.Message}");
                    }
                }
            }
        }

        return errors;

        bool CheckCulture(string owner, string? culture)
        {
            if (string.IsNullOrWhiteSpace(culture))
                return culture is null;
            try
            {
                _ = System.Globalization.CultureInfo.GetCultureInfo(culture, predefinedOnly: true);
                return true;
            }
            catch (System.Globalization.CultureNotFoundException)
            {
                errors.Add(ReportText.Format("{0}: '{1}' geçerli bir dil değil (ör. tr-TR, en).", owner, culture));
                return false;
            }
        }

        void Check(string owner, string? text, ReportExpressionScope expressionScope)
        {
            if (string.IsNullOrWhiteSpace(text))
            {
                errors.Add(ReportText.Format("{0}: ifade boş.", owner));
                return;
            }

            try
            {
                ReportExpression.Parse(text, expressionScope);
            }
            catch (ReportDefinitionException ex)
            {
                errors.Add($"{owner}: {ex.Message}");
            }
        }
    }

    /// <summary><see cref="Validate"/> hata bulursa hepsini fırlatır.</summary>
    /// <exception cref="ReportDefinitionException">Rapor geçersiz.</exception>
    public static void EnsureValid(
        ReportDocument document,
        IReadOnlyList<ReportField> fields,
        ReportExpressionLimits? limits = null,
        IReadOnlyDictionary<string, ReportFunction>? functions = null)
    {
        IReadOnlyList<string> errors = Validate(document, fields, limits, functions);
        if (errors.Count > 0)
            throw new ReportDefinitionException(string.Join(Environment.NewLine, errors)) { Errors = errors };
    }
}
