// EditableFieldsTests.cs: önizlemede düzenleme (EditOptions): alanlar, değerlerin uygulanması, PDF form alanları (AcroForms).
using System.Globalization;
using System.IO.Compression;
using System.Text;
using System.Text.Json;

namespace CanFx.Reporting.Documents.Tests;

public sealed class EditableFieldsTests
{
    private sealed record Job(string Name, bool Done);

    private static readonly Job[] Jobs = [new("Boya", true), new("Kapı", false)];

    private static PrintedDocument Render() =>
        new ReportDocumentEngine(new ReportEngineOptions { Culture = CultureInfo.GetCultureInfo("tr-TR") }).Render(new ReportDocument
        {
            Detail = new ReportBand
            {
                Height = 8,
                Items =
                [
                    new TextItem { Name = "Not", Text = "{[name]}", Width = 50, EditOptions = new ReportEditOptions() },
                    new CheckBoxItem { Name = "Bitti", Checked = "[done]", X = 60, Width = 5, Height = 5, EditOptions = new ReportEditOptions { GroupId = "durum" } },
                    new TextItem { Text = "sabit", X = 80, Width = 20 },
                ],
            },
        }, ReportDataSet.From(Jobs));

    [Fact]
    public void Editable_items_become_named_fields()
    {
        List<PrintedElement> elements = [.. Render().Pages[0].Elements];

        List<PrintedField> fields = [.. elements.Select(e => e.Field).OfType<PrintedField>()];
        Assert.Equal(["Not_1", "Bitti_2", "Not_3", "Bitti_4"], fields.Select(f => f.Name));
        Assert.Equal("Boya", fields[0].Value);
        Assert.True(fields[1].Checked);
        Assert.False(fields[3].Checked);
        Assert.Equal("durum", fields[1].GroupId);
        Assert.Contains(elements, e => e is PrintedPath && e.FieldPart == "Bitti_2"); // işaret alanın parçası
        Assert.DoesNotContain(elements, e => e is PrintedText { Lines: ["sabit"] } && e.Field is not null);

        string json = JsonSerializer.Serialize(Render(), new JsonSerializerOptions(JsonSerializerDefaults.Web));
        Assert.Contains("\"field\":{\"name\":\"Not_1\",\"kind\":\"Text\"", json, StringComparison.Ordinal);
    }

    [Fact]
    public void Edited_values_are_printed()
    {
        PrintedDocument edited = Render().WithFieldValues(new Dictionary<string, object?> { ["Not_1"] = "Boya\nikinci kat", ["Bitti_2"] = false, ["Bitti_4"] = true });

        List<PrintedElement> elements = [.. edited.Pages[0].Elements];
        PrintedText note = elements.OfType<PrintedText>().First(t => t.Field?.Name == "Not_1");
        Assert.Equal(["Boya", "ikinci kat"], note.Lines);
        Assert.DoesNotContain(elements, e => e.FieldPart == "Bitti_2");
        Assert.Contains(elements, e => e is PrintedPath && e.FieldPart == "Bitti_4");
        Assert.True(elements.Single(e => e.Field?.Name == "Bitti_4").Field!.Checked);
    }

    [Fact]
    public void Pdf_has_form_fields_except_in_pdfa_and_tagged()
    {
        string pdf = Encoding.Latin1.GetString(ReportDocumentExporter.ToPdf(Render()));

        Assert.Contains("/AcroForm << /Fields [", pdf, StringComparison.Ordinal);
        Assert.Contains("/NeedAppearances true", pdf, StringComparison.Ordinal);
        Assert.Equal(2, CountOf(pdf, "/FT /Tx"));

        // Aynı GroupId'li kutular tek seçenek düğmesi alanı: üst alan ve iki widget (açık durum adı alanın adı).
        Assert.Equal(1, CountOf(pdf, "/FT /Btn"));
        Assert.Contains("/T <FEFF0064007500720075006D> /Ff 49152 /V /Bitti_2", pdf, StringComparison.Ordinal); // "durum"
        Assert.Contains("/AS /Bitti_2", pdf, StringComparison.Ordinal);
        Assert.Contains("/AS /Off", pdf, StringComparison.Ordinal);
        Assert.Equal(2, CountOf(pdf, "/Subtype /Widget /Parent "));

        string tagged = Encoding.Latin1.GetString(ReportDocumentExporter.ToPdf(Render(), fonts: new ReportFontCollection().Add("Test Sans", TestFont.Build()), options: new PdfExportOptions { Tagged = false, PdfA = false, UserPassword = "x" }));
        Assert.Contains("/FT /Tx", tagged, StringComparison.Ordinal); // şifreli PDF'te de alanlar var
    }

    [Fact]
    public void Checking_a_grouped_box_clears_the_others()
    {
        PrintedDocument edited = Render().WithFieldValues(new Dictionary<string, object?> { ["Bitti_4"] = true });

        List<PrintedField> boxes = [.. edited.Pages[0].Elements.Select(e => e.Field).OfType<PrintedField>().Where(f => f.Kind == PrintedFieldKind.CheckBox)];
        Assert.False(boxes.Single(f => f.Name == "Bitti_2").Checked); // verilmedi ama grupta başkası işaretlendi
        Assert.True(boxes.Single(f => f.Name == "Bitti_4").Checked);
        Assert.DoesNotContain(edited.Pages[0].Elements, e => e.FieldPart == "Bitti_2");

        // Grupsuz kutular bağımsız onay kutusu kalır.
        PrintedDocument single = new ReportDocumentEngine(new ReportEngineOptions { Culture = CultureInfo.GetCultureInfo("tr-TR") }).Render(new ReportDocument
        {
            Detail = new ReportBand { Height = 8, Items = [new CheckBoxItem { Name = "Tek", Checked = "[done]", Width = 5, Height = 5, EditOptions = new ReportEditOptions() }] },
        }, ReportDataSet.From(Jobs));
        string pdf = Encoding.Latin1.GetString(ReportDocumentExporter.ToPdf(single));
        Assert.Equal(2, CountOf(pdf, "/FT /Btn"));
        Assert.Contains("/V /Yes /AS /Yes", pdf, StringComparison.Ordinal);
        Assert.DoesNotContain("/Ff 49152", pdf, StringComparison.Ordinal);
    }

    private static int CountOf(string text, string part) => (text.Length - text.Replace(part, string.Empty, StringComparison.Ordinal).Length) / part.Length;
}
