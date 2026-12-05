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
    /// <summary>
    /// JSON ayarları: camelCase, girintili; Türkçe karakterler kaçışsız yazılır (<c>"Müşteri"</c>, <c>"M\u00FC..."</c> değil),
    /// dosya VCS diff'inde okunur kalır. Dosya HTML'e gömülmediği için gevşek kaçış güvenlidir.
    /// </summary>
    public static JsonSerializerOptions Options { get; } = new(JsonSerializerDefaults.Web)
    {
        WriteIndented = true,
        AllowOutOfOrderMetadataProperties = true,
        Encoder = System.Text.Encodings.Web.JavaScriptEncoder.UnsafeRelaxedJsonEscaping,
    };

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
    /// <param name="sourceFields">
    /// Alt raporların veri kaynaklarının alanları (kaynak adı → alanlar). Verilirse alt raporların içi de denetlenir;
    /// verilmezse yalnızca bağlantıları.
    /// </param>
    /// <param name="reports">Adıyla verilen alt raporları bulur (<see cref="SubreportItem.ReportName"/>).</param>
    public static IReadOnlyList<string> Validate(
        ReportDocument document,
        IReadOnlyList<ReportField> fields,
        ReportExpressionLimits? limits = null,
        IReadOnlyDictionary<string, ReportFunction>? functions = null,
        IReadOnlyDictionary<string, IReadOnlyList<ReportField>>? sourceFields = null,
        Func<string, ReportDocument?>? reports = null)
    {
        ArgumentNullException.ThrowIfNull(document);
        ArgumentNullException.ThrowIfNull(fields);
        return ValidateCore(document, fields, limits, functions, sourceFields, reports, depth: 0);
    }

    private static List<string> ValidateCore(
        ReportDocument document,
        IReadOnlyList<ReportField> fields,
        ReportExpressionLimits? limits,
        IReadOnlyDictionary<string, ReportFunction>? functions,
        IReadOnlyDictionary<string, IReadOnlyList<ReportField>>? sourceFields,
        Func<string, ReportDocument?>? reports,
        int depth,
        ReportExpressionScope? parent = null)
    {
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
        if (document.Page.RollPaper && document.Page.RollPaperMaxLength < 50)
            errors.Add(ReportText.Get("Sayfa: RollPaperMaxLength en az 50 mm olmalı."));
        if (document.TopMargin is { } topMargin && topMargin.Height > document.Page.MarginTop + 0.01)
            errors.Add(ReportText.Format("{0}: yükseklik ({1} mm) kenar boşluğundan ({2} mm) büyük.", "TopMargin", topMargin.Height, document.Page.MarginTop));
        if (document.BottomMargin is { } bottomMargin && bottomMargin.Height > document.Page.MarginBottom + 0.01)
            errors.Add(ReportText.Format("{0}: yükseklik ({1} mm) kenar boşluğundan ({2} mm) büyük.", "BottomMargin", bottomMargin.Height, document.Page.MarginBottom));
        if (document.VerticalBands is { } vertical)
        {
            if (document.Detail is not null)
                errors.Add(ReportText.Get("VerticalBands: Detail bandıyla birlikte kullanılamaz (dikey detay onun yerine basılır)."));
            if (vertical.Detail is null)
                errors.Add(ReportText.Get("VerticalBands: Detail bandı gerekli."));
            if (vertical.HeaderWidth < 0 || vertical.DetailWidth <= 0 || vertical.TotalWidth < 0)
                errors.Add(ReportText.Get("VerticalBands: genişlikler pozitif olmalı."));
            else if (vertical.HeaderWidth + vertical.DetailWidth > document.Page.ContentWidth + 0.01)
                errors.Add(ReportText.Get("VerticalBands: başlık ve bir detay sütunu sayfa genişliğine sığmıyor."));
        }

        // Stil sayfası birleştirilmemişse (tasarımcı) biçimleri burada bilinmez: adlar denetlenmez.
        bool HasStyle(string name) => document.Styles.ContainsKey(name) || !string.IsNullOrWhiteSpace(document.StyleSheet);

        DocumentScope scope = DocumentScope.Create(document, fields, ReportParameterResolver.Bindings(document.Parameters), System.Globalization.CultureInfo.InvariantCulture, limits ?? ReportExpressionLimits.Default, functions, parent);

        for (int i = 0; i < document.Groups.Count; i++)
        {
            ReportGroup group = document.Groups[i];
            Check($"Groups[{i}].Expression", group.Expression, scope.Plain);
            if (!string.IsNullOrWhiteSpace(group.DescendingExpression))
                Check($"Groups[{i}].DescendingExpression", group.DescendingExpression, scope.Plain);
            if (!string.IsNullOrWhiteSpace(group.SortExpression))
                Check($"Groups[{i}].SortExpression", group.SortExpression, scope.Aggregates);
            if (group.Top < 0)
                errors.Add(ReportText.Format("{0}: Top negatif olamaz.", $"Groups[{i}]"));
        }

        for (int i = 0; i < document.Sort.Count; i++)
        {
            Check($"Sort[{i}]", document.Sort[i].Expression, scope.Plain);
            if (!string.IsNullOrWhiteSpace(document.Sort[i].DescendingExpression))
                Check($"Sort[{i}].DescendingExpression", document.Sort[i].DescendingExpression, scope.Plain);
        }

        foreach ((string ruleName, FormattingRule sheetRule) in document.RuleSheet)
            CheckRules($"RuleSheet[{ruleName}]", [sheetRule], scope.Aggregates);

        foreach ((string name, ReportBand band) in document.Bands)
        {
            bool pageBand = name is "PageHeader" or "PageFooter" or "TopMargin" or "BottomMargin";
            if (band.Height < 0)
                errors.Add(ReportText.Format("{0}: yükseklik negatif olamaz.", name));
            if (band.Style is { Length: > 0 } bandStyle && !document.Styles.ContainsKey(bandStyle))
                errors.Add(ReportText.Format("{0}: '{1}' biçimi yok.", $"{name}.Style", bandStyle));
            if (!string.IsNullOrWhiteSpace(band.Visible))
                Check($"{name}.Visible", band.Visible, pageBand ? scope.Full : scope.Aggregates);
            CheckBindings(name, band.Bindings, pageBand ? scope.Full : scope.Aggregates);
            CheckRules(name, band.Rules, pageBand ? scope.Full : scope.Aggregates);
            if (band.FillEmptySpace && name != "Detail")
                errors.Add(ReportText.Format("{0}: FillEmptySpace yalnızca detay bandında kullanılır.", name));
            if (band.DrillDownControl is { Length: > 0 } control)
            {
                // Denetleyen öğe daha dıştaki bir grubun başlığında olmalı.
                int bandLevel = name == "Detail" ? document.Groups.Count
                    : name.StartsWith("Groups[", StringComparison.Ordinal) ? int.Parse(name[7..name.IndexOf(']', StringComparison.Ordinal)], System.Globalization.CultureInfo.InvariantCulture)
                    : -1;
                int ownerLevel = Enumerable.Range(0, document.Groups.Count)
                    .FirstOrDefault(g => ReportItems.Flatten(document.Groups[g].Header?.Items ?? []).Any(e => string.Equals(e.Item.Name, control, StringComparison.OrdinalIgnoreCase)), -1);
                if (bandLevel < 0)
                    errors.Add(ReportText.Format("{0}: DrillDownControl yalnızca detay ve grup bantlarında kullanılır.", name));
                else if (ownerLevel < 0 || ownerLevel >= bandLevel)
                    errors.Add(ReportText.Format("{0}: '{1}' öğesi daha dıştaki bir grubun başlığında yok.", $"{name}.DrillDownControl", control));
            }
            if (band.ColumnCount < 1)
                errors.Add(ReportText.Format("{0}: ColumnCount en az 1 olmalı.", name));
            else if (band.ColumnCount > 1 && name != "Detail")
                errors.Add(ReportText.Format("{0}: çok sütun yalnızca detay bandında kullanılır.", name));
            else if (band.ColumnCount > 1 && band.ColumnWidth is { } columnWidth
                     && (columnWidth * band.ColumnCount) + (band.ColumnSpacing * (band.ColumnCount - 1)) > document.Page.ContentWidth + 0.01)
                errors.Add(ReportText.Format("{0}: sütunlar sayfanın genişliğine sığmıyor.", name));
            CheckStyle($"{name}.OddStyle", band.OddStyle);
            CheckStyle($"{name}.EvenStyle", band.EvenStyle);

            foreach ((string path, ReportItem item) in ReportItems.Flatten(band.Items))
            {
                string owner = $"{name}.{path}{(item.Name is { Length: > 0 } n ? $" ({n})" : string.Empty)}";
                if (item.Width < 0 || item.Height < 0)
                    errors.Add(ReportText.Format("{0}: genişlik ve yükseklik negatif olamaz.", owner));
                if (item.Style is { Length: > 0 } style && !HasStyle(style))
                    errors.Add(ReportText.Format("{0}: '{1}' biçimi yok.", owner, style));
                if (!string.IsNullOrWhiteSpace(item.Visible))
                    Check($"{owner}.Visible", item.Visible, pageBand ? scope.Full : scope.Aggregates);
                CheckBindings(owner, item.Bindings, scope.Full);
                CheckRules(owner, item.Rules, pageBand ? scope.Full : scope.Aggregates);
                foreach (string ruleName in item.RuleNames)
                {
                    if (!document.RuleSheet.ContainsKey(ruleName))
                        errors.Add(ReportText.Format("{0}: '{1}' kuralı kural sayfasında yok.", $"{owner}.RuleNames", ruleName));
                }

                CheckTemplate($"{owner}.Bookmark", item.Bookmark);
                CheckTemplate($"{owner}.Anchor", item.Anchor);
                if (CheckTemplate($"{owner}.Url", item.Url) is { IsConstant: true }
                    && ReportDocumentEngine.SafeUrlOf(item.Url!.Replace("{{", "{", StringComparison.Ordinal).Replace("}}", "}", StringComparison.Ordinal)) is null)
                    errors.Add(ReportText.Format("{0}: bağlantı http(s), mailto, tel, ftp, göreli adres ya da #ad olmalı.", $"{owner}.Url"));
                if (item.BookmarkLevel < 0)
                    errors.Add(ReportText.Format("{0}: BookmarkLevel negatif olamaz.", owner));
                if (item.DrillThrough is { } drill)
                {
                    if (string.IsNullOrWhiteSpace(drill.Report))
                        errors.Add(ReportText.Format("{0}: ayrıntı raporunun adı boş.", $"{owner}.DrillThrough"));
                    foreach ((string parameter, string value) in drill.Parameters)
                        Check($"{owner}.DrillThrough.Parameters[{parameter}]", value, scope.Full);
                }

                if (item is TextItem { SortField.Length: > 0 } sortable)
                    Check($"{owner}.SortField", sortable.SortField, scope.Plain);
                if (item is TextItem text)
                {
                    if (text.Angle is < -360 or > 360)
                        errors.Add(ReportText.Format("{0}: Angle -360 ile 360 arasında olmalı.", owner));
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
                        CheckBindings($"{owner}.Rows[{r}]", table.Rows[r].Bindings, scope.Full);
                        CheckRules($"{owner}.Rows[{r}]", table.Rows[r].Rules, scope.Full);
                        CheckStyle($"{owner}.Rows[{r}].OddStyle", table.Rows[r].OddStyle);
                        CheckStyle($"{owner}.Rows[{r}].EvenStyle", table.Rows[r].EvenStyle);
                        for (int c = 0; c < table.Rows[r].Cells.Count; c++)
                        {
                            TableCell cell = table.Rows[r].Cells[c];
                            string cellOwner = $"{owner}.Rows[{r}].Cells[{c}]";
                            if (cell.ColSpan < 1)
                                errors.Add(ReportText.Format("{0}: ColSpan en az 1 olmalı.", cellOwner));
                            if (cell.RowSpan < 1)
                                errors.Add(ReportText.Format("{0}: RowSpan en az 1 olmalı.", cellOwner));
                            CheckBindings(cellOwner, cell.Bindings, scope.Full);
                            CheckRules(cellOwner, cell.Rules, scope.Full);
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

                if (item is SubreportItem subreport)
                    CheckSubreport(owner, subreport);

                if (item is SparklineItem spark)
                    Check($"{owner}.Value", spark.Value, scope.Full);
                if (item is GaugeItem gauge)
                {
                    Check($"{owner}.Value", gauge.Value, scope.Full);
                    if (!string.IsNullOrWhiteSpace(gauge.Target))
                        Check($"{owner}.Target", gauge.Target, scope.Full);
                    if (gauge.Maximum <= gauge.Minimum)
                        errors.Add(ReportText.Format("{0}: Maximum, Minimum'dan büyük olmalı.", owner));
                }

                if (item is RichTextItem { IsLiteralRtf: false } rich)
                    CheckTemplate($"{owner}.Text", rich.Text);

                if (item is CharacterCombItem comb)
                {
                    CheckTemplate($"{owner}.Text", comb.Text);
                    if (comb.CellWidth <= 0 || comb.CellHeight <= 0 || comb.Spacing < 0)
                        errors.Add(ReportText.Format("{0}: kutu ölçüleri pozitif olmalı.", owner));
                }

                if (item is ShapeItem { Sides: < 3 or > 24 })
                    errors.Add(ReportText.Format("{0}: Sides 3 ile 24 arasında olmalı.", owner));

                if (item is BarcodeItem barcode)
                {
                    try
                    {
                        TextTemplate template = TextTemplate.Parse(barcode.Text, scope.Full);
                        if (template.IsConstant)
                        {
                            // Sabit değer: tasarımda kodlanabiliyor mu denetlenir.
                            string value = template.Evaluate([], new ReportEvaluationContext(), (_, _) => string.Empty);
                            _ = barcode.Symbology switch
                            {
                                BarcodeSymbology.QRCode => (object)Barcodes.QrCode(System.Text.Encoding.UTF8.GetBytes(value), (int)barcode.ErrorCorrection),
                                BarcodeSymbology.DataMatrix => Barcodes.DataMatrix(value),
                                BarcodeSymbology.Code39 => Barcodes.Code39(value),
                                BarcodeSymbology.Ean13 => Barcodes.Ean13(value),
                                BarcodeSymbology.Ean8 => Barcodes.Ean8(value),
                                BarcodeSymbology.UpcA => Barcodes.UpcA(value),
                                BarcodeSymbology.Interleaved2of5 => Barcodes.Interleaved2of5(value),
                                BarcodeSymbology.Codabar => Barcodes.Codabar(value),
                                BarcodeSymbology.Code93 => Barcodes.Code93(value),
                                _ => Barcodes.Code128(value),
                            };
                        }
                    }
                    catch (ReportDefinitionException ex)
                    {
                        errors.Add($"{owner}: {ex.Message}");
                    }
                    catch (Barcodes.InvalidValueException ex)
                    {
                        errors.Add($"{owner}: {ex.Message}");
                    }
                }

                if (item is CheckBoxItem box)
                {
                    Check($"{owner}.Checked", string.IsNullOrWhiteSpace(box.Checked) ? "false" : box.Checked, scope.Full);
                    if (!string.IsNullOrEmpty(box.Text))
                    {
                        try
                        {
                            TextTemplate.Parse(box.Text, scope.Full);
                        }
                        catch (ReportDefinitionException ex)
                        {
                            errors.Add($"{owner}: {ex.Message}");
                        }
                    }
                }

                if (item is PageInfoItem info)
                {
                    if (info.RunningGroup is { } level && (level < 1 || level > document.Groups.Count))
                        errors.Add(ReportText.Format("{0}: RunningGroup 1 ile {1} arasında olmalı (grup düzeyi).", owner, document.Groups.Count));
                    try
                    {
                        TextTemplate.Parse(info.ToText().Text, scope.Full);
                    }
                    catch (ReportDefinitionException ex)
                    {
                        errors.Add($"{owner}: {ex.Message}");
                    }
                }

                if (item is ImageItem image)
                {
                    if (!string.IsNullOrWhiteSpace(image.Source))
                        Check($"{owner}.Source", image.Source, scope.Full);
                    else if (!string.IsNullOrWhiteSpace(image.Data) && ReportImage.Load(image.Data, document.Images) is null)
                        errors.Add(ReportText.Format("{0}: görüntü tanınmadı (PNG, JPEG, GIF ya da BMP; base64, data: metni ya da raporun görüntüsünün adı).", owner));
                }

                if (item is PdfContentItem pdf)
                {
                    if (!string.IsNullOrWhiteSpace(pdf.Source))
                        Check($"{owner}.Source", pdf.Source, scope.Full);
                    else if (string.IsNullOrWhiteSpace(pdf.Data))
                        errors.Add(ReportText.Format("{0}: PDF kaynağı (Source ya da Data) gerekli.", owner));
                    if (!PageRanges.IsValid(pdf.PageRange))
                        errors.Add(ReportText.Format("{0}: '{1}' sayfa listesi değil (ör. 1,3-5).", $"{owner}.PageRange", pdf.PageRange));
                }

                if (item is ChartItem chart)
                {
                    if (!string.IsNullOrWhiteSpace(chart.Category))
                        Check($"{owner}.Category", chart.Category, scope.Plain);
                    for (int s = 0; s < chart.Series.Count; s++)
                    {
                        if (string.IsNullOrWhiteSpace(chart.Series[s].Value))
                            errors.Add(ReportText.Format("{0}: seri değeri boş olamaz.", $"{owner}.Series[{s}]"));
                        else
                            Check($"{owner}.Series[{s}].Value", chart.Series[s].Value, scope.Aggregates);
                        if (!string.IsNullOrWhiteSpace(chart.Series[s].Filter))
                            Check($"{owner}.Series[{s}].Filter", chart.Series[s].Filter!, scope.Plain);
                        if (!string.IsNullOrWhiteSpace(chart.Series[s].Weight))
                            Check($"{owner}.Series[{s}].Weight", chart.Series[s].Weight!, scope.Aggregates);
                        if (chart.Series[s].Pane is < 0 or > 9)
                            errors.Add(ReportText.Format("{0}: panel 0 ile 9 arasında olmalı.", $"{owner}.Series[{s}].Pane"));
                        if (chart.Series[s].MarkerSize is <= 0 || chart.Series[s].LineWidth is <= 0)
                            errors.Add(ReportText.Format("{0}: işaret boyutu ve çizgi kalınlığı pozitif olmalı.", $"{owner}.Series[{s}]"));
                    }

                    if (chart.MaxCategories < 1)
                        errors.Add(ReportText.Format("{0}: MaxCategories en az 1 olmalı.", owner));
                    if (!string.IsNullOrWhiteSpace(chart.SeriesField))
                        Check($"{owner}.SeriesField", chart.SeriesField, scope.Plain);
                    if (chart.ValueMin is { } low && chart.ValueMax is { } high && high <= low)
                        errors.Add(ReportText.Format("{0}: ValueMax, ValueMin'den büyük olmalı.", owner));
                    for (int b = 0; b < chart.ScaleBreaks.Count; b++)
                    {
                        if (!(chart.ScaleBreaks[b].To > chart.ScaleBreaks[b].From))
                            errors.Add(ReportText.Format("{0}: kırılmanın sonu (To) başından (From) büyük olmalı.", $"{owner}.ScaleBreaks[{b}]"));
                    }

                    if ((chart.ScaleBreaks.Count > 0 || chart.AutoScaleBreaks) && chart.ValueLogarithmic)
                        errors.Add(ReportText.Format("{0}: eksen kırılması logaritmik eksenle kullanılamaz.", owner));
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

        for (int d = 0; d < document.DetailReports.Count; d++)
            CheckDetail($"DetailReports[{d}]{(document.DetailReports[d].Name is { Length: > 0 } n ? $" ({n})" : string.Empty)}", document.DetailReports[d]);

        var bandNames = document.Bands.Select(b => b.Name).ToHashSet(StringComparer.OrdinalIgnoreCase);
        for (int c = 0; c < document.CrossBandItems.Count; c++)
        {
            CrossBandItem cross = document.CrossBandItems[c];
            foreach (string band in new[] { cross.StartBand, cross.EndBand })
            {
                if (!bandNames.Contains(band))
                    errors.Add(ReportText.Format("{0}: '{1}' bandı raporda yok.", $"CrossBandItems[{c}]", band));
            }
        }

        if (document.ExportOptions is { } exportOptions)
            errors.AddRange(exportOptions.Errors());

        if (document.Watermark is { } watermark)
        {
            if (!string.IsNullOrWhiteSpace(watermark.Text))
            {
                try
                {
                    TextTemplate.Parse(watermark.Text, scope.Full);
                }
                catch (ReportDefinitionException ex)
                {
                    errors.Add($"Watermark: {ex.Message}");
                }
            }

            if (!string.IsNullOrWhiteSpace(watermark.Image) && ReportImage.Load(watermark.Image, document.Images) is null)
                errors.Add(ReportText.Format("{0}: görüntü tanınmadı (PNG, JPEG, GIF ya da BMP; base64, data: metni ya da raporun görüntüsünün adı).", "Watermark"));
            if (!watermark.PagesValid())
                errors.Add(ReportText.Format("Watermark: '{0}' sayfa listesi değil (ör. 1,3-5).", watermark.Pages));
        }

        foreach ((string name, string data) in document.Images)
        {
            if (ReportImage.Load(data, null) is null)
                errors.Add(ReportText.Format("{0}: görüntü tanınmadı (PNG, JPEG, GIF ya da BMP; base64, data: metni ya da raporun görüntüsünün adı).", $"Images[{name}]"));
        }

        CheckCulture("Culture", document.Culture);
        foreach ((string language, Dictionary<string, string> texts) in document.Translations)
        {
            string owner = $"Translations[{language}]";
            if (!CheckCulture(owner, language))
                continue;
            foreach ((string name, ReportBand band) in document.Bands)
            {
                List<ReportItem> all = ReportItems.Flatten(band.Items).Select(e => e.Item).ToList();
                foreach (string source in all.OfType<TextItem>().Select(t => t.Text)
                             .Concat(all.OfType<TableItem>().SelectMany(t => t.Rows).SelectMany(r => r.Cells).Select(c => c.Text)))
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

        void CheckDetail(string owner, DetailReportBand detail)
        {
            if (!string.IsNullOrWhiteSpace(detail.DataMember))
            {
                // İç içe koleksiyon: alanlar ana satırın alanından.
                ReportField? member = fields.FirstOrDefault(f => string.Equals(f.Name, detail.DataMember, StringComparison.OrdinalIgnoreCase));
                if (member?.Items is not { } itemFields)
                {
                    errors.Add(ReportText.Format("{0}: '{1}' alanı iç içe koleksiyon değil.", owner, detail.DataMember));
                    return;
                }

                if (depth + 1 > ReportDocumentSources.MaxDepth)
                    return;
                foreach (string error in ValidateCore(detail.Prepare(document), itemFields, limits, functions, sourceFields, reports, depth + 1, scope.Plain))
                    errors.Add($"{owner} → {error}");
                return;
            }

            bool keys = !string.IsNullOrWhiteSpace(detail.ParentKey) && !string.IsNullOrWhiteSpace(detail.ChildKey);
            if (!keys)
                errors.Add(ReportText.Format("{0}: ParentKey ve ChildKey verilmeli (ör. [id] ve [orderId]).", owner));
            else
                Check($"{owner}.ParentKey", detail.ParentKey, scope.Plain);
            if (string.IsNullOrWhiteSpace(detail.Report.DataSource))
            {
                errors.Add(ReportText.Format("{0}: detay raporunun veri kaynağı (DataSource) verilmeli.", owner));
                return;
            }

            if (sourceFields is null)
                return; // alanlar bilinmiyor: çalışırken denetlenir
            if (!sourceFields.TryGetValue(detail.Report.DataSource, out IReadOnlyList<ReportField>? childFields))
            {
                errors.Add(ReportText.Format("{0}: '{1}' veri kaynağı yok.", owner, detail.Report.DataSource));
                return;
            }

            if (depth + 1 > ReportDocumentSources.MaxDepth)
            {
                errors.Add(ReportText.Format("Alt raporlar çok derin iç içe (sınır {0}): rapor kendini çağırıyor olabilir.", ReportDocumentSources.MaxDepth));
                return;
            }

            ReportDocument child = detail.Prepare(document);
            foreach (string error in ValidateCore(child, childFields, limits, functions, sourceFields, reports, depth + 1, scope.Plain))
                errors.Add($"{owner} → {error}");
            if (keys)
            {
                DocumentScope childScope = DocumentScope.Create(child, childFields, ReportParameterResolver.Bindings(child.Parameters), System.Globalization.CultureInfo.InvariantCulture, limits ?? ReportExpressionLimits.Default, functions);
                Check($"{owner}.ChildKey", detail.ChildKey, childScope.Plain);
            }
        }

        void CheckSubreport(string owner, SubreportItem item)
        {
            bool inline = item.Report is not null;
            bool named = !string.IsNullOrWhiteSpace(item.ReportName);
            if (inline == named)
            {
                errors.Add(ReportText.Format("{0}: alt rapor için Report ya da ReportName verilmeli (ikisi birden değil).", owner));
                return;
            }

            foreach ((string parameter, string expression) in item.Parameters)
                Check($"{owner}.Parameters[{parameter}]", expression, scope.Aggregates);

            ReportDocument? sub = item.Report ?? reports?.Invoke(item.ReportName!);
            if (sub is null)
            {
                if (reports is not null)
                    errors.Add(ReportText.Format("{0}: '{1}' raporu bulunamadı.", owner, item.ReportName));
                return;
            }

            foreach (string parameter in item.Parameters.Keys.Where(k => !sub.Parameters.Any(p => string.Equals(p.Name, k, StringComparison.OrdinalIgnoreCase))))
                errors.Add(ReportText.Format("{0}: '{1}' parametresi alt raporda yok.", owner, parameter));
            // Bağlanmamış zorunlu parametre (boş olamaz, varsayılanı yok): alt rapor her satırda hata verirdi.
            foreach (ReportParameter required in sub.Parameters.Where(p => !p.AllowNull && p.DefaultValue is null && string.IsNullOrWhiteSpace(p.DefaultExpression) && !p.Range
                && !item.Parameters.Keys.Any(k => string.Equals(k, p.Name, StringComparison.OrdinalIgnoreCase))))
            {
                errors.Add(ReportText.Format("{0}: alt raporun zorunlu '{1}' parametresi bağlanmadı.", owner, required.Name));
            }

            if (sourceFields is null)
                return; // alanlar bilinmiyor: alt raporun içi çalışırken denetlenir
            if (depth + 1 > ReportDocumentSources.MaxDepth)
            {
                errors.Add(ReportText.Format("Alt raporlar çok derin iç içe (sınır {0}): rapor kendini çağırıyor olabilir.", ReportDocumentSources.MaxDepth));
                return;
            }

            IReadOnlyList<ReportField> subFields = [];
            if (!string.IsNullOrWhiteSpace(sub.DataSource))
            {
                if (!sourceFields.TryGetValue(sub.DataSource, out IReadOnlyList<ReportField>? found))
                {
                    errors.Add(ReportText.Format("{0}: '{1}' veri kaynağı yok.", owner, sub.DataSource));
                    return;
                }

                subFields = found;
            }

            foreach (string error in ValidateCore(sub, subFields, limits, functions, sourceFields, reports, depth + 1))
                errors.Add($"{owner} → {error}");
        }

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

        void CheckRules(string owner, List<FormattingRule>? rules, ReportExpressionScope expressionScope)
        {
            for (int r = 0; r < (rules?.Count ?? 0); r++)
            {
                FormattingRule rule = rules![r];
                if (string.IsNullOrWhiteSpace(rule.Condition))
                    errors.Add(ReportText.Format("{0}: koşul boş olamaz.", $"{owner}.Rules[{r}]"));
                else
                    Check($"{owner}.Rules[{r}].Condition", rule.Condition, expressionScope);
                if (string.IsNullOrEmpty(rule.Style) && rule.Visible is null)
                    errors.Add(ReportText.Format("{0}: biçim (Style) ya da görünürlük (Visible) verilmeli.", $"{owner}.Rules[{r}]"));
                else if (rule.Style.Length > 0 && !HasStyle(rule.Style))
                    errors.Add(ReportText.Format("{0}: '{1}' biçimi yok.", $"{owner}.Rules[{r}]", rule.Style));
            }
        }

        void CheckStyle(string owner, string? style)
        {
            if (style is { Length: > 0 } && !HasStyle(style))
                errors.Add(ReportText.Format("{0}: '{1}' biçimi yok.", owner, style));
        }

        void CheckBindings(string owner, Dictionary<string, string>? bindings, ReportExpressionScope expressionScope)
        {
            if (bindings is null)
                return;
            foreach ((string key, string expression) in bindings)
            {
                if (StyleBindings.KnownKey(key) is null)
                    errors.Add(ReportText.Format("{0}: '{1}' bağlanabilir bir özellik değil ({2}).", owner, key, string.Join(", ", StyleBindings.Keys)));
                else
                    Check($"{owner}.Bindings[{key}]", expression, expressionScope);
            }
        }

        TextTemplate? CheckTemplate(string owner, string? text)
        {
            if (string.IsNullOrWhiteSpace(text))
                return null;
            try
            {
                return TextTemplate.Parse(text, scope.Full);
            }
            catch (ReportDefinitionException ex)
            {
                errors.Add($"{owner}: {ex.Message}");
                return null;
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
        IReadOnlyDictionary<string, ReportFunction>? functions = null,
        IReadOnlyDictionary<string, IReadOnlyList<ReportField>>? sourceFields = null,
        Func<string, ReportDocument?>? reports = null)
    {
        IReadOnlyList<string> errors = Validate(document, fields, limits, functions, sourceFields, reports);
        if (errors.Count > 0)
            throw new ReportDefinitionException(string.Join(Environment.NewLine, errors)) { Errors = errors };
    }
}
