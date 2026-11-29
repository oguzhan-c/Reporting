// PdfPagePainter.cs: PDF içeriği öğesinin kaynak sayfasını Skia tuvaline çizer (içerik akışı yorumlayıcısı; dış paket yok).
using CanFx.Reporting.Documents;
using SkiaSharp;

namespace CanFx.Reporting.Skia;

/// <summary>
/// PDF sayfa içeriği yorumlayıcısı: yollar (dolgu, çizgi, kesme), renkler (gri, RGB, CMYK, ICC, dizinli, ayrım),
/// saydamlık (ExtGState), görüntüler (JPEG ve ham; görüntü maskesi, yumuşak maske), satır içi görüntüler, form nesneleri ve
/// metin (gömülü TrueType glyf çizgileriyle; CFF / Type 1 Skia'nın okuyabildiği kadar; gömülü olmayanlar sistem yazı
/// tipiyle). Gölgeleme ve desen dolguları, JPEG 2000 / CCITT / JBIG2 görüntüleri ve Type 3 glifleri çizilmez.
/// </summary>
internal sealed class PdfPagePainter : IDisposable
{
    private const int MaxOperators = 2_000_000, MaxDepth = 12, MaxPixels = 40_000_000;
    private const float GlyphSize = 100;
    private static readonly SKSamplingOptions Sampling = new(SKFilterMode.Linear, SKMipmapMode.None);

    private readonly PdfDocumentReader _reader;
    private readonly SKCanvas _canvas;
    private readonly Func<bool, bool, SKTypeface> _system;
    private readonly Dictionary<PdfDictionary, Font?> _fonts = new(ReferenceEqualityComparer.Instance);
    private readonly Dictionary<PdfStreamValue, SKImage?> _images = new(ReferenceEqualityComparer.Instance);
    private readonly Dictionary<(object Source, int Glyph), SKPath?> _glyphs = [];
    private readonly Dictionary<SKTypeface, SKFont> _skFonts = new(ReferenceEqualityComparer.Instance);
    private readonly List<IDisposable> _owned = [];

    private SKMatrix _base;
    private State _state = new();
    private readonly Stack<State> _stack = new();
    private PathText? _path;
    private SKPoint _current;
    private SKPathFillType? _clip;
    private SKMatrix _tm = SKMatrix.Identity, _tlm = SKMatrix.Identity;
    private int _operators;
    private int _floor; // içinde bulunulan akışın q yığını tabanı (form içindeki fazla Q dışarıyı bozmaz)

    public PdfPagePainter(PdfDocumentReader reader, SKCanvas canvas, Func<bool, bool, SKTypeface> system)
    {
        _reader = reader;
        _canvas = canvas;
        _system = system;
    }

    public IReadOnlyList<PdfPageInfo> Pages => _reader.Pages;

    /// <summary>Sayfayı çizer: <paramref name="placement"/> görünen sayfadan (y yukarı, sol alt 0, 0) tuvale.</summary>
    public void Paint(PdfPageInfo page, SKMatrix placement)
    {
        double[] m = page.Matrix;
        _base = SKMatrix.Concat(placement, Matrix(m[0], m[1], m[2], m[3], m[4], m[5]));
        _state = new State();
        _stack.Clear();
        _operators = 0;
        _floor = 0;
        int count = _canvas.Save();
        try
        {
            Run(_reader.Content(page), page.Resources, 0);
        }
        catch (Exception e) when (e is InvalidDataException or InvalidCastException or IndexOutOfRangeException or ArgumentException or KeyNotFoundException)
        {
            // Okunamayan akış: çizilebilen kadarı kalır.
        }
        finally
        {
            _canvas.RestoreToCount(count);
            _path?.Dispose();
            _path = null;
        }
    }

    public void Dispose()
    {
        foreach (SKPath? path in _glyphs.Values)
            path?.Dispose();
        foreach (SKImage? image in _images.Values)
            image?.Dispose();
        foreach (SKFont font in _skFonts.Values)
            font.Dispose();
        foreach (IDisposable owned in _owned)
            owned.Dispose();
        _glyphs.Clear();
        _images.Clear();
        _skFonts.Clear();
        _owned.Clear();
    }

    // ------------------------------------------------------------------ içerik akışı

    private void Run(byte[] content, PdfDictionary? resources, int depth)
    {
        var lexer = new PdfDocumentReader.Lexer(content, 0);
        var operands = new List<PdfValue>();
        int saved = _stack.Count, floor = _floor;
        _floor = saved;
        while (_operators < MaxOperators)
        {
            PdfValue? token;
            try
            {
                token = PdfDocumentReader.ReadValue(lexer);
            }
            catch (InvalidDataException)
            {
                break;
            }

            if (token is null)
                break;
            if (token is not PdfDocumentReader.Lexer.Operator op)
            {
                if (token is not PdfDocumentReader.Lexer.Close)
                    operands.Add(token);
                if (operands.Count > 64)
                    operands.RemoveAt(0);
                continue;
            }

            _operators++;
            if (op.Value == "BI")
            {
                InlineImage(lexer, resources);
            }
            else
            {
                try
                {
                    Execute(op.Value, operands, resources, depth);
                }
                catch (Exception e) when (e is InvalidCastException or IndexOutOfRangeException or ArgumentException or KeyNotFoundException or InvalidDataException)
                {
                    // Bozuk işleç: atlanır.
                }
            }

            operands.Clear();
        }

        // Kapanmamış q'lar.
        while (_stack.Count > saved)
            Pop();
        _floor = floor;
    }

