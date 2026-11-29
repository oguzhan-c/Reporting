// Processing/ShapeLayout.cs: Şekillerin noktaları (kutu içinde, pt): elips, yuvarlak köşe, çokgen, yıldız, ok, artı; döndürme.
namespace CanFx.Reporting.Documents;

/// <summary>Şekil öğesinin kapalı yolu: noktalar birim karede (-1..1) üretilir, döndürülür ve kutuya oturtulur.</summary>
internal static class ShapeLayout
{
    /// <summary>Şeklin noktaları (kutunun sol üstüne göre, pt).</summary>
    /// <param name="shape">Şekil.</param>
    /// <param name="width">Kutu genişliği (pt).</param>
    /// <param name="height">Kutu yüksekliği (pt).</param>
    public static List<PrintedPoint> Points(ShapeItem shape, double width, double height)
    {
        int sides = Math.Clamp(shape.Sides, 3, 24);
        List<(double X, double Y)> unit = shape.Kind switch
        {
            ShapeKind.Ellipse => Regular(64, 1, 0),
            ShapeKind.RoundedRectangle => Rounded(width, height, TextLayout.Millimeters(Math.Max(0, shape.Radius))),
            ShapeKind.Triangle => [(0, -1), (1, 1), (-1, 1)],
            ShapeKind.Diamond => [(0, -1), (1, 0), (0, 1), (-1, 0)],
            ShapeKind.Polygon => Regular(sides, 1, -Math.PI / 2),
            ShapeKind.Star => Star(sides),
            ShapeKind.Arrow => [(-1, -0.35), (0.2, -0.35), (0.2, -0.8), (1, 0), (0.2, 0.8), (0.2, 0.35), (-1, 0.35)],
            ShapeKind.Cross => [(-0.3, -1), (0.3, -1), (0.3, -0.3), (1, -0.3), (1, 0.3), (0.3, 0.3), (0.3, 1), (-0.3, 1), (-0.3, 0.3), (-1, 0.3), (-1, -0.3), (-0.3, -0.3)],
            _ => [(-1, -1), (1, -1), (1, 1), (-1, 1)],
        };

        if (shape.Angle % 360 != 0)
        {
            // Saat yönünün tersine (ekranda y aşağı): (x, y) → (x cos + y sin, -x sin + y cos)
            double radians = shape.Angle * Math.PI / 180, cos = Math.Cos(radians), sin = Math.Sin(radians);
            unit = unit.Select(p => ((p.X * cos) + (p.Y * sin), (-p.X * sin) + (p.Y * cos))).ToList();
            double extent = unit.Max(p => Math.Max(Math.Abs(p.X), Math.Abs(p.Y)));
            if (extent > 1)
                unit = unit.Select(p => (p.X / extent, p.Y / extent)).ToList(); // kutudan taşmasın
        }

        return unit.Select(p => new PrintedPoint((p.X + 1) / 2 * width, (p.Y + 1) / 2 * height)).ToList();
    }

    private static List<(double, double)> Regular(int count, double radius, double start) =>
        Enumerable.Range(0, count).Select(i => (radius * Math.Cos(start + (2 * Math.PI * i / count)), radius * Math.Sin(start + (2 * Math.PI * i / count)))).ToList();

    private static List<(double, double)> Star(int points)
    {
        var result = new List<(double, double)>(points * 2);
        for (int i = 0; i < points * 2; i++)
        {
            double angle = (-Math.PI / 2) + (Math.PI * i / points);
            double radius = i % 2 == 0 ? 1 : 0.45;
            result.Add((radius * Math.Cos(angle), radius * Math.Sin(angle)));
        }

        return result;
    }

    /// <summary>Yuvarlak köşeli dikdörtgen: köşe yarıçapı gerçek ölçüde (pt) kalsın diye birim kareye ölçeklenir.</summary>
    private static List<(double, double)> Rounded(double width, double height, double radius)
    {
        double rx = Math.Min(radius, width / 2) / (width / 2), ry = Math.Min(radius, height / 2) / (height / 2);
        if (width <= 0 || height <= 0 || rx <= 0 || ry <= 0)
            return [(-1, -1), (1, -1), (1, 1), (-1, 1)];
        var result = new List<(double, double)>();
        (double Cx, double Cy, double Start)[] corners = [(1 - rx, -1 + ry, -Math.PI / 2), (1 - rx, 1 - ry, 0), (-1 + rx, 1 - ry, Math.PI / 2), (-1 + rx, -1 + ry, Math.PI)];
        foreach ((double cx, double cy, double start) in corners)
        {
            for (int i = 0; i <= 8; i++)
            {
                double angle = start + (Math.PI / 2 * i / 8);
                result.Add((cx + (rx * Math.Cos(angle)), cy + (ry * Math.Sin(angle))));
            }
        }

        return result;
    }
}
