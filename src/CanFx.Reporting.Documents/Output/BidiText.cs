// Output/BidiText.cs: sağdan sola yazılar için basit görsel sıralama (PDF): yön koşuları, sağdan sola koşular ters.
using System.Text;

namespace CanFx.Reporting.Documents;

/// <summary>
/// Unicode çift yönlü algoritmasının sadeleştirilmiş hâli: satırın yönü ilk güçlü karakterden; nötrler (boşluk, noktalama)
/// iki yanı aynı yöndeyse o yöne, değilse satırın yönüne katılır; rakamlar soldan sağa. Sağdan sola satırda koşuların sırası
/// ters çevrilir, sağdan sola koşuların karakterleri ters dizilir (ayna parantezler değişir). Arapça harf birleştirme
/// (bitişik biçimler) yapılmaz; harfler ayrık biçimle basılır.
/// </summary>
internal static class BidiText
{
    /// <summary>Satırda sağdan sola karakter varsa görsel sıraya çevrilmiş metin; yoksa aynısı.</summary>
    public static string Visual(string line)
    {
        if (string.IsNullOrEmpty(line) || !line.Any(IsRtl))
            return line;

        char[] chars = line.ToCharArray();
        var direction = new int[chars.Length]; // 1 sağdan sola, -1 soldan sağa, 0 nötr
        for (int i = 0; i < chars.Length; i++)
            direction[i] = IsRtl(chars[i]) ? 1 : char.IsLetterOrDigit(chars[i]) ? -1 : 0;

        int first = Array.Find(direction, d => d != 0);
        int baseDirection = first == 0 ? 1 : first;

        // Nötrler: iki yanındaki güçlü yön aynıysa o, değilse satırın yönü.
        for (int i = 0; i < chars.Length; i++)
        {
            if (direction[i] != 0)
                continue;
            int end = i;
            while (end < chars.Length && direction[end] == 0)
                end++;
            int before = i > 0 ? direction[i - 1] : baseDirection;
            int after = end < chars.Length ? direction[end] : baseDirection;
            int resolved = before == after ? before : baseDirection;
            for (int k = i; k < end; k++)
                direction[k] = resolved;
            i = end - 1;
        }

        var runs = new List<string>();
        for (int i = 0; i < chars.Length;)
        {
            int end = i;
            while (end < chars.Length && direction[end] == direction[i])
                end++;
            var run = new StringBuilder(end - i);
            if (direction[i] == 1)
            {
                for (int k = end - 1; k >= i; k--)
                    run.Append(Mirror(chars[k]));
            }
            else
            {
                run.Append(chars, i, end - i);
            }

            runs.Add(run.ToString());
            i = end;
        }

        if (baseDirection == 1)
            runs.Reverse();
        return string.Concat(runs);
    }

    /// <summary>İbranice, Arapça, Süryanice, Thaana, N'Ko ve sunum biçimleri.</summary>
    internal static bool IsRtl(char c) =>
        c is >= '֐' and <= 'ࣿ' or >= 'יִ' and <= '﷿' or >= 'ﹰ' and <= '﻿';

    private static char Mirror(char c) => c switch
    {
        '(' => ')',
        ')' => '(',
        '[' => ']',
        ']' => '[',
        '{' => '}',
        '}' => '{',
        '<' => '>',
        '>' => '<',
        '«' => '»',
        '»' => '«',
        _ => c,
    };
}