    private void Execute(string op, List<PdfValue> o, PdfDictionary? resources, int depth)
    {
        float F(int i) => i < o.Count && o[i] is PdfNumber n ? (float)n.Value : 0;
        switch (op)
        {
            // Grafik durumu
            case "q":
                _stack.Push(_state.Clone());
                _canvas.Save();
                break;
            case "Q":
                if (_stack.Count > _floor)
                    Pop();
                break;
            case "cm" when o.Count >= 6:
                _state.Ctm = SKMatrix.Concat(_state.Ctm, Matrix(F(0), F(1), F(2), F(3), F(4), F(5)));
                break;
            case "w":
                _state.LineWidth = F(0);
                break;
            case "J":
                _state.Cap = (int)F(0) switch { 1 => SKStrokeCap.Round, 2 => SKStrokeCap.Square, _ => SKStrokeCap.Butt };
                break;
            case "j":
                _state.Join = (int)F(0) switch { 1 => SKStrokeJoin.Round, 2 => SKStrokeJoin.Bevel, _ => SKStrokeJoin.Miter };
                break;
            case "M":
                _state.Miter = F(0);
                break;
            case "d" when o.Count >= 2 && o[0] is PdfArray dash:
                _state.Dash = [.. dash.Items.Select(i => _reader.Resolve(i) is PdfNumber n ? (float)n.Value : 0)];
                _state.DashPhase = F(1);
                break;
            case "gs" when o.Count >= 1 && o[0] is PdfName gsName:
                ExtGState(Sub(resources, "ExtGState", gsName.Value) as PdfDictionary);
                break;

            // Yol
            case "m" when o.Count >= 2:
                Path.MoveTo(_current = new SKPoint(F(0), F(1)));
                break;
            case "l" when o.Count >= 2:
                EnsureStarted();
                Path.LineTo(_current = new SKPoint(F(0), F(1)));
                break;
            case "c" when o.Count >= 6:
                EnsureStarted();
                Path.CubicTo(F(0), F(1), F(2), F(3), F(4), F(5));
                _current = new SKPoint(F(4), F(5));
                break;
            case "v" when o.Count >= 4:
                EnsureStarted();
                Path.CubicTo(_current.X, _current.Y, F(0), F(1), F(2), F(3));
                _current = new SKPoint(F(2), F(3));
                break;
            case "y" when o.Count >= 4:
                EnsureStarted();
                Path.CubicTo(F(0), F(1), F(2), F(3), F(2), F(3));
                _current = new SKPoint(F(2), F(3));
                break;
            case "h":
                _path?.Close();
                break;
            case "re" when o.Count >= 4:
            {
                float x = F(0), y = F(1), w = F(2), h = F(3);
                Path.MoveTo(x, y);
                Path.LineTo(x + w, y);
                Path.LineTo(x + w, y + h);
                Path.LineTo(x, y + h);
                Path.Close();
                _current = new SKPoint(x, y);
                break;
            }

            // Boyama
            case "S":
                Stroke();
                EndPath();
                break;
            case "s":
                _path?.Close();
                Stroke();
                EndPath();
                break;
            case "f" or "F":
                Fill(SKPathFillType.Winding);
                EndPath();
                break;
            case "f*":
                Fill(SKPathFillType.EvenOdd);
                EndPath();
                break;
            case "B" or "b" or "B*" or "b*":
                if (op[0] == 'b')
                    _path?.Close();
                Fill(op.EndsWith('*') ? SKPathFillType.EvenOdd : SKPathFillType.Winding);
                Stroke();
                EndPath();
                break;
            case "n":
                EndPath();
                break;
            case "W":
                _clip = SKPathFillType.Winding;
                break;
            case "W*":
                _clip = SKPathFillType.EvenOdd;
                break;

            // Renk
            case "g" or "G" or "rg" or "RG" or "k" or "K":
            {
                bool fill = char.IsLower(op[0]);
                ColorSpace space = op.ToLowerInvariant() switch { "g" => ColorSpace.Gray, "rg" => ColorSpace.Rgb, _ => ColorSpace.Cmyk };
                SetColor(fill, space, [.. Enumerable.Range(0, space.Components).Select(F)]);
                break;
            }

            case "cs" or "CS" when o.Count >= 1:
            {
                ColorSpace space = Space(o[0], resources, 0);
                SetColor(op == "cs", space, space.Initial);
                break;
            }

            case "sc" or "scn" or "SC" or "SCN":
            {
                bool fill = op[0] == 's';
                ColorSpace space = fill ? _state.FillSpace : _state.StrokeSpace;
                float[] components = [.. o.TakeWhile(v => v is PdfNumber).Select((_, i) => F(i))];
                SetColor(fill, space, components, o.Count > 0 && o[^1] is PdfName);
                break;
            }

            // Metin
            case "BT":
                _tm = _tlm = SKMatrix.Identity;
                break;
            case "Tc":
                _state.CharSpacing = F(0);
                break;
            case "Tw":
                _state.WordSpacing = F(0);
                break;
            case "Tz":
                _state.HorizontalScale = F(0) / 100;
                break;
            case "TL":
                _state.Leading = F(0);
                break;
            case "Ts":
                _state.Rise = F(0);
                break;
            case "Tr":
                _state.RenderMode = (int)F(0);
                break;
            case "Tf" when o.Count >= 2 && o[0] is PdfName fontName:
                _state.Font = FontOf(Sub(resources, "Font", fontName.Value) as PdfDictionary);
                _state.FontSize = F(1);
                break;
            case "Td" when o.Count >= 2:
                NextLine(F(0), F(1));
                break;
            case "TD" when o.Count >= 2:
                _state.Leading = -F(1);
                NextLine(F(0), F(1));
                break;
            case "Tm" when o.Count >= 6:
                _tm = _tlm = Matrix(F(0), F(1), F(2), F(3), F(4), F(5));
                break;
            case "T*":
                NextLine(0, -_state.Leading);
                break;
            case "Tj" when o.Count >= 1 && o[0] is PdfBytes text:
                Show(text.Value);
                break;
            case "'" when o.Count >= 1 && o[0] is PdfBytes text:
                NextLine(0, -_state.Leading);
                Show(text.Value);
                break;
            case "\"" when o.Count >= 3 && o[2] is PdfBytes text:
                _state.WordSpacing = F(0);
                _state.CharSpacing = F(1);
                NextLine(0, -_state.Leading);
                Show(text.Value);
                break;
            case "TJ" when o.Count >= 1 && o[0] is PdfArray parts:
                foreach (PdfValue part in parts.Items)
                {
                    if (part is PdfBytes chunk)
                        Show(chunk.Value);
                    else if (part is PdfNumber adjust)
                        _tm = SKMatrix.Concat(_tm, SKMatrix.CreateTranslation((float)(-adjust.Value / 1000 * _state.FontSize * _state.HorizontalScale), 0));
                }

                break;

            // Nesneler
            case "Do" when o.Count >= 1 && o[0] is PdfName xobject:
                XObject(Sub(resources, "XObject", xobject.Value), resources, depth);
                break;
        }
    }

    private void Pop()
    {
        _state = _stack.Pop();
        _canvas.Restore();
    }

    // ------------------------------------------------------------------ yollar

    private PathText Path => _path ??= new PathText();

    private void EnsureStarted()
    {
        if (_path is null || _path.IsEmpty)
            Path.MoveTo(_current);
    }

