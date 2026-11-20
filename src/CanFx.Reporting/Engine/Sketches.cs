// Engine/Sketches.cs: yaklaşık özetler için birleştirilebilir özetler: HyperLogLog (farklı sayısı), t-digest (yüzdelik).
using System.Globalization;
using System.Numerics;

namespace CanFx.Reporting;

/// <summary>
/// HyperLogLog (Flajolet vd.; küçük kümelerde doğrusal sayım): farklı değer sayısını sabit bellekle (16 KB) tahmin eder,
/// göreli hata ~%0,8 (p = 14). Birleştirilebilir: ara toplamlar alt grupların özetlerinden bulunur.
/// </summary>
internal sealed class HyperLogLog
{
    private const int Precision = 14;
    private const int Registers = 1 << Precision;
    private readonly byte[] _registers = new byte[Registers];

    public void Add(object value)
    {
        ulong hash = Hash(value);
        int index = (int)(hash >> (64 - Precision));
        ulong rest = (hash << Precision) | (1UL << (Precision - 1)); // koruma biti: en fazla 64 - p sıfır
        byte rank = (byte)(BitOperations.LeadingZeroCount(rest) + 1);
        if (rank > _registers[index])
            _registers[index] = rank;
    }

    public void Merge(HyperLogLog other)
    {
        for (int i = 0; i < Registers; i++)
        {
            if (other._registers[i] > _registers[i])
                _registers[i] = other._registers[i];
        }
    }

    public long Estimate()
    {
        double sum = 0;
        int zeros = 0;
        foreach (byte register in _registers)
        {
            sum += 1.0 / (1UL << register);
            if (register == 0)
                zeros++;
        }

        double alpha = 0.7213 / (1 + (1.079 / Registers));
        double estimate = alpha * Registers * Registers / sum;
        if (estimate <= 2.5 * Registers && zeros > 0)
            estimate = Registers * Math.Log((double)Registers / zeros); // küçük kümelerde doğrusal sayım
        return (long)Math.Round(estimate);
    }

    /// <summary>Değerin 64 bit özeti: eşit değerler (1,0 ve 1,00 dahil) aynı özeti verir.</summary>
    internal static ulong Hash(object value)
    {
        string text = value switch
        {
            decimal d => d.ToString("0.############################", CultureInfo.InvariantCulture),
            double d => d.ToString("R", CultureInfo.InvariantCulture),
            DateTime t => t.Ticks.ToString(CultureInfo.InvariantCulture),
            bool b => b ? "true" : "false",
            IFormattable f => f.ToString(null, CultureInfo.InvariantCulture),
            _ => value.ToString() ?? string.Empty,
        };

        // FNV-1a, ardından SplitMix64 karıştırması (bitler dengeli dağılsın)
        ulong hash = 14695981039346656037UL;
        foreach (char c in text)
        {
            hash ^= c;
            hash *= 1099511628211UL;
        }

        hash += 0x9E3779B97F4A7C15UL;
        hash = (hash ^ (hash >> 30)) * 0xBF58476D1CE4E5B9UL;
        hash = (hash ^ (hash >> 27)) * 0x94D049BB133111EBUL;
        return hash ^ (hash >> 31);
    }
}

/// <summary>
/// t-digest (Dunning, birleştirmeli): yüzdelikleri sınırlı bellekle (≈ sıkıştırma × birkaç merkez) tahmin eder; uçlarda
/// (yüzde 1, yüzde 99) daha doğrudur. Birleştirilebilir. Az değerde (merkezler tekil) Excel PERCENTILE.INC ile aynı sonuç.
/// </summary>
internal sealed class TDigest
{
    private const double Compression = 100;
    private const int BufferSize = 512;

    private List<(double Mean, double Weight)> _centroids = [];
    private readonly List<double> _buffer = [];
    private double _min = double.PositiveInfinity;
    private double _max = double.NegativeInfinity;

    public double Count { get; private set; }

    public void Add(double value)
    {
        if (double.IsNaN(value) || double.IsInfinity(value))
            return;
        _buffer.Add(value);
        Count++;
        _min = Math.Min(_min, value);
        _max = Math.Max(_max, value);
        if (_buffer.Count >= BufferSize)
            Flush();
    }

    public void Merge(TDigest other)
    {
        other.Flush();
        if (other._centroids.Count == 0)
            return;
        Flush();
        var all = new List<(double Mean, double Weight)>(_centroids.Count + other._centroids.Count);
        all.AddRange(_centroids);
        all.AddRange(other._centroids);
        all.Sort((a, b) => a.Mean.CompareTo(b.Mean));
        Count += other.Count;
        _min = Math.Min(_min, other._min);
        _max = Math.Max(_max, other._max);
        _centroids = Compress(all, Count);
    }

    /// <summary>Yüzdelik (0-1); değer yoksa <see langword="null"/>.</summary>
    public double? Quantile(double p)
    {
        Flush();
        if (_centroids.Count == 0)
            return null;
        if (_centroids.Count == 1)
            return _centroids[0].Mean;

        p = Math.Clamp(p, 0, 1);
        double target = (p * (Count - 1)) + 0.5; // tekil merkezlerde PERCENTILE.INC ile aynı konum
        double cumulative = 0;
        for (int i = 0; i < _centroids.Count; i++)
        {
            (double mean, double weight) = _centroids[i];
            double center = cumulative + (weight / 2);
            if (target <= center)
            {
                if (i == 0)
                    return center <= 0 ? mean : _min + ((mean - _min) * Math.Clamp(target / center, 0, 1));
                (double previousMean, double previousWeight) = _centroids[i - 1];
                double previousCenter = cumulative - (previousWeight / 2);
                double t = (target - previousCenter) / (center - previousCenter);
                return previousMean + (t * (mean - previousMean));
            }

            cumulative += weight;
        }

        (double lastMean, double lastWeight) = _centroids[^1];
        double lastCenter = Count - (lastWeight / 2);
        double rest = Count - lastCenter;
        return rest <= 0 ? lastMean : lastMean + ((_max - lastMean) * Math.Clamp((target - lastCenter) / rest, 0, 1));
    }

    private void Flush()
    {
        if (_buffer.Count == 0)
            return;
        var all = new List<(double Mean, double Weight)>(_centroids.Count + _buffer.Count);
        all.AddRange(_centroids);
        foreach (double value in _buffer)
            all.Add((value, 1));
        _buffer.Clear();
        all.Sort((a, b) => a.Mean.CompareTo(b.Mean));
        _centroids = Compress(all, Count);
    }

    /// <summary>Komşu merkezleri, yüzdeliğe göre izin verilen ağırlığı (4·n·q·(1−q)/δ) aşmadıkça birleştirir.</summary>
    private static List<(double Mean, double Weight)> Compress(List<(double Mean, double Weight)> sorted, double total)
    {
        var result = new List<(double Mean, double Weight)>();
        if (sorted.Count == 0)
            return result;

        (double Mean, double Weight) current = sorted[0];
        double soFar = 0;
        for (int i = 1; i < sorted.Count; i++)
        {
            (double Mean, double Weight) next = sorted[i];
            double proposed = current.Weight + next.Weight;
            double q = (soFar + (proposed / 2)) / total;
            double limit = 4 * total * q * (1 - q) / Compression;
            if (proposed <= limit)
            {
                current = (((current.Mean * current.Weight) + (next.Mean * next.Weight)) / proposed, proposed);
            }
            else
            {
                result.Add(current);
                soFar += current.Weight;
                current = next;
            }
        }

        result.Add(current);
        return result;
    }
}
