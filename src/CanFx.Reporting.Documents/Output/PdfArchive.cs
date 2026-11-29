// Output/PdfArchive.cs: PDF/A-2b parçaları: sRGB ICC profili (v2, kodla üretilir) ve XMP üst verisi.
using System.Globalization;
using System.Net;
using System.Text;

namespace CanFx.Reporting.Documents;

/// <summary>PDF/A-2b (ISO 19005-2, B düzeyi): çıktı amacı için sRGB profili ve bilgi sözlüğüyle aynı XMP.</summary>
internal static class PdfArchive
{
    /// <summary>
    /// Küçük sRGB ICC profili (sürüm 2.1, monitör sınıfı, RGB → XYZ): D50 beyaz nokta, Bradford uyarlanmış sRGB
    /// ana renkleri ve 2,2 gama eğrileri. Dış dosya ya da lisanslı profil gerekmez.
    /// </summary>
    public static byte[] SrgbProfile()
    {
        var tags = new List<(string Signature, byte[] Data)>
        {
            ("desc", Description("sRGB IEC61966-2.1 (CanFx)")),
            ("cprt", Text("No copyright, use freely")),
            ("wtpt", Xyz(0.9642, 1.0, 0.8249)),
            ("rXYZ", Xyz(0.4361, 0.2225, 0.0139)),
            ("gXYZ", Xyz(0.3851, 0.7169, 0.0971)),
            ("bXYZ", Xyz(0.1431, 0.0606, 0.7141)),
            ("rTRC", Curve(2.2)),
            ("gTRC", Curve(2.2)),
            ("bTRC", Curve(2.2)),
        };

        int tableSize = 4 + (tags.Count * 12);
        int offset = 128 + tableSize;
        var body = new MemoryStream();
        var entries = new List<(string, int, int)>();
        foreach ((string signature, byte[] data) in tags)
        {
            entries.Add((signature, offset + (int)body.Length, data.Length));
            body.Write(data);
            while (body.Length % 4 != 0)
                body.WriteByte(0);
        }

        int size = offset + (int)body.Length;
        var profile = new MemoryStream();
        // Başlık (128 bayt)
        Int(profile, size);
        Ascii(profile, "\0\0\0\0"); // CMM
        Int(profile, 0x02100000); // sürüm 2.1
        Ascii(profile, "mntr");
        Ascii(profile, "RGB ");
        Ascii(profile, "XYZ ");
        foreach (int part in new[] { 2026, 1, 1, 0, 0, 0 })
            Short(profile, part);
        Ascii(profile, "acsp");
        profile.Write(new byte[4 + 4 + 4 + 4 + 8]); // platform, bayraklar, üretici, model, öznitelikler
        Int(profile, 0); // amaç: algısal
        Fixed(profile, 0.9642);
        Fixed(profile, 1.0);
        Fixed(profile, 0.8249);
        profile.Write(new byte[4 + 16 + 28]); // oluşturan, kimlik, ayrılmış
        // Etiket tablosu
        Int(profile, tags.Count);
        foreach ((string signature, int at, int length) in entries)
        {
            Ascii(profile, signature);
            Int(profile, at);
            Int(profile, length);
        }

        profile.Write(body.ToArray());
        return profile.ToArray();
    }