    private void EndPath()
    {
        if (_clip is { } rule && _path?.Build(rule) is { } clip)
        {
            _canvas.SetMatrix(SKMatrix.Concat(_base, _state.Ctm));
            _canvas.ClipPath(clip, SKClipOperation.Intersect, true);
        }

        _clip = null;
        _path?.Dispose();
        _path = null;
    }

    private void Fill(SKPathFillType rule)
    {
        if (_state.FillPattern || _path?.Build(rule) is not { } path)
            return;
        using var paint = new SKPaint { Color = _state.FillColor.WithAlpha(Alpha(_state.FillColor.Alpha, _state.FillAlpha)), IsAntialias = true, Style = SKPaintStyle.Fill };
        _canvas.SetMatrix(SKMatrix.Concat(_base, _state.Ctm));
        _canvas.DrawPath(path, paint);
    }

    private void Stroke()
    {
        if (_state.StrokePattern || _path?.Build() is not { } path)
            return;
        using SKPaint paint = StrokePaint(_state.LineWidth);
        _canvas.SetMatrix(SKMatrix.Concat(_base, _state.Ctm));
        _canvas.DrawPath(path, paint);
    }

    private SKPaint StrokePaint(float width)
    {
        var paint = new SKPaint
        {
            Color = _state.StrokeColor.WithAlpha(Alpha(_state.StrokeColor.Alpha, _state.StrokeAlpha)),
            IsAntialias = true,
            Style = SKPaintStyle.Stroke,
            StrokeWidth = width,
            StrokeCap = _state.Cap,
            StrokeJoin = _state.Join,
            StrokeMiter = Math.Max(1, _state.Miter),
        };
        if (_state.Dash is { Length: > 0 } dash && dash.All(d => d >= 0) && dash.Sum() > 0)
        {
            float[] intervals = dash.Length % 2 == 0 ? dash : [.. dash, .. dash];
            SKPathEffect effect = SKPathEffect.CreateDash(intervals, _state.DashPhase);
            _owned.Add(effect);
            paint.PathEffect = effect;
        }

        return paint;
    }

    private static byte Alpha(byte color, float alpha) => (byte)Math.Clamp(color * Math.Clamp(alpha, 0, 1), 0, 255);

    private void ExtGState(PdfDictionary? state)
    {
        if (state is null)
            return;
        foreach ((string key, PdfValue raw) in state.Entries)
        {
            PdfValue? value = _reader.Resolve(raw);
            float number = value is PdfNumber n ? (float)n.Value : 0;
            switch (key)
            {
                case "LW":
                    _state.LineWidth = number;
                    break;
                case "LC":
                    _state.Cap = (int)number switch { 1 => SKStrokeCap.Round, 2 => SKStrokeCap.Square, _ => SKStrokeCap.Butt };
                    break;
                case "LJ":
                    _state.Join = (int)number switch { 1 => SKStrokeJoin.Round, 2 => SKStrokeJoin.Bevel, _ => SKStrokeJoin.Miter };
                    break;
                case "ML":
                    _state.Miter = number;
                    break;
                case "CA":
                    _state.StrokeAlpha = number;
                    break;
                case "ca":
                    _state.FillAlpha = number;
                    break;
                case "D" when value is PdfArray { Items.Count: 2 } dash && _reader.Resolve(dash.Items[0]) is PdfArray pattern:
                    _state.Dash = [.. pattern.Items.Select(i => _reader.Resolve(i) is PdfNumber d ? (float)d.Value : 0)];
                    _state.DashPhase = _reader.Resolve(dash.Items[1]) is PdfNumber phase ? (float)phase.Value : 0;
                    break;
                case "Font" when value is PdfArray { Items.Count: 2 } font:
                    _state.Font = FontOf(_reader.Resolve(font.Items[0]) as PdfDictionary);
                    _state.FontSize = _reader.Resolve(font.Items[1]) is PdfNumber size ? (float)size.Value : _state.FontSize;
                    break;
            }
        }
    }

    // ------------------------------------------------------------------ renk

    private void SetColor(bool fill, ColorSpace space, float[] components, bool pattern = false)
    {
        bool isPattern = pattern || space.Kind == "Pattern";
        SKColor color = isPattern ? SKColors.Transparent : space.ToColor(components);
        if (fill)
        {
            _state.FillSpace = space;
            _state.FillColor = color;
            _state.FillPattern = isPattern;
        }
        else
        {
            _state.StrokeSpace = space;
            _state.StrokeColor = color;
            _state.StrokePattern = isPattern;
        }
    }

    private ColorSpace Space(PdfValue? value, PdfDictionary? resources, int depth)
    {
        value = _reader.Resolve(value);
        if (depth > 8)
            return ColorSpace.Gray;
        switch (value)
        {
            case PdfName name:
                switch (name.Value)
                {
                    case "DeviceGray" or "G" or "CalGray":
                        return ColorSpace.Gray;
                    case "DeviceRGB" or "RGB" or "CalRGB":
                        return ColorSpace.Rgb;
                    case "DeviceCMYK" or "CMYK":
                        return ColorSpace.Cmyk;
                    case "Pattern":
                        return ColorSpace.Pattern;
                    default:
                        PdfValue? named = Sub(resources, "ColorSpace", name.Value);
                        return named is null ? ColorSpace.Gray : Space(named, resources, depth + 1);
                }

            case PdfArray { Items.Count: > 0 } array:
            {
                string kind = (_reader.Resolve(array.Items[0]) as PdfName)?.Value ?? string.Empty;
                PdfValue? Item(int i) => i < array.Items.Count ? _reader.Resolve(array.Items[i]) : null;
                switch (kind)
                {
                    case "ICCBased" when Item(1) is PdfStreamValue profile:
                        return (_reader.Resolve(profile.Dictionary["N"]) as PdfNumber)?.Value switch
                        {
                            1 => ColorSpace.Gray,
                            4 => ColorSpace.Cmyk,
                            _ => ColorSpace.Rgb,
                        };
                    case "Indexed" or "I":
                    {
                        ColorSpace baseSpace = Space(Item(1), resources, depth + 1);
                        int high = Item(2) is PdfNumber hival ? (int)hival.Value : 0;
                        byte[] lookup = Item(3) switch
                        {
                            PdfBytes bytes => bytes.Value,
                            PdfStreamValue stream => _reader.Decode(stream),
                            _ => [],
                        };
                        return new ColorSpace("Indexed", 1, baseSpace, lookup, high);
                    }

                    case "Separation":
                        return new ColorSpace("Tint", 1);
                    case "DeviceN":
                        return new ColorSpace("Tint", Item(1) is PdfArray names ? Math.Max(1, names.Items.Count) : 1);
                    case "Lab":
                        return new ColorSpace("Lab", 3);
                    case "Pattern":
                        return ColorSpace.Pattern;
                    case "CalRGB":
                        return ColorSpace.Rgb;
                    case "CalGray":
                        return ColorSpace.Gray;
                    default:
                        return Space(array.Items[0], resources, depth + 1);
                }
            }

            default:
                return ColorSpace.Gray;
        }
    }

