// Output/PdfEncryption.cs: PDF standart güvenlik işleyicisi, AES-128 (V4 / R4, AESV2): parolalar, izinler, nesne şifreleme.
using System.Globalization;
using System.Security.Cryptography;
using System.Text;

namespace CanFx.Reporting.Documents;

/// <summary>
/// PDF şifreleme (ISO 32000-1, 7.6.3; algoritma 2, 3, 5): O ve U değerleri parolalardan, belge anahtarı kullanıcı parolası,
/// O, izinler ve belge kimliğinden üretilir. Her dize ve akış nesneye özgü anahtarla AES-128-CBC (önde rastgele IV) şifrelenir.
/// </summary>
internal sealed class PdfEncryption
{
    private static readonly byte[] Padding = Convert.FromHexString("28BF4E5E4E758A4164004E56FFFA01082E2E00B6D0683E802F0CA9FE6453697A");

    private PdfEncryption(byte[] owner, byte[] user, byte[] key, int permissions)
    {
        O = owner;
        U = user;
        Key = key;
        Permissions = permissions;
    }

    public byte[] O { get; }

    public byte[] U { get; }

    /// <summary>Belge anahtarı (16 bayt).</summary>
    public byte[] Key { get; }

    /// <summary>İzin bitleri (P, işaretli 32 bit).</summary>
    public int Permissions { get; }

    /// <summary>Şifreleme sözlüğü (/Encrypt).</summary>
    public string Dictionary =>
        $"<< /Filter /Standard /V 4 /R 4 /Length 128 /CF << /StdCF << /AuthEvent /DocOpen /CFM /AESV2 /Length 16 >> >> /StmF /StdCF /StrF /StdCF /O <{Convert.ToHexString(O)}> /U <{Convert.ToHexString(U)}> /P {Permissions.ToString(CultureInfo.InvariantCulture)} /EncryptMetadata true >>";

    /// <summary>İzin bitleri: yazdırma 3 + 12, değiştirme 4 + 11, kopyalama 5 + 10, not / form 6 + 9; ayrılmış bitler 1.</summary>
    public static int PermissionsOf(PdfExportOptions options)
    {
        uint p = 0xFFFFF0C0;
        if (options.AllowPrint != false)
            p |= 4 | 2048;
        if (options.AllowModify != false)
            p |= 8 | 1024;
        if (options.AllowCopy != false)
            p |= 16 | 512;
        if (options.AllowAnnotations != false)
            p |= 32 | 256;
        return unchecked((int)p);
    }

    /// <summary>Parolalar ve belge kimliğinden şifreleyici. Sahip parolası boşsa rastgele (izinler yine korunur).</summary>
    public static PdfEncryption Create(string? userPassword, string? ownerPassword, int permissions, byte[] id)
    {
        byte[] user = Pad(userPassword);
        byte[] owner = Pad(string.IsNullOrEmpty(ownerPassword) ? Convert.ToHexString(RandomNumberGenerator.GetBytes(16)) : ownerPassword);

        // Algoritma 3: O
        byte[] hash = MD5.HashData(owner);
        for (int i = 0; i < 50; i++)
            hash = MD5.HashData(hash);
        byte[] ownerKey = hash[..16];
        byte[] o = Rc4(ownerKey, user);
        for (int i = 1; i <= 19; i++)
            o = Rc4(Xor(ownerKey, i), o);

        // Algoritma 2: belge anahtarı
        byte[] p = BitConverter.GetBytes(permissions);
        if (!BitConverter.IsLittleEndian)
            Array.Reverse(p);
        hash = MD5.HashData([.. user, .. o, .. p, .. id]);
        for (int i = 0; i < 50; i++)
            hash = MD5.HashData(hash.AsSpan(0, 16));
        byte[] key = hash[..16];

        // Algoritma 5: U (ilk 16 bayt anlamlı, kalan dolgu)
        byte[] u = Rc4(key, MD5.HashData([.. Padding, .. id]));
        for (int i = 1; i <= 19; i++)
            u = Rc4(Xor(key, i), u);
        return new PdfEncryption(o, [.. u, .. new byte[16]], key, permissions);
    }

    /// <summary>Nesnenin verisi: AES-128-CBC, önde 16 bayt IV, PKCS#7 dolgu.</summary>
    public byte[] Encrypt(int number, ReadOnlySpan<byte> data)
    {
        byte[] objectKey = MD5.HashData([.. Key, (byte)number, (byte)(number >> 8), (byte)(number >> 16), 0, 0, (byte)'s', (byte)'A', (byte)'l', (byte)'T']);
        using var aes = Aes.Create();
        aes.Key = objectKey;
        byte[] iv = RandomNumberGenerator.GetBytes(16);
        return [.. iv, .. aes.EncryptCbc(data, iv, PaddingMode.PKCS7)];
    }

