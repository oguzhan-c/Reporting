// BarcodeTests.cs: barkod kodlayıcıları (beklenen değerler bağımsız kodlayıcılarla ve OpenCV QR okuyucusuyla doğrulandı) ve öğe.
using System.Globalization;
using System.Security.Cryptography;
using System.Text;

namespace CanFx.Reporting.Documents.Tests;

public sealed class BarcodeTests
{
    private static string Bits(bool[] modules) => string.Concat(modules.Select(m => m ? '1' : '0'));

    private static string Rows(bool[,] matrix)
    {
        int n = matrix.GetLength(0);
        return string.Join("\n", Enumerable.Range(0, n).Select(y => string.Concat(Enumerable.Range(0, n).Select(x => matrix[y, x] ? '1' : '0'))));
    }

    private static string Hash(string text) => Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(text))).ToLowerInvariant();

    [Fact]
    public void Code128_matches_the_reference()
    {
        Assert.Equal(
            "1101001000010100011000100100001101000010110010011011100100111001101100111001011001011100111010011001100011101011",
            Bits(Barcodes.Code128("Abc-123")));
        Assert.Equal(11 * 5 + 13, Bits(Barcodes.Code128("123456")).Length); // C kümesi: başlangıç + 3 çift + sağlama + dur
        Assert.Throws<Barcodes.InvalidValueException>(() => Barcodes.Code128("ç"));
    }

    [Fact]
    public void Code39_matches_the_reference()
    {
        Assert.Equal("100010111011101011101010001011101110100010101110100010111011101", Bits(Barcodes.Code39("a1")));
        Assert.Throws<Barcodes.InvalidValueException>(() => Barcodes.Code39("A*B"));
    }

    [Fact]
    public void Ean13_adds_and_checks_the_check_digit()
    {
        (bool[] modules, string digits) = Barcodes.Ean13("590123412345");

        Assert.Equal("5901234123457", digits);
        Assert.Equal("10100010110100111011001100100110111101001110101010110011011011001000010101110010011101000100101", Bits(modules));
        Assert.Throws<Barcodes.InvalidValueException>(() => Barcodes.Ean13("5901234123458"));
        Assert.Throws<Barcodes.InvalidValueException>(() => Barcodes.Ean13("12ab"));
    }

    [Fact]
    public void QrCode_matches_the_reference()
    {
        bool[,] small = Barcodes.QrCode(Encoding.UTF8.GetBytes("CanFx Raporlama"), 1);
        Assert.Equal(25, small.GetLength(0));
        Assert.Equal("1111111001110111001111111\n1000001001010111101000001", string.Join("\n", Rows(small).Split('\n').Take(2)));
        Assert.Equal("d509e63fbc476de81d9dba613a0f31c29ab3972b54a084491fe4751797f3741c", Hash(Rows(small)));

        // Sürüm 7 (sürüm bilgisi bitleri) ve H düzeyi (eşit olmayan bloklar), UTF-8.
        bool[,] large = Barcodes.QrCode(Encoding.UTF8.GetBytes(string.Concat(Enumerable.Repeat("Fatura-2026-000123;", 8))[..150]), 0);
        Assert.Equal(45, large.GetLength(0));
        Assert.Equal("16868ec0265221e6a507b38b59b9a92a49ef3065e476c3326a47f3c761b8e6b5", Hash(Rows(large)));
        bool[,] turkish = Barcodes.QrCode(Encoding.UTF8.GetBytes("Çiğdem Öztürk"), 3);
        Assert.Equal(29, turkish.GetLength(0));
        Assert.Equal("e82eacc3bee8b047c0560f02cab27452b4da4ca2ba1b8556d8e37e4276bb01ea", Hash(Rows(turkish)));
    }

    private sealed record Product(string Sku);

    [Fact]
    public void Barcode_item_draws_bars_text_and_reports_bad_values()
    {
        var document = new ReportDocument
        {
            Detail = new ReportBand
            {
                Height = 22,
                Items =
                [
                    new BarcodeItem { Text = "{[sku]}", Symbology = BarcodeSymbology.Ean13, Width = 50, Height = 18 },
                    new BarcodeItem { Text = "https://ornek.com/{[sku]}", Symbology = BarcodeSymbology.QRCode, X = 60, Width = 20, Height = 20 },
                ],
            },
        };
        PrintedPage page = Assert.Single(new ReportDocumentEngine(new ReportEngineOptions { Culture = CultureInfo.GetCultureInfo("tr-TR") })
            .Render(document, ReportDataSet.From(new[] { new Product("590123412345"), new Product("abc") })).Pages);

        List<PrintedText> texts = page.Elements.OfType<PrintedText>().ToList();
        Assert.Contains(texts, t => t.Lines.SequenceEqual(["5901234123457"]));
        Assert.Contains(texts, t => t.Color == "#C00000"); // ikinci satır: geçersiz EAN
        Assert.True(page.Elements.OfType<PrintedRectangle>().Count() > 40);
    }

    [Fact]
    public void Validate_checks_constant_values()
    {
        var document = new ReportDocument
        {
            Detail = new ReportBand { Items = [new BarcodeItem { Text = "123", Symbology = BarcodeSymbology.Ean13 }, new BarcodeItem { Text = "{[missing]}" }] },
        };

        IReadOnlyList<string> errors = ReportDocumentJson.Validate(document, ReportDataSet.From(new[] { new Product("x") }).Fields);

        Assert.Contains(errors, e => e.StartsWith("Detail.Items[0]: EAN-13", StringComparison.Ordinal));
        Assert.Contains(errors, e => e.StartsWith("Detail.Items[1]", StringComparison.Ordinal));
    }
}