    // ------------------------------------------------------------------ metin

    private void NextLine(float tx, float ty)
    {
        _tlm = SKMatrix.Concat(_tlm, SKMatrix.CreateTranslation(tx, ty));
        _tm = _tlm;
    }

    private void Show(byte[] text)
    {
        if (_state.Font is not { } font)
            return;
        float size = _state.FontSize, scale = _state.HorizontalScale;
        int mode = _state.RenderMode;
        bool visible = mode is not 3 and not 7;
        bool stroke = mode is 1 or 2 or 5 or 6, fill = mode is 0 or 2 or 4 or 6;
        SKMatrix user = SKMatrix.Concat(_base, _state.Ctm);
        SKMatrix parameters = new(size * scale, 0, 0, 0, size, _state.Rise, 0, 0, 1);

        using var fillPaint = new SKPaint { Color = _state.FillColor.WithAlpha(Alpha(_state.FillColor.Alpha, _state.FillAlpha)), IsAntialias = true, Style = SKPaintStyle.Fill };
        int step = font.TwoByte ? 2 : 1;
        for (int i = 0; i + step <= text.Length; i += step)
        {
            int code = step == 2 ? (text[i] << 8) | text[i + 1] : text[i];
            (SKPath? outline, SKMatrix unit, float width) = Glyph(font, code);
            if (visible && outline is not null && size != 0)
            {
                SKMatrix glyph = SKMatrix.Concat(SKMatrix.Concat(SKMatrix.Concat(user, _tm), parameters), unit);
                _canvas.SetMatrix(glyph);
                if (fill && !_state.FillPattern)
                    _canvas.DrawPath(outline, fillPaint);
                if (stroke && !_state.StrokePattern)
                {
                    // Çizgi kalınlığı kullanıcı uzayında: glif ölçeğine bölünür.
                    SKMatrix local = SKMatrix.Concat(SKMatrix.Concat(_tm, parameters), unit);
                    double determinant = Math.Abs((local.ScaleX * local.ScaleY) - (local.SkewX * local.SkewY));
                    using SKPaint strokePaint = StrokePaint((float)(_state.LineWidth / Math.Max(1e-6, Math.Sqrt(determinant))));
                    _canvas.DrawPath(outline, strokePaint);
                }
            }

            float advance = ((width / 1000 * size) + _state.CharSpacing + (step == 1 && code == 32 ? _state.WordSpacing : 0)) * scale;
            _tm = SKMatrix.Concat(_tm, SKMatrix.CreateTranslation(advance, 0));
        }
    }

    /// <summary>Kodun glif çizgisi, glif biriminden em'e (y yukarı) dönüşüm ve genişlik (1/1000 em).</summary>
    private (SKPath? Outline, SKMatrix Unit, float Width) Glyph(Font font, int code)
    {
        string? unicode = font.ToUnicode.TryGetValue(code, out string? mapped) ? mapped : font.Encoding?[code & 255];
        int? codePoint = null;
        if (unicode is { Length: > 0 })
        {
            if (char.IsHighSurrogate(unicode[0]) && unicode.Length > 1 && char.IsLowSurrogate(unicode[1]))
                codePoint = char.ConvertToUtf32(unicode[0], unicode[1]);
            else if (!char.IsSurrogate(unicode[0]))
                codePoint = unicode[0];
        }

        float width = font.Width(code);
        SKPath? outline = null;
        SKMatrix unit = SKMatrix.Identity;
        if (font.Type3)
            return (null, unit, width);
        if (font.TrueType is { } trueType)
        {
            int gid;
            if (!font.TwoByte)
                gid = trueType.GlyphForCode(code, codePoint);
            else if (font.CidToGid is { } map)
                gid = code < map.Length ? map[code] : 0;
            else
                gid = code;
            outline = GlyphPath(trueType, gid);
            unit = SKMatrix.CreateScale(1f / trueType.UnitsPerEm, 1f / trueType.UnitsPerEm);
        }
        else if (font.Typeface is { } typeface)
        {
            int gid = code;
            if (!font.TwoByte)
                gid = codePoint is { } u ? SkFont(typeface).GetGlyph(u) : 0;
            outline = GlyphPath(typeface, gid);
            unit = SKMatrix.CreateScale(1 / GlyphSize, -1 / GlyphSize);
        }

        if (outline is null && codePoint is { } point && !char.IsWhiteSpace(unicode!, 0))
        {
            // Gömülü glif yok: sistem yazı tipinde Unicode'dan.
            SKFont sk = SkFont(font.Fallback);
            outline = GlyphPath(font.Fallback, sk.GetGlyph(point));
            unit = SKMatrix.CreateScale(1 / GlyphSize, -1 / GlyphSize);
        }

        if (float.IsNaN(width))
            width = unicode is { Length: > 0 } ? SkFont(font.Typeface ?? font.Fallback).MeasureText(unicode) * 1000 / GlyphSize : 500;
        return (outline, unit, width);
    }

    private SKPath? GlyphPath(object source, int gid)
    {
        if (gid <= 0)
            return null;
        if (_glyphs.TryGetValue((source, gid), out SKPath? cached))
            return cached;
        SKPath? path = source switch
        {
            PdfTrueType trueType => trueType.Outline(gid),
            SKTypeface typeface when gid <= ushort.MaxValue => SkFont(typeface).GetGlyphPath((ushort)gid),
            _ => null,
        };
        if (path is { IsEmpty: true })
        {
            path.Dispose();
            path = null;
        }

        _glyphs[(source, gid)] = path;
        return path;
    }

    private SKFont SkFont(SKTypeface typeface)
    {
        if (!_skFonts.TryGetValue(typeface, out SKFont? font))
        {
            font = new SKFont(typeface, GlyphSize);
            _skFonts[typeface] = font;
        }

        return font;
    }

