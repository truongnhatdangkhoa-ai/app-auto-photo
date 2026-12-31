namespace Snapo.Core;

/// <summary>Số liệu thống kê nhanh của một ảnh.</summary>
public sealed record ImageStats(
    double MeanLuma,
    double MeanSaturation,
    double SkinFraction,
    double NatureFraction,
    double DarkFraction,
    double WarmBias,
    double MeanR,
    double MeanG,
    double MeanB,
    double LowPercentile,
    double HighPercentile);

/// <summary>Phép sửa tự động: kéo giãn mức sáng, gamma và cân bằng trắng nhẹ.</summary>
public sealed record AutoCorrection(double Low, double High, double Gamma, double GainR, double GainG, double GainB)
{
    public static AutoCorrection Identity { get; } = new(0, 1, 1, 1, 1, 1);

    public static AutoCorrection FromStats(ImageStats s)
    {
        // Kéo giãn nhưng không quá tay với ảnh vốn mờ sương
        double lo = Math.Min(s.LowPercentile, 0.25) * 0.9;
        double hi = 1 - (1 - Math.Max(s.HighPercentile, 0.55)) * 0.9;
        if (hi - lo < 0.3) { lo = 0; hi = 1; }

        double mean = Math.Clamp((s.MeanLuma - lo) / (hi - lo), 0.05, 0.95);
        double gamma = Math.Log(0.46) / Math.Log(mean);
        gamma = Math.Clamp(gamma, 0.6, 1.4);
        gamma = 1 + (gamma - 1) * 0.75;

        // Gray-world mềm: chỉ chỉnh nhẹ để không phá màu hoàng hôn
        double mg = Math.Max(s.MeanG, 1e-3);
        double gr = 1 + (mg / Math.Max(s.MeanR, 1e-3) - 1) * 0.5;
        double gb = 1 + (mg / Math.Max(s.MeanB, 1e-3) - 1) * 0.5;
        gr = Math.Clamp(gr, 0.94, 1.06);
        gb = Math.Clamp(gb, 0.94, 1.06);

        return new AutoCorrection(lo, hi, gamma, gr, 1, gb);
    }

    /// <summary>Như FromStats nhưng cân màu theo các điểm sáng gần trắng, để vật trắng giữa nền cỏ không bị nhuộm hồng.</summary>
    public static AutoCorrection For(PixelImage img, ImageStats s)
    {
        var (temp, tint) = AutoPro.WhiteBalance(img.Downscale(320));
        var (r, g, b) = AutoDevelop.WhiteGains(temp * 0.6, tint * 0.6);
        return FromStats(s) with { GainR = r, GainG = g, GainB = b };
    }

    /// <summary>Bảng tra 256 giá trị cho từng kênh R, G, B (kết quả 0..1).</summary>
    public float[][] BuildLuts()
    {
        double[] gains = { GainR, GainG, GainB };
        var luts = new float[3][];
        for (int c = 0; c < 3; c++)
        {
            var lut = new float[256];
            for (int i = 0; i < 256; i++)
            {
                double v = i / 255.0 * gains[c];
                v = (v - Low) / Math.Max(High - Low, 1e-3);
                v = Math.Clamp(v, 0, 1);
                lut[i] = (float)Math.Pow(v, Gamma);
            }
            luts[c] = lut;
        }
        return luts;
    }
}

public static class ImageAnalysis
{
    /// <summary>Phân tích ảnh bằng cách lấy mẫu thưa (tối đa khoảng 300 nghìn điểm).</summary>
    public static ImageStats Analyze(PixelImage img)
    {
        int total = img.Width * img.Height;
        int step = Math.Max(1, (int)Math.Sqrt(total / 300_000.0));
        var hist = new long[256];
        double sumL = 0, sumS = 0, sumR = 0, sumG = 0, sumB = 0, warm = 0;
        long n = 0, skin = 0, nature = 0, dark = 0;
        byte[] p = img.Rgba;

        for (int y = 0; y < img.Height; y += step)
        {
            int row = y * img.Width * 4;
            for (int x = 0; x < img.Width; x += step)
            {
                int i = row + x * 4;
                int r = p[i], g = p[i + 1], b = p[i + 2];
                double l = (0.299 * r + 0.587 * g + 0.114 * b) / 255.0;
                int mx = Math.Max(r, Math.Max(g, b)), mn = Math.Min(r, Math.Min(g, b));
                double sat = mx > 0 ? (mx - mn) / (double)mx : 0;

                hist[(int)Math.Round(l * 255)]++;
                sumL += l; sumS += sat; sumR += r; sumG += g; sumB += b;
                warm += (r - b) / 255.0;
                if (l < 0.2) dark++;
                // Quy tắc màu da đơn giản
                if (r > 95 && g > 40 && b > 20 && r > g && r > b && r - Math.Min(g, b) > 15 && Math.Abs(r - g) > 15 && mx - mn > 15 && l > 0.2)
                    skin++;
                // Xanh lá / xanh trời có độ bão hòa đủ lớn
                if (sat > 0.22 && ((g >= r && g >= b) || (b > r && b >= g)) && l > 0.15)
                    nature++;
                n++;
            }
        }

        double lowP = Percentile(hist, n, 0.005);
        double highP = Percentile(hist, n, 0.995);
        return new ImageStats(
            sumL / n, sumS / n, (double)skin / n, (double)nature / n, (double)dark / n, warm / n,
            sumR / n / 255.0, sumG / n / 255.0, sumB / n / 255.0, lowP, highP);
    }

    static double Percentile(long[] hist, long n, double q)
    {
        long target = (long)(n * q), acc = 0;
        for (int i = 0; i < 256; i++)
        {
            acc += hist[i];
            if (acc > target) return i / 255.0;
        }
        return 1.0;
    }
}
