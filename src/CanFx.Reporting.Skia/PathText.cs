// PathText.cs: PDF / glif yollarını SKPathBuilder ile kurar (SkiaSharp 4: SKPath değişmez, değiştiren yöntemleri eskidi).
using SkiaSharp;

namespace CanFx.Reporting.Skia;

/// <summary>
/// <see cref="SKPathBuilder"/> sarmalayıcısı: boşluğu izler, çizim için anlık görüntüyü (<see cref="SKPathBuilder.Snapshot"/>)
/// dolgu kuralıyla önbellekte tutar (yeni komut bırakır), kalıcı yolu <see cref="SKPathBuilder.Detach"/> ile devreder.
/// Kapatmadan sonraki çizgi alt yolun başından sürer (PDF'teki gibi).
/// </summary>
internal sealed class PathText : IDisposable
{
    private readonly SKPathBuilder _builder = new();
    private SKPath? _snapshot;

    public bool IsEmpty { get; private set; } = true;

    public void MoveTo(SKPoint point) => Change().MoveTo(point);

    public void MoveTo(float x, float y) => Change().MoveTo(x, y);

    public void LineTo(SKPoint point) => Change().LineTo(point);

    public void LineTo(float x, float y) => Change().LineTo(x, y);

    public void QuadTo(SKPoint control, SKPoint end) => Change().QuadTo(control, end);

    public void CubicTo(float x1, float y1, float x2, float y2, float x3, float y3) => Change().CubicTo(x1, y1, x2, y2, x3, y3);

    public void Close()
    {
        if (!IsEmpty)
            Change().Close();
    }

    /// <summary>Çizim için yol (bu nesneye ait, bırakmayın); boşsa <see langword="null"/>.</summary>
    public SKPath? Build(SKPathFillType rule = SKPathFillType.Winding)
    {
        if (IsEmpty)
            return null;
        if (_snapshot is null || _snapshot.FillType != rule)
        {
            Release();
            _builder.FillType = rule;
            _snapshot = _builder.Snapshot();
        }

        return _snapshot.IsEmpty ? null : _snapshot;
    }

    /// <summary>Yolu çağırana devreder ve kurucuyu boşaltır; boşsa <see langword="null"/>.</summary>
    public SKPath? Detach()
    {
        if (IsEmpty)
            return null;
        Release();
        SKPath path = _builder.Detach();
        IsEmpty = true;
        if (!path.IsEmpty)
            return path;
        path.Dispose();
        return null;
    }

    public void Dispose()
    {
        Release();
        _builder.Dispose();
    }

    private SKPathBuilder Change()
    {
        Release();
        IsEmpty = false;
        return _builder;
    }

    private void Release()
    {
        _snapshot?.Dispose();
        _snapshot = null;
    }
}