    private Font? FontOf(PdfDictionary? dictionary)
    {
        if (dictionary is null)
            return null;
        if (!_fonts.TryGetValue(dictionary, out Font? font))
        {
            try
            {
                font = LoadFont(dictionary);
            }
            catch (Exception e) when (e is InvalidDataException or InvalidCastException or IndexOutOfRangeException or ArgumentException or KeyNotFoundException)
            {
                font = null;
            }

            _fonts[dictionary] = font;
        }

        return font;
    }

    private Font LoadFont(PdfDictionary dictionary)
    {
        PdfValue? Get(PdfDictionary? d, string key) => _reader.Resolve(d?[key]);
        string subtype = (Get(dictionary, "Subtype") as PdfName)?.Value ?? string.Empty;
        string baseFont = (Get(dictionary, "BaseFont") as PdfName)?.Value ?? string.Empty;
        var font = new Font { Type3 = subtype == "Type3" };
        PdfDictionary target = dictionary;
        if (subtype == "Type0")
        {
            font.TwoByte = true;
            if (Get(dictionary, "DescendantFonts") is PdfArray { Items.Count: > 0 } descendants && _reader.Resolve(descendants.Items[0]) is PdfDictionary descendant)
                target = descendant;
            font.DefaultWidth = Get(target, "DW") is PdfNumber dw ? (float)dw.Value : 1000;
            if (Get(target, "W") is PdfArray widths)
                CidWidths(font, widths);
            if (Get(target, "CIDToGIDMap") is PdfStreamValue gidMap)
            {
                byte[] map = _reader.Decode(gidMap);
                font.CidToGid = [.. Enumerable.Range(0, map.Length / 2).Select(i => (map[i * 2] << 8) | map[(i * 2) + 1])];
            }

            if (Get(dictionary, "Encoding") is PdfStreamValue encodingCmap)
            {
                _ = PdfFontMaps.ToUnicode(_reader.Decode(encodingCmap), out int bytes);
                font.TwoByte = bytes != 1;
            }
        }
        else
        {
            int first = Get(dictionary, "FirstChar") is PdfNumber fc ? (int)fc.Value : 0;
            if (Get(dictionary, "Widths") is PdfArray widths)
            {
                float factor = 1;
                if (font.Type3 && Get(dictionary, "FontMatrix") is PdfArray { Items.Count: > 0 } matrix && _reader.Resolve(matrix.Items[0]) is PdfNumber a)
                    factor = (float)(a.Value * 1000);
                for (int i = 0; i < widths.Items.Count && first + i < 256; i++)
                {
                    if (first + i >= 0 && _reader.Resolve(widths.Items[i]) is PdfNumber w)
                        font.SimpleWidths[first + i] = (float)w.Value * factor;
                }
            }

            font.Encoding = SimpleEncoding(Get(dictionary, "Encoding"), baseFont);
        }

        PdfDictionary? descriptor = Get(target, "FontDescriptor") as PdfDictionary;
        int flags = Get(descriptor, "Flags") is PdfNumber f ? (int)f.Value : 0;
        if (Get(descriptor, "MissingWidth") is PdfNumber missing && !font.TwoByte)
        {
            for (int i = 0; i < 256; i++)
            {
                if (float.IsNaN(font.SimpleWidths[i]))
                    font.SimpleWidths[i] = (float)missing.Value;
            }
        }

        if (Get(dictionary, "ToUnicode") is PdfStreamValue toUnicode)
            font.ToUnicode = PdfFontMaps.ToUnicode(_reader.Decode(toUnicode), out _);

        // Gömülü yazı tipi: TrueType glyf çizgileri bizden; CFF / Type 1 Skia'dan (okuyabilirse).
        if (Get(descriptor, "FontFile2") is PdfStreamValue file2)
        {
            font.TrueType = PdfTrueType.TryCreate(_reader.Decode(file2));
        }
        else if (Get(descriptor, "FontFile3") is PdfStreamValue file3)
        {
            byte[] data = _reader.Decode(file3);
            font.TrueType = (Get(file3.Dictionary, "Subtype") as PdfName)?.Value == "OpenType" ? PdfTrueType.TryCreate(data) : null;
            if (font.TrueType is null)
                font.Typeface = Typeface(data);
        }
        else if (Get(descriptor, "FontFile") is PdfStreamValue file1)
        {
            font.Typeface = Typeface(_reader.Decode(file1));
        }

        font.Fallback = SystemFont(baseFont, flags);
        return font;
    }

    private static void CidWidths(Font font, PdfArray widths)
    {
        var items = widths.Items;
        for (int i = 0; i < items.Count;)
        {
            if (items[i] is not PdfNumber start)
                break;
            if (i + 1 < items.Count && items[i + 1] is PdfArray list)
            {
                for (int k = 0; k < list.Items.Count; k++)
                {
                    if (list.Items[k] is PdfNumber w)
                        font.CidWidths[(int)start.Value + k] = (float)w.Value;
                }

                i += 2;
            }
            else if (i + 2 < items.Count && items[i + 1] is PdfNumber end && items[i + 2] is PdfNumber w)
            {
                for (int c = (int)start.Value; c <= (int)end.Value && c - (int)start.Value < 65536; c++)
                    font.CidWidths[c] = (float)w.Value;
                i += 3;
            }
            else
            {
                break;
            }
        }
    }

    private string?[] SimpleEncoding(PdfValue? encoding, string baseFont)
    {
        bool symbolic = baseFont.Contains("Symbol", StringComparison.Ordinal) || baseFont.Contains("Dingbats", StringComparison.Ordinal);
        switch (encoding)
        {
            case PdfName name:
                return PdfFontMaps.Base(name.Value);
            case PdfDictionary dictionary:
            {
                string?[] table = PdfFontMaps.Base((_reader.Resolve(dictionary["BaseEncoding"]) as PdfName)?.Value);
                if (_reader.Resolve(dictionary["Differences"]) is PdfArray differences)
                {
                    int code = 0;
                    foreach (PdfValue item in differences.Items)
                    {
                        if (_reader.Resolve(item) is PdfNumber number)
                            code = (int)number.Value;
                        else if (item is PdfName glyph && code is >= 0 and < 256)
                            table[code++] = PdfFontMaps.FromGlyphName(glyph.Value);
                    }
                }

                return table;
            }

            default:
                return symbolic ? new string?[256] : PdfFontMaps.Base("StandardEncoding");
        }
    }

    private SKTypeface? Typeface(byte[] data)
    {
        using SKData copy = SKData.CreateCopy(data);
        SKTypeface? typeface = SKTypeface.FromData(copy);
        if (typeface is not null)
            _owned.Add(typeface);
        return typeface;
    }

