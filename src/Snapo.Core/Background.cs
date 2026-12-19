namespace Snapo.Core;

/// <summary>Mặt nạ mờ (alpha) tách chủ thể khỏi nền: 255 = chủ thể, 0 = nền.</summary>
public sealed class AlphaMatte
{
    public int Width { get; }
    public int Height { get; }
    public byte[] Alpha { get; }

    public AlphaMatte(int width, int height, byte[] alpha)
    {
        if (width <= 0 || height <= 0) throw new ArgumentOutOfRangeException(nameof(width));
        if (alpha.Length != width * height) throw new ArgumentException("Độ dài mặt nạ không khớp kích thước", nameof(alpha));
        Width = width; Height = height; Alpha = alpha;
    }
}

/// <summary>Chuẩn bị dữ liệu vào / ra cho mô hình tách nền (kiểu U²-Net, đầu vào 320×320).</summary>
public static class Matting
{
    public const int ModelSize = 320;

    /// <summary>Ảnh → mảng float dạng CHW (3×320×320), chuẩn hoá theo ImageNet.</summary>
    public static float[] ToTensor(PixelImage img)
    {
        int n = ModelSize;
        var small = img.Downscale(n * 3);   // giảm trước bằng trung bình vùng để đỡ răng cưa
        var t = new float[3 * n * n];
        ReadOnlySpan<float> mean = stackalloc float[] { 0.485f, 0.456f, 0.406f };
        ReadOnlySpan<float> std = stackalloc float[] { 0.229f, 0.224f, 0.225f };
        int plane = n * n;
        for (int y = 0; y < n; y++)
        {
            double fy = Math.Clamp((y + 0.5) * small.Height / n - 0.5, 0, small.Height - 1);
            int y0 = (int)fy, y1 = Math.Min(small.Height - 1, y0 + 1); double wy = fy - y0;
            for (int x = 0; x < n; x++)
            {
                double fx = Math.Clamp((x + 0.5) * small.Width / n - 0.5, 0, small.Width - 1);
                int x0 = (int)fx, x1 = Math.Min(small.Width - 1, x0 + 1); double wx = fx - x0;
                for (int c = 0; c < 3; c++)
                {
                    double v = Lerp(Lerp(small.Rgba[(y0 * small.Width + x0) * 4 + c], small.Rgba[(y0 * small.Width + x1) * 4 + c], wx),
                                    Lerp(small.Rgba[(y1 * small.Width + x0) * 4 + c], small.Rgba[(y1 * small.Width + x1) * 4 + c], wx), wy) / 255.0;
                    t[c * plane + y * n + x] = (float)((v - mean[c]) / std[c]);
                }
            }
        }
        return t;
    }

    /// <summary>Kết quả của mô hình (320×320, giá trị 0..1) → mặt nạ 8-bit, kéo giãn cho đủ 0..255.</summary>
    public static AlphaMatte FromModelOutput(float[] output, int size = ModelSize)
    {
        if (output.Length != size * size) throw new ArgumentException("Đầu ra mô hình sai kích thước", nameof(output));
        float lo = float.MaxValue, hi = float.MinValue;
        foreach (var v in output) { if (v < lo) lo = v; if (v > hi) hi = v; }
        float range = Math.Max(1e-6f, hi - lo);
        var a = new byte[output.Length];
        for (int i = 0; i < a.Length; i++) a[i] = (byte)Math.Clamp((int)MathF.Round((output[i] - lo) / range * 255f), 0, 255);
        return new AlphaMatte(size, size, a);
    }

    static double Lerp(double a, double b, double t) => a + (b - a) * t;
}

public enum BackgroundMode { None, Blur, Color, Gradient, Image }

public readonly record struct Rgb(byte R, byte G, byte B);

