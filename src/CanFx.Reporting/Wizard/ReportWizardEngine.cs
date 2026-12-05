// Wizard/ReportWizardEngine.cs: Sihirbaz motoru: adımları doğrular, önizleme üretir, sonunda rapor tanımı oluşturur.
// Rider eklentisi bu arayüzü kullanarak sihirbaz akışını yönetir.
namespace CanFx.Reporting;

/// <summary>
/// Sihirbaz motoru: adımları yönetir, doğrular ve sonunda <see cref="ReportDefinition"/> üretir.
/// Rider eklentisi bu arayüzü kullanır; web'de sihirbaz yok (tasarım gereği).
/// </summary>
public interface IReportWizardEngine
{
    /// <summary>Yeni sihirbaz oturumu başlatır: rapor türüne göre adımlar oluşturulur.</summary>
    /// <param name="type">Oluşturulacak rapor türü.</param>
    /// <returns>Sihirbaz adımları (ilk adım etkin).</returns>
    IReadOnlyList<ReportWizardStep> CreateSteps(ReportWizardType type);

    /// <summary>Veri kaynağı seçildiğinde alanları doldurur.</summary>
    /// <param name="step">Veri kaynağı adımı.</param>
    /// <param name="cancellationToken">İptal belirteci.</param>
    Task PopulateFieldsAsync(DataSourceStep step, CancellationToken cancellationToken = default);

    /// <summary>Tüm adımları doğrular ve hataları toplar.</summary>
    /// <param name="steps">Sihirbaz adımları.</param>
    /// <returns>Hata mesajları (boşsa geçerli).</returns>
    IReadOnlyList<string> ValidateAll(IReadOnlyList<ReportWizardStep> steps);

    /// <summary>Önizleme üretir: örnek veriyle raporu çalıştırır.</summary>
    /// <param name="steps">Tamamlanmış adımlar.</param>
    /// <param name="cancellationToken">İptal belirteci.</param>
    Task<ReportResult?> PreviewAsync(IReadOnlyList<ReportWizardStep> steps, CancellationToken cancellationToken = default);

    /// <summary>Sihirbaz tamamlandığında rapor tanımını üretir.</summary>
    /// <param name="steps">Tamamlanmış ve doğrulanmış adımlar.</param>
    /// <returns>Üretilen rapor tanımı.</returns>
    ReportDefinition Build(IReadOnlyList<ReportWizardStep> steps);
}

/// <summary>
/// Varsayılan sihirbaz motoru: adımları oluşturur, alanları doldurur, doğrular ve rapor tanımı üretir.
/// </summary>
internal sealed class ReportWizardEngine(IReportService reports) : IReportWizardEngine
{
    public IReadOnlyList<ReportWizardStep> CreateSteps(ReportWizardType type)
    {
        var steps = new List<ReportWizardStep>
        {
            new DataSourceStep(),
            new FieldSelectionStep(),
        };

        // Tablo ve çapraz tablo: gruplama, özet, filtre
        if (type is ReportWizardType.Table or ReportWizardType.CrossTab)
        {
            steps.Add(new GroupingStep());
            steps.Add(new SummaryStep());
        }

        steps.Add(new FilterStep());
        steps.Add(new LayoutStep());

        // Grafik raporu: grafik adımı
        if (type == ReportWizardType.Chart)
            steps.Add(new ChartStep());

        // Etiket raporu: etiket adımı
        if (type == ReportWizardType.Label)
            steps.Add(new LabelStep());

        steps.Add(new StyleStep());
        steps.Add(new PreviewStep());

        return steps;
    }

    public async Task PopulateFieldsAsync(DataSourceStep step, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(step);

        // Kayıtlı veri kaynaklarını listele
        if (step.AvailableSources.Count == 0)
        {
            foreach (var source in reports.DataSources)
            {
                step.AvailableSources.Add(new WizardDataSourceInfo
                {
                    Name = source.Name,
                    Caption = source.Caption,
                    Fields = [.. source.Fields],
                });
            }
        }

        // Seçilen kaynağın alanlarını doldur
        if (!string.IsNullOrWhiteSpace(step.SelectedSource))
        {
            var info = step.AvailableSources.FirstOrDefault(s => s.Name == step.SelectedSource);
            if (info is not null)
                step.SelectedFields = [.. info.Fields];
        }
    }

    public IReadOnlyList<string> ValidateAll(IReadOnlyList<ReportWizardStep> steps)
    {
        ArgumentNullException.ThrowIfNull(steps);
        var errors = new List<string>();
        foreach (ReportWizardStep step in steps)
        {
            if (step.Status == WizardStepStatus.Skipped)
                continue;
            IReadOnlyList<string> stepErrors = step.Validate();
            foreach (string error in stepErrors)
                errors.Add($"{step.Title}: {error}");
        }
        return errors;
    }