    /// <summary>Gömülü olmayan yazı tipi: adından aile (alt küme öneki atılır), kalınlık / eğiklik; yoksa Helvetica eşdeğeri.</summary>
    private SKTypeface SystemFont(string baseFont, int flags)
    {
        string name = baseFont.Length > 7 && baseFont[6] == '+' ? baseFont[7..] : baseFont;
        bool bold = name.Contains("Bold", StringComparison.OrdinalIgnoreCase) || name.Contains("Black", StringComparison.OrdinalIgnoreCase) || (flags & (1 << 18)) != 0;
        bool italic = name.Contains("Italic", StringComparison.OrdinalIgnoreCase) || name.Contains("Oblique", StringComparison.OrdinalIgnoreCase) || (flags & (1 << 6)) != 0;
        string family = name.Split('-', ',')[0];
        List<string> candidates = [family];
        if (name.Contains("Times", StringComparison.OrdinalIgnoreCase) || ((flags & 2) != 0 && !name.Contains("Arial", StringComparison.OrdinalIgnoreCase)))
            candidates.AddRange(["Times New Roman", "Times", "Liberation Serif", "DejaVu Serif"]);
        if (name.Contains("Courier", StringComparison.OrdinalIgnoreCase) || (flags & 1) != 0)
            candidates.AddRange(["Courier New", "Courier", "Liberation Mono", "DejaVu Sans Mono"]);
        var style = new SKFontStyle(bold ? SKFontStyleWeight.Bold : SKFontStyleWeight.Normal, SKFontStyleWidth.Normal, italic ? SKFontStyleSlant.Italic : SKFontStyleSlant.Upright);
        foreach (string candidate in candidates.Where(c => c.Length > 0 && c != "Helvetica"))
        {
            if (SKFontManager.Default.MatchFamily(candidate, style) is { } found)
            {
                _owned.Add(found);
                return found;
            }
        }

        return _system(bold, italic);
    }

    // ------------------------------------------------------------------ görüntüler ve formlar

    private void XObject(PdfValue? value, PdfDictionary? resources, int depth)
    {
        if (value is not PdfStreamValue stream)
            return;
        string subtype = (_reader.Resolve(stream.Dictionary["Subtype"]) as PdfName)?.Value ?? string.Empty;
        if (subtype == "Image")
        {
            DrawImage(stream, resources);
        }
        else if (subtype == "Form" && depth < MaxDepth)
        {
            _stack.Push(_state.Clone());
            _canvas.Save();
            if (_reader.Resolve(stream.Dictionary["Matrix"]) is PdfArray { Items.Count: 6 } m)
            {
                float[] v = [.. m.Items.Select(i => _reader.Resolve(i) is PdfNumber n ? (float)n.Value : 0)];
                _state.Ctm = SKMatrix.Concat(_state.Ctm, Matrix(v[0], v[1], v[2], v[3], v[4], v[5]));
            }

            if (_reader.Resolve(stream.Dictionary["BBox"]) is PdfArray { Items.Count: 4 } box)
            {
                float[] b = [.. box.Items.Select(i => _reader.Resolve(i) is PdfNumber n ? (float)n.Value : 0)];
                _canvas.SetMatrix(SKMatrix.Concat(_base, _state.Ctm));
                _canvas.ClipRect(new SKRect(Math.Min(b[0], b[2]), Math.Min(b[1], b[3]), Math.Max(b[0], b[2]), Math.Max(b[1], b[3])));
            }

            SKMatrix tm = _tm, tlm = _tlm;
            Run(_reader.Decode(stream), _reader.Resolve(stream.Dictionary["Resources"]) as PdfDictionary ?? resources, depth + 1);
            (_tm, _tlm) = (tm, tlm);
            Pop();
        }
    }

    private void InlineImage(PdfDocumentReader.Lexer lexer, PdfDictionary? resources)
    {
        var entries = new Dictionary<string, PdfValue>(StringComparer.Ordinal);
        while (true)
        {
            PdfValue? token = PdfDocumentReader.ReadValue(lexer);
            if (token is null)
                return;
            if (token is PdfDocumentReader.Lexer.Operator { Value: "ID" })
                break;
            if (token is PdfName key && PdfDocumentReader.ReadValue(lexer) is { } value)
            {
                string full = key.Value switch
                {
                    "BPC" => "BitsPerComponent", "CS" => "ColorSpace", "D" => "Decode", "DP" => "DecodeParms", "F" => "Filter",
                    "H" => "Height", "W" => "Width", "IM" => "ImageMask", "I" => "Interpolate", _ => key.Value,
                };
                entries[full] = value is PdfName { Value: var short_ } && full == "ColorSpace"
                    ? new PdfName(short_ switch { "G" => "DeviceGray", "RGB" => "DeviceRGB", "CMYK" => "DeviceCMYK", "I" => "Indexed", _ => short_ })
                    : value;
            }
        }

        byte[] content = lexer.Data;
        int start = lexer.Position + 1, end = -1;
        var dictionary = new PdfDictionary(entries);
        if (entries.GetValueOrDefault("Filter") is null)
        {
            // Süzgeçsiz: uzunluk ölçüden.
            int width = Number(dictionary["Width"]), height = Number(dictionary["Height"]);
            bool mask = dictionary["ImageMask"] is PdfBoolean { Value: true };
            int bits = mask ? 1 : Math.Max(1, Number(dictionary["BitsPerComponent"]));
            int components = mask ? 1 : Space(dictionary["ColorSpace"], resources, 0).Components;
            end = start + (((width * components * bits) + 7) / 8 * height);
        }

        if (end < 0 || end > content.Length)
        {
            end = start;
            while (end + 2 < content.Length && !(IsWhite(content[end]) && content[end + 1] == 'E' && content[end + 2] == 'I' && (end + 3 >= content.Length || IsWhite(content[end + 3]))))
                end++;
        }

        end = Math.Min(end, content.Length);
        if (end > start)
        {
            var stream = new PdfStreamValue(dictionary, content[start..end]);
            DrawImage(stream, resources);
            _images.Remove(stream); // satır içi görüntü bir kez çizilir
        }

        int resume = end;
        while (resume + 1 < content.Length && !(content[resume] == 'E' && content[resume + 1] == 'I'))
            resume++;
        lexer.Position = Math.Min(content.Length, resume + 2);

        static bool IsWhite(byte b) => b is 0 or 9 or 10 or 12 or 13 or 32;
    }

    private int Number(PdfValue? value) => _reader.Resolve(value) is PdfNumber n ? (int)n.Value : 0;

