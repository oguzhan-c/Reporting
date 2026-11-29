// XlsxOptionsTests.cs: Excel seçenekleri: sayfa başına çalışma sayfası, köprüler, ızgara çizgileri.
using System.Globalization;
using System.IO.Compression;

namespace CanFx.Reporting.Documents.Tests;

public sealed class XlsxOptionsTests
{
    private sealed record Row(string Name);

    private static readonly Row[] Rows = [new("a1"), new("a2"), new("a3")];

    private static ReportDocument Document() => new()
    {
        Title = "Liste",
        Detail = new ReportBand
        {
            Height = 200,
            Items =
            [
                new TextItem { Text = "{[name]}", Width = 30, Url = "https://ornek.com/m?ad={[name]}" },
                new TextItem { Text = "git", X = 30, Width = 20, Url = "#m1" },
            ],
        },
    };

    private static ZipArchive Xlsx(XlsxExportOptions? options)
    {
        PrintedDocument printed = new ReportDocumentEngine(new ReportEngineOptions { Culture = CultureInfo.GetCultureInfo("tr-TR") })
            .Render(Document(), ReportDataSet.From(Rows));
        return new ZipArchive(new MemoryStream(ReportDocumentSpreadsheet.ToXlsx(printed, options: options)));
    }

    private static string Read(ZipArchive zip, string name) => new StreamReader(zip.GetEntry(name)!.Open()).ReadToEnd();

    [Fact]
    public void Sheet_per_page_writes_one_sheet_for_each_page()
    {
        using ZipArchive zip = Xlsx(new XlsxExportOptions { SheetPerPage = true });

        string workbook = Read(zip, "xl/workbook.xml");
        Assert.Contains("name=\"Liste 1\"", workbook, StringComparison.Ordinal);
        Assert.Contains("name=\"Liste 3\"", workbook, StringComparison.Ordinal);
        Assert.NotNull(zip.GetEntry("xl/worksheets/sheet3.xml"));
        Assert.Contains(">a3<", Read(zip, "xl/worksheets/sheet3.xml"), StringComparison.Ordinal);
        Assert.DoesNotContain(">a1<", Read(zip, "xl/worksheets/sheet3.xml"), StringComparison.Ordinal);
        Assert.Contains("sheet3.xml", Read(zip, "[Content_Types].xml"), StringComparison.Ordinal);
    }

    [Fact]
    public void External_links_become_hyperlinks_and_internal_ones_do_not()
    {
        using ZipArchive zip = Xlsx(null);

        string sheet = Read(zip, "xl/worksheets/sheet1.xml");
        string rels = Read(zip, "xl/worksheets/_rels/sheet1.xml.rels");
        Assert.Equal(3, sheet.Split("<hyperlink ").Length - 1);
        Assert.Contains("https://ornek.com/m?ad=a2", rels, StringComparison.Ordinal);
        Assert.DoesNotContain("#m1", rels, StringComparison.Ordinal);
    }

    [Fact]
    public void Hyperlinks_and_grid_lines_can_be_turned_off()
    {
        using ZipArchive zip = Xlsx(new XlsxExportOptions { ExportHyperlinks = false, ShowGridLines = false });

        string sheet = Read(zip, "xl/worksheets/sheet1.xml");
        Assert.Null(zip.GetEntry("xl/worksheets/_rels/sheet1.xml.rels"));
        Assert.DoesNotContain("<hyperlink", sheet, StringComparison.Ordinal);
        Assert.Contains("showGridLines=\"0\"", sheet, StringComparison.Ordinal);
    }

    [Fact]
    public void Merge_keeps_unset_values()
    {
        var merged = new ReportExportOptions { Xlsx = new XlsxExportOptions { SheetPerPage = true } }
            .Merge(new ReportExportOptions { Xlsx = new XlsxExportOptions { ShowGridLines = false } });

        Assert.True(merged.Xlsx!.SheetPerPage);
        Assert.False(merged.Xlsx.ShowGridLines);
    }
}
