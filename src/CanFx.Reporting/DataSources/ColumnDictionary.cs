// DataSources/ColumnDictionary.cs: bellek modunda sütun başına sözlük kodlama: aynı değerler tek nesne paylaşır.
namespace CanFx.Reporting;

/// <summary>
/// Bellek modunda okunan satırların değerleri sütun başına sözlükten paylaşılır (sözlük kodlama): veritabanı her satır
/// için yeni metin / kutulanmış tarih üretir; kategori, ülke, müşteri gibi tekrar eden değerler tek nesnede tutulur.
/// Milyon satırlık okumada bellek birkaç kat azalır, gruplama (eşitlik denetimi) hızlanır. Farklı değeri çok olan sütunda
/// (sınır aşılınca) paylaşım bırakılır.
/// </summary>
internal sealed class ColumnDictionary
{
    private readonly Dictionary<object, object>?[] _columns;
    private readonly int _maxDistinct;

    public ColumnDictionary(int columns, int maxDistinct = 65_536)
    {
        _columns = new Dictionary<object, object>?[columns];
        for (int i = 0; i < columns; i++)
            _columns[i] = new Dictionary<object, object>();
        _maxDistinct = maxDistinct;
    }

    /// <summary>Satırın değerlerini paylaşılan nesnelerle değiştirir (dizi yerinde değişir).</summary>
    public object?[] Encode(object?[] row)
    {
        for (int i = 0; i < row.Length && i < _columns.Length; i++)
        {
            // Ondalık sayılar paylaşılmaz: 1,0 ve 1,00 eşittir ama farklı yazılır.
            if (row[i] is not (string or DateTime or DateTimeOffset or Guid or int or long or Enum) || _columns[i] is not { } values)
                continue;
            object value = row[i]!;
            if (values.TryGetValue(value, out object? shared))
                row[i] = shared;
            else if (values.Count < _maxDistinct)
                values[value] = value;
            else
                _columns[i] = null; // çok farklı değer: paylaşım yararsız
        }

        return row;
    }
}
