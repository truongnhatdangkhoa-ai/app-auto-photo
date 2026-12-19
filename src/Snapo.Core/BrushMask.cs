namespace Snapo.Core;

/// <summary>Một nét cọ: các điểm theo toạ độ chuẩn hoá (0..1 theo bề rộng/cao ảnh), bán kính theo tỉ lệ cạnh dài của ảnh.</summary>
public sealed record BrushStroke(IReadOnlyList<(double U, double V)> Points, double Radius);

public static class BrushMask
{
    /// <summary>Vẽ các nét cọ thành mặt nạ w*h (255 = vùng cần xoá). Dùng được cho mọi kích thước ảnh.</summary>
    public static byte[] Build(IReadOnlyList<BrushStroke> strokes, int w, int h)
    {
        var mask = new byte[w * h];
        double side = Math.Max(w, h);
        foreach (var s in strokes)
        {
            double r = Math.Max(1.0, s.Radius * side);
            for (int i = 0; i < s.Points.Count; i++)
            {
                var (u, v) = s.Points[i];
                double x = u * w, y = v * h;
                Stamp(mask, w, h, x, y, r);
                if (i == 0) continue;
                var (pu, pv) = s.Points[i - 1];
                double px = pu * w, py = pv * h;
                double dist = Math.Sqrt((x - px) * (x - px) + (y - py) * (y - py));
                int steps = (int)(dist / Math.Max(1.0, r * 0.5));
                for (int k = 1; k < steps; k++)
                {
                    double t = (double)k / steps;
                    Stamp(mask, w, h, px + (x - px) * t, py + (y - py) * t, r);
                }
            }
        }
        return mask;
    }

    static void Stamp(byte[] mask, int w, int h, double cx, double cy, double r)
    {
        int x0 = Math.Max(0, (int)Math.Floor(cx - r)), x1 = Math.Min(w - 1, (int)Math.Ceiling(cx + r));
        int y0 = Math.Max(0, (int)Math.Floor(cy - r)), y1 = Math.Min(h - 1, (int)Math.Ceiling(cy + r));
        double r2 = r * r;
        for (int y = y0; y <= y1; y++)
            for (int x = x0; x <= x1; x++)
            {
                double dx = x + 0.5 - cx, dy = y + 0.5 - cy;
                if (dx * dx + dy * dy <= r2) mask[y * w + x] = 255;
            }
    }
}
