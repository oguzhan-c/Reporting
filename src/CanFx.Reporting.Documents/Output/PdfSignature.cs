// Output/PdfSignature.cs: PDF dijital imzası: CMS (PKCS #7) ayrık imza, dış paket olmadan (System.Formats.Asn1).
using System.Formats.Asn1;
using System.Security.Cryptography;
using System.Security.Cryptography.X509Certificates;

namespace CanFx.Reporting.Documents;

/// <summary>
/// PDF imzası (DevExpress'teki PdfSignatureOptions): özel anahtarlı sertifika (RSA ya da ECDSA) ve görünen bilgiler. Rapor
/// JSON'una yazılmaz; koddan (<see cref="IReportPdfSigner"/> ya da <see cref="PdfExportOptions.Signature"/>) verilir.
/// İmza görünmez alan olarak ilk sayfaya eklenir (adbe.pkcs7.detached, SHA-256); şifrelemeyle birlikte kullanılamaz.
/// </summary>
public sealed record PdfSignatureOptions(X509Certificate2 Certificate)
{
    /// <summary>Zincirin ara sertifikaları (doğrulayıcı kök sertifikaya ulaşabilsin).</summary>
    public IReadOnlyList<X509Certificate2> Chain { get; init; } = [];

    /// <summary>İmzalayan (boşsa sertifikanın adı).</summary>
    public string? Name { get; init; }

    public string? Reason { get; init; }

    public string? Location { get; init; }

    public string? ContactInfo { get; init; }
}

/// <summary>Dışa aktarılan PDF'in imzası (uç nokta kayıtlıysa kullanır); imzalanmayacaksa <see langword="null"/>.</summary>
public interface IReportPdfSigner
{
    ValueTask<PdfSignatureOptions?> SignatureAsync(PrintedDocument document, CancellationToken cancellationToken);
}

/// <summary>CMS SignedData (RFC 5652): imzalı öznitelikler (içerik türü, imza zamanı, özet), sertifikalar, imza.</summary>
internal static class PdfSigner
{
    /// <summary>/Contents için ayrılan yer (bayt); onaltılık yazıldığı için iki katı karakter.</summary>
    public const int Reserved = 16_384;

    private const string Data = "1.2.840.113549.1.7.1";
    private const string SignedData = "1.2.840.113549.1.7.2";
    private const string Sha256 = "2.16.840.1.101.3.4.2.1";
    private const string ContentType = "1.2.840.113549.1.9.3";
    private const string MessageDigest = "1.2.840.113549.1.9.4";
    private const string SigningTime = "1.2.840.113549.1.9.5";
    private const string Rsa = "1.2.840.113549.1.1.1";
    private const string EcdsaSha256 = "1.2.840.10045.4.3.2";

    /// <summary>İmzalanan baytların ayrık CMS imzası (DER).</summary>
    /// <exception cref="ReportDefinitionException">Sertifikanın özel anahtarı yok ya da desteklenmiyor.</exception>
    public static byte[] Sign(byte[] content, PdfSignatureOptions options, DateTimeOffset time)
    {
        X509Certificate2 certificate = options.Certificate;
        byte[] digest = SHA256.HashData(content);

        // İmzalı öznitelikler DER SET OF olarak (sıralı) kodlanır; imza bu kodlamanın üstünde, gömülürken etiket [0] olur.
        var attributes = new AsnWriter(AsnEncodingRules.DER);
        attributes.PushSetOf();
        Attribute(attributes, ContentType, w => w.WriteObjectIdentifier(Data));
        Attribute(attributes, SigningTime, w => w.WriteUtcTime(time.ToUniversalTime()));
        Attribute(attributes, MessageDigest, w => w.WriteOctetString(digest));
        attributes.PopSetOf();
        byte[] signedAttributes = attributes.Encode();

        byte[] signature;
        string algorithm;
        if (certificate.GetRSAPrivateKey() is { } rsa)
        {
            using (rsa)
                signature = rsa.SignData(signedAttributes, HashAlgorithmName.SHA256, RSASignaturePadding.Pkcs1);
            algorithm = Rsa;
        }
        else if (certificate.GetECDsaPrivateKey() is { } ecdsa)
        {
            using (ecdsa)
                signature = ecdsa.SignData(signedAttributes, HashAlgorithmName.SHA256, DSASignatureFormat.Rfc3279DerSequence);
            algorithm = EcdsaSha256;
        }
        else
        {
            throw new ReportDefinitionException(ReportText.Get("PDF imzası için sertifikanın özel anahtarı (RSA ya da ECDSA) gerekli."));
        }

        var writer = new AsnWriter(AsnEncodingRules.DER);
        writer.PushSequence(); // ContentInfo
        writer.WriteObjectIdentifier(SignedData);
        writer.PushSequence(new Asn1Tag(TagClass.ContextSpecific, 0, isConstructed: true));
        writer.PushSequence(); // SignedData
        writer.WriteInteger(1);
        writer.PushSetOf();
        DigestAlgorithm(writer);
        writer.PopSetOf();
        writer.PushSequence(); // EncapsulatedContentInfo (ayrık: içerik yok)
        writer.WriteObjectIdentifier(Data);
        writer.PopSequence();
        writer.PushSetOf(new Asn1Tag(TagClass.ContextSpecific, 0, isConstructed: true)); // certificates [0] IMPLICIT
        writer.WriteEncodedValue(certificate.RawData);
        foreach (X509Certificate2 extra in options.Chain)
            writer.WriteEncodedValue(extra.RawData);
        writer.PopSetOf(new Asn1Tag(TagClass.ContextSpecific, 0, isConstructed: true));
        writer.PushSetOf(); // signerInfos
        writer.PushSequence(); // SignerInfo
        writer.WriteInteger(1);
        writer.PushSequence(); // IssuerAndSerialNumber
        writer.WriteEncodedValue(certificate.IssuerName.RawData);
        writer.WriteInteger(certificate.SerialNumberBytes.Span);
        writer.PopSequence();
        DigestAlgorithm(writer);
        byte[] implicitAttributes = (byte[])signedAttributes.Clone();
        implicitAttributes[0] = 0xA0; // SET (0x31) → [0] IMPLICIT, yapılandırılmış
        writer.WriteEncodedValue(implicitAttributes);
        writer.PushSequence(); // signatureAlgorithm
        writer.WriteObjectIdentifier(algorithm);
        if (algorithm == Rsa)
            writer.WriteNull();
        writer.PopSequence();
        writer.WriteOctetString(signature);
        writer.PopSequence();
        writer.PopSetOf();
        writer.PopSequence();
        writer.PopSequence(new Asn1Tag(TagClass.ContextSpecific, 0, isConstructed: true));
        writer.PopSequence();
        byte[] cms = writer.Encode();
        if (cms.Length > Reserved)
            throw new ReportDefinitionException(ReportText.Get("PDF imzası ayrılan yere sığmadı (sertifika zinciri çok uzun)."));
        return cms;
    }

    private static void Attribute(AsnWriter writer, string type, Action<AsnWriter> value)
    {
        writer.PushSequence();
        writer.WriteObjectIdentifier(type);
        writer.PushSetOf();
        value(writer);
        writer.PopSetOf();
        writer.PopSequence();
    }

    private static void DigestAlgorithm(AsnWriter writer)
    {
        writer.PushSequence();
        writer.WriteObjectIdentifier(Sha256);
        writer.WriteNull();
        writer.PopSequence();
    }
}
