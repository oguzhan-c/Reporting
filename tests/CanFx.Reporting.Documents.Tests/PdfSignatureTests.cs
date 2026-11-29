// PdfSignatureTests.cs: PDF dijital imzası: ByteRange, ayrık CMS imzasının doğrulanması (RSA ve ECDSA), şifrelemeyle çakışma.
using System.Globalization;
using System.Security.Cryptography;
using System.Security.Cryptography.Pkcs;
using System.Security.Cryptography.X509Certificates;
using System.Text;
using System.Text.RegularExpressions;

namespace CanFx.Reporting.Documents.Tests;

public sealed class PdfSignatureTests
{
    private sealed record Row(string Name);

    private static PrintedDocument Printed() =>
        new ReportDocumentEngine(new ReportEngineOptions { Culture = CultureInfo.GetCultureInfo("tr-TR") }).Render(
            new ReportDocument { Detail = new ReportBand { Height = 6, Items = [new TextItem { Text = "{[name]}", Width = 40 }] } },
            ReportDataSet.From(new[] { new Row("Fatura 1") }));

    private static X509Certificate2 Certificate(bool ecdsa)
    {
        var subject = "CN=CanFx Test";
        CertificateRequest request = ecdsa
            ? new CertificateRequest(subject, ECDsa.Create(ECCurve.NamedCurves.nistP256), HashAlgorithmName.SHA256)
            : new CertificateRequest(subject, RSA.Create(2048), HashAlgorithmName.SHA256, RSASignaturePadding.Pkcs1);
        return request.CreateSelfSigned(DateTimeOffset.UtcNow.AddDays(-1), DateTimeOffset.UtcNow.AddDays(30));
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void Signature_covers_the_file_except_contents(bool ecdsa)
    {
        using X509Certificate2 certificate = Certificate(ecdsa);
        byte[] pdf = ReportDocumentExporter.ToPdf(Printed(), options: new PdfExportOptions { Signature = new PdfSignatureOptions(certificate) { Reason = "Onay" } });
        string text = Encoding.Latin1.GetString(pdf);

        Match range = Regex.Match(text, @"/ByteRange \[0 (\d{10}) (\d{10}) (\d{10})\]");
        Assert.True(range.Success);
        int start = int.Parse(range.Groups[1].Value, CultureInfo.InvariantCulture), end = int.Parse(range.Groups[2].Value, CultureInfo.InvariantCulture);
        int tail = int.Parse(range.Groups[3].Value, CultureInfo.InvariantCulture);
        Assert.Equal(pdf.Length, end + tail);
        Assert.Equal('<', (char)pdf[start]);
        Assert.Equal('>', (char)pdf[end - 1]);
        Assert.Contains("/SubFilter /adbe.pkcs7.detached", text, StringComparison.Ordinal);
        Assert.Contains("/AcroForm << /Fields [", text, StringComparison.Ordinal);

        byte[] signed = [.. pdf.AsSpan(0, start), .. pdf.AsSpan(end)];
        byte[] cms = Trim(Convert.FromHexString(text.Substring(start + 1, end - start - 2)));
        var verifier = new SignedCms(new ContentInfo(signed), detached: true);
        verifier.Decode(cms);
        verifier.CheckSignature(verifySignatureOnly: true);
        Assert.Equal(certificate.Thumbprint, verifier.SignerInfos[0].Certificate!.Thumbprint);
    }

    [Fact]
    public void Signature_and_password_cannot_be_combined()
    {
        using X509Certificate2 certificate = Certificate(ecdsa: false);

        Assert.Throws<ReportDefinitionException>(() =>
            ReportDocumentExporter.ToPdf(Printed(), options: new PdfExportOptions { UserPassword = "1", Signature = new PdfSignatureOptions(certificate) }));
    }

    /// <summary>Yer tutucunun sondaki sıfırları atılır: DER uzunluğu ilk baytlardan okunur.</summary>
    private static byte[] Trim(byte[] padded)
    {
        int length = padded[1] < 0x80 ? padded[1] + 2 : (padded[1] & 0x7F) switch
        {
            1 => padded[2] + 3,
            2 => ((padded[2] << 8) | padded[3]) + 4,
            _ => ((padded[2] << 16) | (padded[3] << 8) | padded[4]) + 5,
        };
        return padded[..length];
    }
}