    private void DrawImage(PdfStreamValue stream, PdfDictionary? resources)
    {
        bool stencil = _reader.Resolve(stream.Dictionary["ImageMask"]) is PdfBoolean { Value: true };
        SKImage? image;
        if (stencil)
        {
            image = Decode(stream, resources, _state.FillColor);
        }
        else if (!_images.TryGetValue(stream, out image))
        {
            image = Decode(stream, resources, null);
            _images[stream] = image;
        }

        if (image is null)
            return;
        float alpha = stencil ? 1 : _state.FillAlpha;
        using var paint = new SKPaint { Color = SKColors.White.WithAlpha((byte)Math.Clamp(alpha * 255, 0, 255)), IsAntialias = true };
        _canvas.SetMatrix(SKMatrix.Concat(SKMatrix.Concat(_base, _state.Ctm), new SKMatrix(1, 0, 0, 0, -1, 1, 0, 0, 1)));
        _canvas.DrawImage(image, new SKRect(0, 0, 1, 1), Sampling, paint);
        if (stencil)
            image.Dispose();
    }

    /// <summary>Görüntü akışı → RGBA görüntü; <paramref name="stencil"/> verilirse görüntü maskesi (o renkle).</summary>
    private SKImage? Decode(PdfStreamValue stream, PdfDictionary? resources, SKColor? stencil)
    {
        PdfDictionary d = stream.Dictionary;
        int width = Number(d["Width"]), height = Number(d["Height"]);
        if (width <= 0 || height <= 0 || (long)width * height > MaxPixels)
            return null;
        byte[] data;
        string? filter;
        try
        {
            data = _reader.DecodeImage(stream, out filter);
        }
        catch (InvalidDataException)
        {
            return null;
        }

        byte[] rgba = new byte[width * height * 4];
        if (filter == "DCTDecode")
        {
            using SKBitmap? bitmap = SKBitmap.Decode(data);
            if (bitmap is null)
                return null;
            SKColor[] pixels = bitmap.Pixels;
            for (int y = 0; y < height; y++)
            {
                for (int x = 0; x < width; x++)
                {
                    SKColor c = pixels[(Math.Min(bitmap.Height - 1, y * bitmap.Height / height) * bitmap.Width) + Math.Min(bitmap.Width - 1, x * bitmap.Width / width)];
                    int at = ((y * width) + x) * 4;
                    (rgba[at], rgba[at + 1], rgba[at + 2], rgba[at + 3]) = (c.Red, c.Green, c.Blue, 255);
                }
            }
        }
        else if (filter is not null)
        {
            return null; // JPX, CCITT, JBIG2
        }
        else if (stencil is { } color)
        {
            bool inverted = _reader.Resolve(d["Decode"]) is PdfArray { Items.Count: >= 1 } decode && _reader.Resolve(decode.Items[0]) is PdfNumber { Value: 1 };
            int stride = (width + 7) / 8;
            for (int y = 0; y < height; y++)
            {
                for (int x = 0; x < width; x++)
                {
                    int index = (y * stride) + (x / 8);
                    bool bit = index < data.Length && ((data[index] >> (7 - (x % 8))) & 1) != 0;
                    int at = ((y * width) + x) * 4;
                    bool painted = bit == inverted;
                    (rgba[at], rgba[at + 1], rgba[at + 2], rgba[at + 3]) = (color.Red, color.Green, color.Blue, painted ? Alpha(color.Alpha, _state.FillAlpha) : (byte)0);
                }
            }
        }
        else
        {
            ColorSpace space = Space(d["ColorSpace"], resources, 0);
            int bits = Math.Clamp(Number(d["BitsPerComponent"]), 1, 16);
            int components = space.Components, stride = ((width * components * bits) + 7) / 8;
            float max = (1 << bits) - 1;
            float[]? decode = _reader.Resolve(d["Decode"]) is PdfArray { Items.Count: > 0 } array
                ? [.. array.Items.Select(i => _reader.Resolve(i) is PdfNumber n ? (float)n.Value : 0)]
                : null;
            float[] sample = new float[components];
            for (int y = 0; y < height; y++)
            {
                for (int x = 0; x < width; x++)
                {
                    for (int c = 0; c < components; c++)
                    {
                        int raw = Sample(data, (y * stride * 8) + (((x * components) + c) * bits), bits);
                        if (space.Kind == "Indexed")
                            sample[c] = decode is { Length: >= 2 } ? decode[0] + (raw * (decode[1] - decode[0]) / max) : raw;
                        else if (decode is not null && decode.Length >= (c * 2) + 2)
                            sample[c] = decode[c * 2] + (raw * (decode[(c * 2) + 1] - decode[c * 2]) / max);
                        else
                            sample[c] = raw / max;
                    }

                    SKColor pixel = space.ToColor(sample);
                    int at = ((y * width) + x) * 4;
                    (rgba[at], rgba[at + 1], rgba[at + 2], rgba[at + 3]) = (pixel.Red, pixel.Green, pixel.Blue, 255);
                }
            }
        }

        // Yumuşak maske (SMask) ya da görüntü maskesi (Mask akışı): saydamlık.
        if (stencil is null)
        {
            if (_reader.Resolve(d["SMask"]) is PdfStreamValue soft)
                ApplyMask(rgba, width, height, soft, false);
            else if (_reader.Resolve(d["Mask"]) is PdfStreamValue hard)
                ApplyMask(rgba, width, height, hard, true);
        }

        var info = new SKImageInfo(width, height, SKColorType.Rgba8888, SKAlphaType.Unpremul);
        return SKImage.FromPixelCopy(info, rgba, width * 4);
    }

    private void ApplyMask(byte[] rgba, int width, int height, PdfStreamValue mask, bool stencil)
    {
        int mw = Number(mask.Dictionary["Width"]), mh = Number(mask.Dictionary["Height"]);
        if (mw <= 0 || mh <= 0 || (long)mw * mh > MaxPixels)
            return;
        byte[] data;
        try
        {
            data = _reader.DecodeImage(mask, out string? filter);
            if (filter is not null)
            {
                if (filter != "DCTDecode" || SKBitmap.Decode(data) is not { } bitmap)
                    return;
                using (bitmap)
                {
                    data = [.. bitmap.Pixels.Select(p => p.Red)];
                    mw = bitmap.Width;
                    mh = bitmap.Height;
                }
            }
        }
        catch (InvalidDataException)
        {
            return;
        }

        int bits = stencil ? 1 : Math.Clamp(Number(mask.Dictionary["BitsPerComponent"]), 1, 16);
        int stride = ((mw * bits) + 7) / 8;
        float max = (1 << bits) - 1;
        for (int y = 0; y < height; y++)
        {
            int my = Math.Min(mh - 1, y * mh / height);
            for (int x = 0; x < width; x++)
            {
                int mx = Math.Min(mw - 1, x * mw / width);
                int raw = Sample(data, (my * stride * 8) + (mx * bits), bits);
                byte alpha = stencil ? (raw == 0 ? (byte)255 : (byte)0) : (byte)Math.Clamp(raw / max * 255, 0, 255);
                rgba[(((y * width) + x) * 4) + 3] = alpha;
            }
        }
    }