/// <summary>Cách thay nền: giữ chủ thể (theo mặt nạ), thay phần còn lại.</summary>
public sealed class BackgroundOptions
{
    public AlphaMatte? Matte { get; init; }
    public BackgroundMode Mode { get; init; } = BackgroundMode.None;
    public Rgb Color { get; init; } = new(255, 255, 255);
    /// <summary>Màu thứ hai của nền chuyển sắc (trên → dưới: Color → Color2).</summary>
    public Rgb Color2 { get; init; } = new(255, 255, 255);
    public PixelImage? Image { get; init; }
    /// <summary>Mức mờ của phông (0..1), chỉ dùng cho chế độ Blur.</summary>
    public double Blur { get; init; } = 0.6;
    /// <summary>Độ mềm của viền chủ thể (0..1).</summary>
    public double Softness { get; init; } = 0.3;

    public bool IsActive => Matte != null && Mode != BackgroundMode.None && (Mode != BackgroundMode.Image || Image != null);
}

/// <summary>Thay nền hoặc làm mờ phông bằng mặt nạ chủ thể; viền được căn lại theo ảnh thật.</summary>
public static class Background
{
    public static PixelImage Apply(PixelImage src, BackgroundOptions o)
    {
        if (!o.IsActive) return src;
        int w = src.Width, h = src.Height;
        var alpha = Refine(src, o.Matte!, o.Softness);
        var bg = MakeBackground(src, o);

        var dst = new PixelImage(w, h);
        var s = src.Rgba; var b = bg.Rgba; var d = dst.Rgba;
        Parallel.For(0, h, y =>
        {
            for (int x = 0; x < w; x++)
            {
                int p = y * w + x, i = p * 4;
                float a = alpha[p];
                d[i] = (byte)(s[i] * a + b[i] * (1 - a) + 0.5f);
                d[i + 1] = (byte)(s[i + 1] * a + b[i + 1] * (1 - a) + 0.5f);
                d[i + 2] = (byte)(s[i + 2] * a + b[i + 2] * (1 - a) + 0.5f);
                d[i + 3] = s[i + 3];
            }
        });
        return dst;
    }

    /// <summary>Phóng mặt nạ lên cỡ ảnh, bám theo cạnh thật (guided filter) rồi làm mềm viền. Trả về alpha 0..1.</summary>
    public static float[] Refine(PixelImage img, AlphaMatte m, double softness)
    {
        const int WorkSide = 2000;   // ảnh lớn hơn thì tính ở cỡ này rồi phóng lên, để đỡ tốn bộ nhớ (nhất là trên điện thoại)
        int W = img.Width, H = img.Height;
        if (Math.Max(W, H) <= WorkSide) return RefineAt(img, m, softness);
        var small = img.Downscale(WorkSide);
        var sa = RefineAt(small, m, softness);
        var up = new float[W * H];
        Parallel.For(0, H, y =>
        {
            double fy = Math.Clamp((y + 0.5) * small.Height / H - 0.5, 0, small.Height - 1);
            int y0 = (int)fy, y1 = Math.Min(small.Height - 1, y0 + 1); float wy = (float)(fy - y0);
            for (int x = 0; x < W; x++)
            {
                double fx = Math.Clamp((x + 0.5) * small.Width / W - 0.5, 0, small.Width - 1);
                int x0 = (int)fx, x1 = Math.Min(small.Width - 1, x0 + 1); float wx = (float)(fx - x0);
                float v0 = sa[y0 * small.Width + x0] * (1 - wx) + sa[y0 * small.Width + x1] * wx;
                float v1 = sa[y1 * small.Width + x0] * (1 - wx) + sa[y1 * small.Width + x1] * wx;
                up[y * W + x] = v0 * (1 - wy) + v1 * wy;
            }
        });
        return up;
    }