    public async Task<ReportResult?> PreviewAsync(IReadOnlyList<ReportWizardStep> steps, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(steps);
        try
        {
            ReportDefinition definition = Build(steps);
            return await reports.RunAsync(definition, null, cancellationToken).ConfigureAwait(false);
        }
        catch (Exception ex) when (ex is ReportDefinitionException or ReportAccessDeniedException)
        {
            return null;
        }
    }

    public ReportDefinition Build(IReadOnlyList<ReportWizardStep> steps)
    {
        ArgumentNullException.ThrowIfNull(steps);

        var dataStep = steps.OfType<DataSourceStep>().FirstOrDefault()
            ?? throw new ReportDefinitionException(ReportText.Get("Veri kaynağı adımı bulunamadı."));
        var fieldStep = steps.OfType<FieldSelectionStep>().FirstOrDefault()
            ?? throw new ReportDefinitionException(ReportText.Get("Alan seçimi adımı bulunamadı."));
        var filterStep = steps.OfType<FilterStep>().FirstOrDefault();
        var groupStep = steps.OfType<GroupingStep>().FirstOrDefault();
        var summaryStep = steps.OfType<SummaryStep>().FirstOrDefault();
        var previewStep = steps.OfType<PreviewStep>().FirstOrDefault();

        var definition = new ReportDefinition
        {
            DataSource = dataStep.SelectedSource,
            Title = previewStep?.ReportTitle,
        };

        // Satır boyutları (gruplamadan veya alan seçiminden)
        if (groupStep?.Groups is { Count: > 0 } groups)
        {
            definition.Rows = groups.Select(g => new ReportDimension(g.Field)
            {
                DateGrouping = g.DateGrouping,
                RangeSize = g.RangeSize,
                Sort = g.SortDirection == SortDirection.Descending ? DimensionSort.KeyDescending : DimensionSort.KeyAscending,
                Top = g.TopN > 0 ? g.TopN : null,
            }).ToList();
        }
        else
        {
            // Alan seçiminden satır boyutları
            definition.Rows = fieldStep.Selections
                .Where(s => s.Role == WizardFieldRole.Row)
                .OrderBy(s => s.Order)
                .Select(s => new ReportDimension(s.Field))
                .ToList();
        }

        // Sütun boyutları (çapraz tabloda)
        definition.Columns = fieldStep.Selections
            .Where(s => s.Role == WizardFieldRole.Column)
            .OrderBy(s => s.Order)
            .Select(s => new ReportDimension(s.Field))
            .ToList();

        // Ölçüler (özet adımından veya değer alanlarından)
        if (summaryStep?.Summaries is { Count: > 0 } summaries)
        {
            definition.Measures = summaries.Select(s => new ReportMeasure(s.Field, s.Aggregate)
            {
                Caption = s.Caption,
                Format = s.Format,
                Display = s.Display,
            }).ToList();
        }
        else
        {
            definition.Measures = fieldStep.Selections
                .Where(s => s.Role == WizardFieldRole.Value)
                .OrderBy(s => s.Order)
                .Select(s => new ReportMeasure(s.Field, s.Aggregate)
                {
                    Caption = s.Caption,
                    Format = s.Format,
                }).ToList();
        }

        // Filtreler
        if (filterStep?.Filters is { Count: > 0 } filters)
        {
            definition.Filters = filters
                .Where(f => !f.IsParameter)
                .Select(f => new ReportFilter(f.Field, f.Operator, f.Values.Select(v => (object?)v).ToList()))
                .ToList();

            // Parametreler
            definition.Parameters = filters
                .Where(f => f.IsParameter && !string.IsNullOrWhiteSpace(f.ParameterName))
                .Select(f => new ReportParameter(
                    f.ParameterName!,
                    dataStep.SelectedFields.FirstOrDefault(sf => sf.Name == f.Field)?.Type ?? ReportDataType.String)
                {
                    Caption = f.ParameterCaption,
                }).ToList();
        }

        if (!string.IsNullOrWhiteSpace(filterStep?.FilterExpression))
            definition.FilterExpression = filterStep.FilterExpression;

        // Toplam ayarları
        if (groupStep is not null)
        {
            definition.ShowSubtotals = groupStep.ShowSubtotals;
            definition.ShowRowGrandTotal = groupStep.ShowGrandTotal;
        }

        return definition;
    }
}