    /// <summary>Bit konumundaki örnek (1, 2, 4, 8, 16 bit; satırlar bayta hizalı).</summary>
    private static int Sample(byte[] data, int bit, int bits)
    {
        int index = bit / 8;
        if (index >= data.Length)
            return 0;
        return bits switch
        {
            8 => data[index],
            16 => index + 1 < data.Length ? (data[index] << 8) | data[index + 1] : data[index] << 8,
            _ => (data[index] >> (8 - bits - (bit % 8))) & ((1 << bits) - 1),
        };
    }

    // ------------------------------------------------------------------ yardımcılar

    private PdfValue? Sub(PdfDictionary? resources, string category, string name) =>
        _reader.Resolve(_reader.Resolve(resources?[category]) is PdfDictionary group ? group[name] : null);

    private static SKMatrix Matrix(double a, double b, double c, double d, double e, double f) =>
        new((float)a, (float)c, (float)e, (float)b, (float)d, (float)f, 0, 0, 1);

    /// <summary>Renk uzayı: bileşen sayısı ve renge çevirme.</summary>
    private sealed record ColorSpace(string Kind, int Components, ColorSpace? Base = null, byte[]? Lookup = null, int High = 0)
    {
        public static readonly ColorSpace Gray = new("Gray", 1), Rgb = new("RGB", 3), Cmyk = new("CMYK", 4), Pattern = new("Pattern", 1);

        /// <summary>Uzay seçilince başlangıç rengi (siyah; ayrımda tam mürekkep).</summary>
        public float[] Initial => Kind switch
        {
            "CMYK" => [0, 0, 0, 1],
            "Tint" => [.. Enumerable.Repeat(1f, Components)],
            _ => new float[Components],
        };

        public SKColor ToColor(ReadOnlySpan<float> c)
        {
            static byte B(float v) => (byte)Math.Clamp(Math.Round(v * 255), 0, 255);
            float At(ReadOnlySpan<float> s, int i) => i < s.Length ? s[i] : 0;
            switch (Kind)
            {
                case "Gray":
                    return new SKColor(B(At(c, 0)), B(At(c, 0)), B(At(c, 0)));
                case "RGB":
                    return new SKColor(B(At(c, 0)), B(At(c, 1)), B(At(c, 2)));
                case "CMYK":
                {
                    float k = 1 - At(c, 3);
                    return new SKColor(B((1 - At(c, 0)) * k), B((1 - At(c, 1)) * k), B((1 - At(c, 2)) * k));
                }

                case "Indexed" when Base is not null && Lookup is not null:
                {
                    int index = Math.Clamp((int)Math.Round(At(c, 0)), 0, High);
                    int n = Base.Components;
                    float[] values = new float[n];
                    for (int i = 0; i < n; i++)
                        values[i] = (index * n) + i < Lookup.Length ? Lookup[(index * n) + i] / 255f : 0;
                    return Base.ToColor(values);
                }

                case "Tint":
                {
                    float tint = 0;
                    for (int i = 0; i < Components; i++)
                        tint = Math.Max(tint, At(c, i));
                    return new SKColor(B(1 - tint), B(1 - tint), B(1 - tint));
                }

                case "Lab":
                    return new SKColor(B(At(c, 0) / 100), B(At(c, 0) / 100), B(At(c, 0) / 100));
                default:
                    return SKColors.Black;
            }
        }
    }

    /// <summary>Grafik ve metin durumu (q / Q ile saklanır).</summary>
    private sealed class State
    {
        public SKMatrix Ctm { get; set; } = SKMatrix.Identity;

        public ColorSpace FillSpace { get; set; } = ColorSpace.Gray;

        public ColorSpace StrokeSpace { get; set; } = ColorSpace.Gray;

        public SKColor FillColor { get; set; } = SKColors.Black;

        public SKColor StrokeColor { get; set; } = SKColors.Black;

        public bool FillPattern { get; set; }

        public bool StrokePattern { get; set; }

        public float FillAlpha { get; set; } = 1;

        public float StrokeAlpha { get; set; } = 1;

        public float LineWidth { get; set; } = 1;

        public SKStrokeCap Cap { get; set; } = SKStrokeCap.Butt;

        public SKStrokeJoin Join { get; set; } = SKStrokeJoin.Miter;

        public float Miter { get; set; } = 10;

        public float[]? Dash { get; set; }

        public float DashPhase { get; set; }

        public Font? Font { get; set; }

        public float FontSize { get; set; } = 1;

        public float CharSpacing { get; set; }

        public float WordSpacing { get; set; }

        public float HorizontalScale { get; set; } = 1;

        public float Leading { get; set; }

        public float Rise { get; set; }

        public int RenderMode { get; set; }

        public State Clone() => (State)MemberwiseClone();
    }

    /// <summary>Yüklenmiş PDF yazı tipi.</summary>
    private sealed class Font
    {
        public bool TwoByte { get; set; }

        public bool Type3 { get; init; }

        public PdfTrueType? TrueType { get; set; }

        public SKTypeface? Typeface { get; set; }

        public SKTypeface Fallback { get; set; } = SKTypeface.Default;

        public Dictionary<int, string> ToUnicode { get; set; } = [];

        public string?[]? Encoding { get; set; }

        public int[]? CidToGid { get; set; }

        public float DefaultWidth { get; set; } = 1000;

        public float[] SimpleWidths { get; } = [.. Enumerable.Repeat(float.NaN, 256)];

        public Dictionary<int, float> CidWidths { get; } = [];

        /// <summary>Genişlik (1/1000 em); basit yazı tipinde bilinmiyorsa NaN (ölçülür).</summary>
        public float Width(int code) => TwoByte
            ? CidWidths.TryGetValue(code, out float w) ? w : DefaultWidth
            : SimpleWidths[code & 255];
    }
}