    static float[] RefineAt(PixelImage img, AlphaMatte m, double softness)
    {
        int w = img.Width, h = img.Height;
        var a = new float[w * h];
        // phóng bằng nội suy song tuyến
        Parallel.For(0, h, y =>
        {
            double fy = Math.Clamp((y + 0.5) * m.Height / h - 0.5, 0, m.Height - 1);
            int y0 = (int)fy, y1 = Math.Min(m.Height - 1, y0 + 1); double wy = fy - y0;
            for (int x = 0; x < w; x++)
            {
                double fx = Math.Clamp((x + 0.5) * m.Width / w - 0.5, 0, m.Width - 1);
                int x0 = (int)fx, x1 = Math.Min(m.Width - 1, x0 + 1); double wx = fx - x0;
                double v0 = m.Alpha[y0 * m.Width + x0] * (1 - wx) + m.Alpha[y0 * m.Width + x1] * wx;
                double v1 = m.Alpha[y1 * m.Width + x0] * (1 - wx) + m.Alpha[y1 * m.Width + x1] * wx;
                a[y * w + x] = (float)((v0 * (1 - wy) + v1 * wy) / 255.0);
            }
        });

        // dẫn đường bằng độ sáng của ảnh để cạnh khớp tóc, vai...
        var guide = new float[w * h];
        for (int i = 0; i < guide.Length; i++)
            guide[i] = (0.299f * img.Rgba[i * 4] + 0.587f * img.Rgba[i * 4 + 1] + 0.114f * img.Rgba[i * 4 + 2]) / 255f;
        int r = Math.Max(3, Math.Max(w, h) / 160);
        var refined = GuidedFilter(guide, a, w, h, r, 2e-3f);

        // tăng độ dứt khoát: 0.15..0.85 → 0..1 rồi làm cong mềm
        for (int i = 0; i < refined.Length; i++)
        {
            float t = Math.Clamp((refined[i] - 0.15f) / 0.7f, 0, 1);
            refined[i] = t * t * (3 - 2 * t);
        }
        int soft = (int)Math.Round(Math.Clamp(softness, 0, 1) * Math.Max(w, h) / 220.0);
        if (soft > 0) refined = BoxFilter(refined, w, h, soft);
        return refined;
    }

    static PixelImage MakeBackground(PixelImage src, BackgroundOptions o)
    {
        int w = src.Width, h = src.Height;
        switch (o.Mode)
        {
            case BackgroundMode.Blur:
            {
                int r = Math.Max(2, (int)(Math.Clamp(o.Blur, 0, 1) * Math.Max(w, h) / 35.0));
                return new PixelImage(w, h, BoxBlur.Apply(src.Rgba, w, h, r, 3));
            }
            case BackgroundMode.Color:
            case BackgroundMode.Gradient:
            {
                var bg = new PixelImage(w, h);
                bool grad = o.Mode == BackgroundMode.Gradient;
                for (int y = 0; y < h; y++)
                {
                    double t = grad ? (double)y / Math.Max(1, h - 1) : 0;
                    byte r = (byte)(o.Color.R + (o.Color2.R - o.Color.R) * t + 0.5);
                    byte g = (byte)(o.Color.G + (o.Color2.G - o.Color.G) * t + 0.5);
                    byte bl = (byte)(o.Color.B + (o.Color2.B - o.Color.B) * t + 0.5);
                    for (int x = 0; x < w; x++) { int i = (y * w + x) * 4; bg.Rgba[i] = r; bg.Rgba[i + 1] = g; bg.Rgba[i + 2] = bl; bg.Rgba[i + 3] = 255; }
                }
                return bg;
            }
            default:
                return CoverFit(o.Image!, w, h);
        }
    }

