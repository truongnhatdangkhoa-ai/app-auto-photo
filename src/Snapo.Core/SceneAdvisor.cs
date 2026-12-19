namespace Snapo.Core;

/// <summary>Gợi ý mức chỉnh nâng cao (0..1) cho một ảnh.</summary>
public sealed record SceneAdvice(double Denoise, double LocalTone, double Dehaze, double SkinSmooth, double NoiseSigma);

/// <summary>Đọc đặc điểm ảnh (nhiễu, sương mù, ngược sáng, có người) để tự đề xuất mức chỉnh phù hợp.</summary>
public static class SceneAdvisor
{
    public static SceneAdvice Analyze(PixelImage img)
    {
        var stats = ImageAnalysis.Analyze(img);
        double sigma = EstimateNoise(img);

        double denoise = Math.Clamp((sigma - 1.8) / 5.0, 0, 1) * 0.85;
        if (stats.MeanLuma < 0.25) denoise = Math.Min(1, denoise + 0.15 * Math.Clamp(sigma / 3.0, 0, 1));

        var (dark, bright, std, darkChannel) = Distribution(img);
        double tone = 0;
        if (dark > 0.15 && bright > 0.05) tone = 0.5;
        if (stats.MeanLuma < 0.30) tone = Math.Max(tone, 0.35);
        if (stats.MeanLuma > 0.70 && bright > 0.25) tone = Math.Max(tone, 0.30);

        double dehaze = (darkChannel > 0.30 && std < 0.22) ? Math.Clamp((darkChannel - 0.25) * 3, 0, 0.7) : 0;
        double skin = stats.SkinFraction > 0.08 ? 0.5 : 0;
        return new SceneAdvice(denoise, tone, dehaze, skin, sigma);
    }

    /// <summary>Ước lượng độ lệch chuẩn của nhiễu (thang 0..255) bằng phương pháp Immerkaer, lấy phân vị thấp để tránh vùng nhiều chi tiết.</summary>
    public static double EstimateNoise(PixelImage img)
    {
        int w = img.Width, h = img.Height;
        if (w < 8 || h < 8) return 0;
        byte[] p = img.Rgba;
        int step = Math.Max(1, (int)Math.Sqrt(w * (long)h / 200_000.0));
        var hist = new long[1100];
        long total = 0;
        for (int y = 1; y < h - 1; y += step)
            for (int x = 1; x < w - 1; x += step)
            {
                int c = L(p, (y * w + x) * 4);
                int conv = L(p, ((y - 1) * w + x - 1) * 4) - 2 * L(p, ((y - 1) * w + x) * 4) + L(p, ((y - 1) * w + x + 1) * 4)
                         - 2 * L(p, (y * w + x - 1) * 4) + 4 * c - 2 * L(p, (y * w + x + 1) * 4)
                         + L(p, ((y + 1) * w + x - 1) * 4) - 2 * L(p, ((y + 1) * w + x) * 4) + L(p, ((y + 1) * w + x + 1) * 4);
                hist[Math.Min(1099, Math.Abs(conv))]++;
                total++;
            }
        long target = (long)(total * 0.35), acc = 0;
        int p35 = 0;
        for (int i = 0; i < hist.Length; i++) { acc += hist[i]; if (acc > target) { p35 = i; break; } }
        return p35 / 2.723;
    }

    static int L(byte[] p, int i) => (299 * p[i] + 587 * p[i + 1] + 114 * p[i + 2]) / 1000;

    static (double dark, double bright, double std, double darkChannel) Distribution(PixelImage img)
    {
        var s = img.Downscale(200);
        int w = s.Width, h = s.Height, n = w * h;
        double sum = 0, sq = 0;
        int dark = 0, bright = 0;
        var dc = new float[n];
        for (int i = 0; i < n; i++)
        {
            int j = i * 4;
            double l = (0.299 * s.Rgba[j] + 0.587 * s.Rgba[j + 1] + 0.114 * s.Rgba[j + 2]) / 255.0;
            sum += l; sq += l * l;
            if (l < 0.18) dark++;
            if (l > 0.82) bright++;
            dc[i] = Math.Min(s.Rgba[j], Math.Min(s.Rgba[j + 1], s.Rgba[j + 2])) / 255f;
        }
        double mean = sum / n, std = Math.Sqrt(Math.Max(sq / n - mean * mean, 0));
        // Dark channel: min cục bộ bán kính 3 rồi lấy trung bình
        const int r = 3;
        double dcSum = 0;
        for (int y = 0; y < h; y++)
            for (int x = 0; x < w; x++)
            {
                float m = 1f;
                for (int yy = Math.Max(0, y - r); yy <= Math.Min(h - 1, y + r); yy++)
                    for (int xx = Math.Max(0, x - r); xx <= Math.Min(w - 1, x + r); xx++)
                        if (dc[yy * w + xx] < m) m = dc[yy * w + xx];
                dcSum += m;
            }
        return ((double)dark / n, (double)bright / n, std, dcSum / n);
    }
}