    /// <summary>XMP üst verisi: PDF/A kimliği ve bilgi sözlüğündeki alanların aynısı.</summary>
    public static string Metadata(string title, PdfExportOptions options, DateTimeOffset created, string producer)
    {
        static string X(string value) => WebUtility.HtmlEncode(value);
        string date = created.UtcDateTime.ToString("yyyy-MM-dd'T'HH:mm:ss'Z'", CultureInfo.InvariantCulture);
        var xmp = new StringBuilder()
            .Append("<?xpacket begin=\"﻿\" id=\"W5M0MpCehiHzreSzNTczkc9d\"?>\n")
            .Append("<x:xmpmeta xmlns:x=\"adobe:ns:meta/\"><rdf:RDF xmlns:rdf=\"http://www.w3.org/1999/02/22-rdf-syntax-ns#\">")
            .Append("<rdf:Description rdf:about=\"\" xmlns:pdfaid=\"http://www.aiim.org/pdfa/ns/id/\" xmlns:pdfuaid=\"http://www.aiim.org/pdfua/ns/id/\" xmlns:dc=\"http://purl.org/dc/elements/1.1/\" ")
            .Append("xmlns:xmp=\"http://ns.adobe.com/xap/1.0/\" xmlns:pdf=\"http://ns.adobe.com/pdf/1.3/\">");
        if (options.PdfA == true)
            xmp.Append("<pdfaid:part>2</pdfaid:part><pdfaid:conformance>B</pdfaid:conformance>");
        if (options.Tagged == true)
            xmp.Append("<pdfuaid:part>1</pdfuaid:part>");
        xmp
            .Append("<dc:format>application/pdf</dc:format>")
            .Append("<dc:title><rdf:Alt><rdf:li xml:lang=\"x-default\">").Append(X(title)).Append("</rdf:li></rdf:Alt></dc:title>");
        if (!string.IsNullOrWhiteSpace(options.Author))
            xmp.Append("<dc:creator><rdf:Seq><rdf:li>").Append(X(options.Author)).Append("</rdf:li></rdf:Seq></dc:creator>");
        if (!string.IsNullOrWhiteSpace(options.Subject))
            xmp.Append("<dc:description><rdf:Alt><rdf:li xml:lang=\"x-default\">").Append(X(options.Subject)).Append("</rdf:li></rdf:Alt></dc:description>");
        if (!string.IsNullOrWhiteSpace(options.Keywords))
            xmp.Append("<pdf:Keywords>").Append(X(options.Keywords)).Append("</pdf:Keywords>");
        if (!string.IsNullOrWhiteSpace(options.Creator))
            xmp.Append("<xmp:CreatorTool>").Append(X(options.Creator)).Append("</xmp:CreatorTool>");
        return xmp.Append("<pdf:Producer>").Append(X(producer)).Append("</pdf:Producer>")
            .Append("<xmp:CreateDate>").Append(date).Append("</xmp:CreateDate>")
            .Append("</rdf:Description></rdf:RDF></x:xmpmeta>\n<?xpacket end=\"w\"?>")
            .ToString();
    }

    private static byte[] Description(string text)
    {
        var stream = new MemoryStream();
        Ascii(stream, "desc");
        Int(stream, 0);
        Int(stream, text.Length + 1);
        Ascii(stream, text + "\0");
        Int(stream, 0); // Unicode dil kodu
        Int(stream, 0); // Unicode uzunluk
        Short(stream, 0); // ScriptCode kodu
        stream.WriteByte(0); // ScriptCode uzunluk
        stream.Write(new byte[67]);
        return stream.ToArray();
    }

    private static byte[] Text(string text)
    {
        var stream = new MemoryStream();
        Ascii(stream, "text");
        Int(stream, 0);
        Ascii(stream, text + "\0");
        return stream.ToArray();
    }

    private static byte[] Xyz(double x, double y, double z)
    {
        var stream = new MemoryStream();
        Ascii(stream, "XYZ ");
        Int(stream, 0);
        Fixed(stream, x);
        Fixed(stream, y);
        Fixed(stream, z);
        return stream.ToArray();
    }

    private static byte[] Curve(double gamma)
    {
        var stream = new MemoryStream();
        Ascii(stream, "curv");
        Int(stream, 0);
        Int(stream, 1);
        Short(stream, (int)Math.Round(gamma * 256)); // u8Fixed8
        return stream.ToArray();
    }

    private static void Ascii(Stream stream, string text) => stream.Write(Encoding.ASCII.GetBytes(text));

    private static void Int(Stream stream, int value)
    {
        stream.WriteByte((byte)(value >> 24));
        stream.WriteByte((byte)(value >> 16));
        stream.WriteByte((byte)(value >> 8));
        stream.WriteByte((byte)value);
    }

    private static void Short(Stream stream, int value)
    {
        stream.WriteByte((byte)(value >> 8));
        stream.WriteByte((byte)value);
    }

    /// <summary>s15Fixed16Number.</summary>
    private static void Fixed(Stream stream, double value) => Int(stream, (int)Math.Round(value * 65536));
}
