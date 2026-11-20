// ReportTextTests.cs: Yerelleştirme: mesajlar arayüz dilinde, etiketler raporun dilinde, gömülü İngilizce katalog.
using System.Globalization;
using System.Text.RegularExpressions;
using CanFx.Reporting.Export;

namespace CanFx.Reporting.Tests;

public sealed partial class ReportTextTests
{
    private static readonly CultureInfo English = CultureInfo.GetCultureInfo("en-US");

    /// <summary>Testin sonunda arayüz dilini geri alır.</summary>
    private sealed class UiCulture : IDisposable
    {
        private readonly CultureInfo _previous = CultureInfo.CurrentUICulture;

        public UiCulture(string name) => CultureInfo.CurrentUICulture = CultureInfo.GetCultureInfo(name);

        public void Dispose() => CultureInfo.CurrentUICulture = _previous;
    }

    private static string ParseError(string expression) =>
        Assert.Throws<ReportDefinitionException>(() => ReportExpression.Parse(expression, name => name == "amount" ? 0 : -1)).Message;

    [Fact]
    public void Messages_follow_the_ui_culture()
    {
        Assert.Contains("'nope' alanı yok", ParseError("[nope] + 1"), StringComparison.Ordinal);

        using (new UiCulture("en-US"))
            Assert.Contains("field 'nope' not found", ParseError("[nope] + 1"), StringComparison.Ordinal);

        using (new UiCulture("en-GB")) // en-GB → en
            Assert.StartsWith("Invalid expression (", ParseError("[nope]"), StringComparison.Ordinal);

        using (new UiCulture("ja-JP")) // çevirisi olmayan dil: kaynak metin
            Assert.Contains("'nope' alanı yok", ParseError("[nope]"), StringComparison.Ordinal);
    }

    [Fact]
    public void Validation_errors_are_translated_with_numbers_in_ui_culture()
    {
        var definition = new ReportDefinition { DataSource = "sales", Rows = { new ReportDimension("missing") } };
        using (new UiCulture("en-US"))
        {
            IReadOnlyList<string> errors = definition.Validate([new ReportField("amount", ReportDataType.Number)]);
            Assert.Contains("Grouping: field 'missing' not found.", errors);
        }

        Assert.Equal("1,500 / 2.000", ReportText.Format(English, "{0:N0}", 1500) + " / " + ReportText.Format(CultureInfo.GetCultureInfo("tr-TR"), "{0:N0}", 2000));
    }

    [Fact]
    public void Labels_follow_the_report_culture_not_the_ui_culture()
    {
        ReportDefinition definition = SalesData.WithLineTotal(d =>
        {
            d.Rows.Add(new ReportDimension("category"));
            d.Columns.Add(new ReportDimension("orderDate") { DateGrouping = DateGrouping.Quarter });
        });

        ReportResult english = new ReportEngine(new ReportEngineOptions { Culture = English }).Run(definition, SalesData.DataSet);
        Assert.Equal("Grand total", english.RowLabels()[^1]);
        Assert.Equal(["Q1", "Q2", "Q3", "Grand total"], english.ColumnLabels());

        using (new UiCulture("en-US")) // arayüz İngilizce, rapor Türkçe
        {
            ReportResult turkish = SalesData.Run(definition);
            Assert.Equal("Genel toplam", turkish.RowLabels()[^1]);
            Assert.Equal(["Ç1", "Ç2", "Ç3", "Genel toplam"], turkish.ColumnLabels());
        }

        // Verilen etiket her dilde geçerli; null verilirse yine dilin karşılığı.
        var options = new ReportEngineOptions { Culture = English, GrandTotalLabel = "All" };
        Assert.Equal("All", options.GrandTotalLabel);
        options.GrandTotalLabel = null;
        Assert.Equal("Grand total", options.GrandTotalLabel);
        Assert.Equal("(Blank)", options.NullLabel);
        Assert.Equal("Yes", options.TrueLabel);
    }

    [Fact]
    public void Export_labels_follow_the_export_culture()
    {
        var english = new ReportExportOptions { Culture = English };
        Assert.Equal("Total", english.TotalLabel);
        Assert.Equal("Page {0} of {1}", english.PageLabel);

        var turkish = new ReportExportOptions { Culture = CultureInfo.GetCultureInfo("tr-TR") };
        Assert.Equal("Toplam", turkish.TotalLabel);
        Assert.Equal("Sayfa {0} / {1}", turkish.PageLabel);
    }

    [Fact]
    public void Function_help_is_in_the_ui_culture()
    {
        using (new UiCulture("en-US"))
        {
            ReportFunctionInfo round = ReportExpression.BuiltInFunctions.Single(f => f.Name == "Round");
            Assert.Equal("Round(number[, digits])", round.Signature);
        }

        Assert.Equal("Round(sayı[, basamak])", ReportExpression.BuiltInFunctions.Single(f => f.Name == "Round").Signature);
    }

    [Fact]
    public void Applications_can_add_and_override_languages()
    {
        ReportText.AddLanguage("de", new Dictionary<string, string> { ["'{0}' alanı yok"] = "Feld '{0}' fehlt" });
        using (new UiCulture("de-DE"))
            Assert.Contains("Feld 'nope' fehlt", ParseError("[nope]"), StringComparison.Ordinal);

        using var json = new MemoryStream("{ \"Toplam\": \"Summe\" }"u8.ToArray());
        ReportText.AddLanguage("de", json);
        Assert.Equal("Summe", ReportText.Get("Toplam", CultureInfo.GetCultureInfo("de-DE")));
        Assert.Equal("Feld '{0}' fehlt", ReportText.Get("'{0}' alanı yok", CultureInfo.GetCultureInfo("de"))); // önceki korunur
        Assert.Contains("de", ReportText.Cultures);
    }

    [Fact]
    public void Broken_translation_falls_back_to_source_text()
    {
        ReportText.AddLanguage("fr", new Dictionary<string, string> { ["'{0}' veri kaynağı yok."] = "Source '{1}' introuvable." });
        Assert.Equal("'x' veri kaynağı yok.", ReportText.Format(CultureInfo.GetCultureInfo("fr-FR"), "'{0}' veri kaynağı yok.", "x"));
    }

    [Fact]
    public void English_catalog_is_embedded_and_keeps_placeholders()
    {
        IReadOnlyDictionary<string, string> english = ReportText.Catalog("en");
        Assert.True(english.Count > 200, $"en.json gömülü değil ya da eksik ({english.Count} metin).");
        foreach ((string source, string text) in english)
        {
            Assert.False(string.IsNullOrWhiteSpace(text), source);
            Assert.Equal(Placeholders(source), Placeholders(text));
            _ = string.Format(CultureInfo.InvariantCulture, text, new object?[10]); // biçim dizesi geçerli
        }
    }

    private static string[] Placeholders(string format) =>
        Placeholder().Matches(format).Select(m => m.Groups[1].Value).Distinct().Order(StringComparer.Ordinal).ToArray();

    [GeneratedRegex(@"(?<!\{)\{(\d+)")]
    private static partial Regex Placeholder();
}