    /// <summary>
    /// Nesne gövdesindeki dizeler (<c>(…)</c> ve <c>&lt;…&gt;</c>) şifrelenmiş onaltılık dizeye çevrilir; sözlük
    /// ayraçları (<c>&lt;&lt;</c>, <c>&gt;&gt;</c>) ve adlar olduğu gibi kalır.
    /// </summary>
    public string EncryptStrings(int number, string body)
    {
        var output = new StringBuilder(body.Length + 64);
        int i = 0;
        while (i < body.Length)
        {
            char c = body[i];
            if (c == '(')
            {
                (byte[] bytes, int end) = Literal(body, i);
                output.Append('<').Append(Convert.ToHexString(Encrypt(number, bytes))).Append('>');
                i = end;
            }
            else if (c == '<' && i + 1 < body.Length && body[i + 1] == '<')
            {
                output.Append("<<");
                i += 2;
            }
            else if (c == '<')
            {
                int end = body.IndexOf('>', i);
                string hex = new([.. body[(i + 1)..end].Where(char.IsAsciiHexDigit)]);
                if (hex.Length % 2 == 1)
                    hex += "0";
                output.Append('<').Append(Convert.ToHexString(Encrypt(number, Convert.FromHexString(hex)))).Append('>');
                i = end + 1;
            }
            else if (c == '>' && i + 1 < body.Length && body[i + 1] == '>')
            {
                output.Append(">>");
                i += 2;
            }
            else
            {
                output.Append(c);
                i++;
            }
        }

        return output.ToString();
    }

    /// <summary>Kaçışlı düz dize: baytlar ve kapanıştan sonraki konum.</summary>
    private static (byte[] Bytes, int End) Literal(string body, int start)
    {
        var bytes = new List<byte>();
        int depth = 0;
        int i = start;
        while (i < body.Length)
        {
            char c = body[i++];
            if (c == '\\' && i < body.Length)
            {
                char next = body[i++];
                switch (next)
                {
                    case 'n': bytes.Add((byte)'\n'); break;
                    case 'r': bytes.Add((byte)'\r'); break;
                    case 't': bytes.Add((byte)'\t'); break;
                    case 'b': bytes.Add((byte)'\b'); break;
                    case 'f': bytes.Add((byte)'\f'); break;
                    case '\n': break; // satır devamı
                    case >= '0' and <= '7':
                        int value = next - '0';
                        for (int k = 0; k < 2 && i < body.Length && body[i] is >= '0' and <= '7'; k++)
                            value = (value * 8) + (body[i++] - '0');
                        bytes.Add((byte)value);
                        break;
                    default: bytes.Add((byte)next); break;
                }

                continue;
            }

            if (c == '(')
            {
                if (depth++ > 0)
                    bytes.Add((byte)c);
                continue;
            }

            if (c == ')')
            {
                if (--depth == 0)
                    return ([.. bytes], i);
                bytes.Add((byte)c);
                continue;
            }

            bytes.Add((byte)c);
        }

        return ([.. bytes], i);
    }

    /// <summary>Parola: Latin-1, 32 bayta standart dolguyla tamamlanır.</summary>
    private static byte[] Pad(string? password)
    {
        byte[] bytes = Encoding.Latin1.GetBytes(password ?? string.Empty);
        if (bytes.Length > 32)
            bytes = bytes[..32];
        return [.. bytes, .. Padding.AsSpan(0, 32 - bytes.Length)];
    }

    private static byte[] Xor(byte[] key, int value) => key.Select(b => (byte)(b ^ value)).ToArray();

    private static byte[] Rc4(byte[] key, byte[] data)
    {
        byte[] s = new byte[256];
        for (int i = 0; i < 256; i++)
            s[i] = (byte)i;
        for (int i = 0, j = 0; i < 256; i++)
        {
            j = (j + s[i] + key[i % key.Length]) & 255;
            (s[i], s[j]) = (s[j], s[i]);
        }

        byte[] output = new byte[data.Length];
        for (int n = 0, i = 0, j = 0; n < data.Length; n++)
        {
            i = (i + 1) & 255;
            j = (j + s[i]) & 255;
            (s[i], s[j]) = (s[j], s[i]);
            output[n] = (byte)(data[n] ^ s[(s[i] + s[j]) & 255]);
        }

        return output;
    }
}