    /// <summary>Phóng ảnh nền cho phủ kín khung (cắt phần thừa ở giữa).</summary>
    static PixelImage CoverFit(PixelImage img, int w, int h)
    {
        double scale = Math.Max((double)w / img.Width, (double)h / img.Height);
        var work = scale < 1 ? img.Downscale(Math.Max(1, (int)Math.Ceiling(Math.Max(img.Width, img.Height) * scale))) : img;
        double s2 = Math.Max((double)w / work.Width, (double)h / work.Height);
        double cw = w / s2, ch = h / s2, ox = (work.Width - cw) / 2, oy = (work.Height - ch) / 2;
        var dst = new PixelImage(w, h);
        Parallel.For(0, h, y =>
        {
            double fy = Math.Clamp(oy + (y + 0.5) / s2 - 0.5, 0, work.Height - 1);
            int y0 = (int)fy, y1 = Math.Min(work.Height - 1, y0 + 1); double wy = fy - y0;
            for (int x = 0; x < w; x++)
            {
                double fx = Math.Clamp(ox + (x + 0.5) / s2 - 0.5, 0, work.Width - 1);
                int x0 = (int)fx, x1 = Math.Min(work.Width - 1, x0 + 1); double wx = fx - x0;
                int i = (y * w + x) * 4;
                for (int c = 0; c < 3; c++)
                {
                    double v0 = work.Rgba[(y0 * work.Width + x0) * 4 + c] * (1 - wx) + work.Rgba[(y0 * work.Width + x1) * 4 + c] * wx;
                    double v1 = work.Rgba[(y1 * work.Width + x0) * 4 + c] * (1 - wx) + work.Rgba[(y1 * work.Width + x1) * 4 + c] * wx;
                    dst.Rgba[i + c] = (byte)(v0 * (1 - wy) + v1 * wy + 0.5);
                }
                dst.Rgba[i + 3] = 255;
            }
        });
        return dst;
    }

    // ---------- guided filter + box filter (float) ----------
    public static float[] GuidedFilter(float[] guide, float[] p, int w, int h, int r, float eps)
    {
        int n = w * h;
        var meanI = BoxFilter(guide, w, h, r);
        var meanP = BoxFilter(p, w, h, r);
        var ii = new float[n]; var ip = new float[n];
        for (int i = 0; i < n; i++) { ii[i] = guide[i] * guide[i]; ip[i] = guide[i] * p[i]; }
        var corrI = BoxFilter(ii, w, h, r);
        var corrIp = BoxFilter(ip, w, h, r);
        var a = new float[n]; var b = new float[n];
        for (int i = 0; i < n; i++)
        {
            float varI = corrI[i] - meanI[i] * meanI[i];
            float cov = corrIp[i] - meanI[i] * meanP[i];
            a[i] = cov / (varI + eps);
            b[i] = meanP[i] - a[i] * meanI[i];
        }
        var meanA = BoxFilter(a, w, h, r);
        var meanB = BoxFilter(b, w, h, r);
        var q = new float[n];
        for (int i = 0; i < n; i++) q[i] = Math.Clamp(meanA[i] * guide[i] + meanB[i], 0f, 1f);
        return q;
    }

    /// <summary>Lọc trung bình hình vuông bán kính r (biên lấy trung bình phần có thật).</summary>
    public static float[] BoxFilter(float[] src, int w, int h, int r)
    {
        var tmp = new float[w * h];
        var dst = new float[w * h];
        Parallel.For(0, h, y =>
        {
            var row = new double[w + 1];
            for (int x = 0; x < w; x++) row[x + 1] = row[x] + src[y * w + x];
            for (int x = 0; x < w; x++)
            {
                int x0 = Math.Max(0, x - r), x1 = Math.Min(w - 1, x + r);
                tmp[y * w + x] = (float)((row[x1 + 1] - row[x0]) / (x1 - x0 + 1));
            }
        });
        Parallel.For(0, w, x =>
        {
            var col = new double[h + 1];
            for (int y = 0; y < h; y++) col[y + 1] = col[y] + tmp[y * w + x];
            for (int y = 0; y < h; y++)
            {
                int y0 = Math.Max(0, y - r), y1 = Math.Min(h - 1, y + r);
                dst[y * w + x] = (float)((col[y1 + 1] - col[y0]) / (y1 - y0 + 1));
            }
        });
        return dst;
    }
}
