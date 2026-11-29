// XlsExportTests.cs: Excel 97-2003 (.xls): bileşik belge, BIFF8 kayıtları (sayı, paylaşılan dize, birleşik hücre, köprü), büyük belge.
using System.Text;

namespace CanFx.Reporting.Documents.Tests;

public sealed class XlsExportTests
{
    private static PrintedDocument Document() => new(595, 842,
    [
        new PrintedPage(1,
        [
            new PrintedText(10, 10, 200, 12, ["Ürün raporu"]) { Bold = true },
            new PrintedText(10, 30, 100, 12, ["Kalem"]) { Background = "#DDEEFF", BorderWidth = 1, BorderBottom = true },
            new PrintedText(110, 30, 100, 12, ["1.234,50"]) { Align = TextAlign.Right },
            new PrintedText(10, 50, 100, 12, ["Site"]) { Link = "https://example.com/a" },
        ]),
    ])
    {
        Culture = "tr-TR",
    };

    [Fact]
    public void Workbook_is_a_compound_file_with_biff8_records()
    {
        byte[] file = ReportDocumentExporter.Export(Document(), ReportDocumentFormat.Xls);

        Assert.Equal("D0CF11E0A1B11AE1", Convert.ToHexString(file, 0, 8));
        Assert.Equal("application/vnd.ms-excel", ReportDocumentExporter.ContentType(ReportDocumentFormat.Xls));
        Assert.Equal(".xls", ReportDocumentExporter.FileExtension(ReportDocumentFormat.Xls));

        List<(int Type, byte[] Data)> records = Records(Workbook(file));
        Assert.Equal(0x0809, records[0].Type); // BOF
        Assert.Equal(2, records.Count(r => r.Type == 0x0809)); // genel bölüm + bir çalışma sayfası
        Assert.Equal(1, records.Count(r => r.Type == 0x0085)); // BOUNDSHEET

        // Sayı hücresi: kültürün biçiminden sayı.
        (int _, byte[] number) = Assert.Single(records, r => r.Type == 0x0203);
        Assert.Equal(1234.5, BitConverter.ToDouble(number, 6));

        // Paylaşılan dizeler UTF-16.
        byte[] sst = records.Single(r => r.Type == 0x00FC).Data;
        var strings = new List<string>();
        for (int at = 8, k = 0; k < BitConverter.ToInt32(sst, 4); k++)
        {
            int length = BitConverter.ToUInt16(sst, at);
            Assert.Equal(1, sst[at + 2]); // UTF-16
            strings.Add(Encoding.Unicode.GetString(sst, at + 3, length * 2));
            at += 3 + (length * 2);
        }

        Assert.Equal(["Ürün raporu", "Kalem", "Site"], strings);
        Assert.Equal(3, records.Count(r => r.Type == 0x00FD)); // LABELSST

        Assert.Contains(records, r => r.Type == 0x00E5); // birleşik başlık hücresi
        Assert.Contains(records, r => r.Type == 0x01B8 && Encoding.Unicode.GetString(r.Data).Contains("https://example.com/a", StringComparison.Ordinal));
        Assert.Contains(records, r => r.Type == 0x0092); // palet
    }

    [Fact]
    public void Long_tables_continue_on_extra_sheets_and_long_string_tables_continue()
    {
        var elements = new List<PrintedElement>();
        for (int i = 0; i < 70000; i++)
            elements.Add(new PrintedText(10, i * 3.0, 100, 2, [$"satır {i} {new string('x', 20)}"]));
        var document = new PrintedDocument(595, 842, [new PrintedPage(1, elements)]);

        List<(int Type, byte[] Data)> records = Records(Workbook(ReportDocumentExporter.Export(document, ReportDocumentFormat.Xls)));
        Assert.Equal(2, records.Count(r => r.Type == 0x0085)); // 65 536 satırdan sonra ikinci çalışma sayfası
        Assert.Contains(records, r => r.Type == 0x003C); // SST CONTINUE
        Assert.All(records, r => Assert.True(r.Data.Length <= 8224));
    }

    /// <summary>Bileşik belgeden "Workbook" akışı (FAT zinciri; DIFAT başlıktaki 109 girişle sınırlı değil).</summary>
    private static byte[] Workbook(byte[] file)
    {
        uint U32(int at) => BitConverter.ToUInt32(file, at);
        int Sector(uint index) => 512 + ((int)index * 512);
        int fatCount = (int)U32(44);
        var fatSectors = new List<uint>();
        for (int i = 0; i < Math.Min(109, fatCount); i++)
            fatSectors.Add(U32(76 + (i * 4)));
        for (uint difat = U32(68); fatSectors.Count < fatCount && difat < 0xFFFFFFFA; difat = U32(Sector(difat) + 508))
        {
            for (int k = 0; k < 127 && fatSectors.Count < fatCount; k++)
                fatSectors.Add(U32(Sector(difat) + (k * 4)));
        }

        uint Next(uint sector) => U32(Sector(fatSectors[(int)(sector / 128)]) + ((int)(sector % 128) * 4));
        int directory = Sector(U32(48));
        Assert.Equal("Workbook", Encoding.Unicode.GetString(file, directory + 128, 16));
        uint start = U32(directory + 128 + 116), size = U32(directory + 128 + 120);
        var stream = new MemoryStream();
        for (uint s = start; s < 0xFFFFFFFA && stream.Length < size; s = Next(s))
            stream.Write(file, Sector(s), 512);
        return stream.ToArray()[..(int)size];
    }

    private static List<(int Type, byte[] Data)> Records(byte[] workbook)
    {
        var records = new List<(int, byte[])>();
        int at = 0, eofs = 0;
        while (at + 4 <= workbook.Length)
        {
            int type = BitConverter.ToUInt16(workbook, at), length = BitConverter.ToUInt16(workbook, at + 2);
            if (type == 0 && length == 0)
                break; // dolgu
            records.Add((type, workbook[(at + 4)..(at + 4 + length)]));
            at += 4 + length;
            if (type == 0x000A)
                eofs++;
        }

        Assert.True(eofs >= 2);
        return records;
    }
}
