namespace Snapo.Core;

public static class Cropper
{
    /// <summary>
    /// Cắt ảnh theo tỉ lệ rộng/cao (ví dụ 1.0 = vuông, 0.8 = 4:5, 1.777 = 16:9), lấy khung lớn nhất có thể.
    /// smart = đặt khung vào vùng nhiều chi tiết / màu sắc (chủ thể), nếu không thì cắt giữa.
    /// </summary>
    public static PixelImage ToAspect(PixelImage src, double aspect, bool smart)
    {
        ArgumentNullException.ThrowIfNull(src);
        if (aspect <= 0.05 || aspect > 20) return src;
        int w = src.Width, h = src.Height;
        double current = (double)w / h;
        if (Math.Abs(current - aspect) < 0.005) return src;

        int cw, ch;
        if (current > aspect) { ch = h; cw = Math.Max(1, (int)Math.Round(h * aspect)); }
        else { cw = w; ch = Math.Max(1, (int)Math.Round(w / aspect)); }

        int x = (w - cw) / 2, y = (h - ch) / 2;
        if (smart && (cw < w || ch < h))
        {
            var energy = Energy(src, out int ew, out int eh);
            if (cw < w)
            {
                var col = new double[ew];
                for (int yy = 0; yy < eh; yy++) for (int xx = 0; xx < ew; xx++) col[xx] += energy[yy * ew + xx];
                x = BestWindow(col, (int)Math.Round((double)cw * ew / w), w, cw, ew);
            }
            else
            {
                var row = new double[eh];
                for (int yy = 0; yy < eh; yy++) for (int xx = 0; xx < ew; xx++) row[yy] += energy[yy * ew + xx];
                y = BestWindow(row, (int)Math.Round((double)ch * eh / h), h, ch, eh);
            }
        }
        return src.Crop(x, y, cw, ch);
    }

    // Chọn vị trí cửa sổ có tổng năng lượng lớn nhất, ưu tiên nhẹ về phía giữa
    static int BestWindow(double[] profile, int windowSmall, int fullSize, int windowFull, int smallSize)
    {
        windowSmall = Math.Clamp(windowSmall, 1, smallSize);
        var prefix = new double[smallSize + 1];
        for (int i = 0; i < smallSize; i++) prefix[i + 1] = prefix[i] + profile[i];
        double total = prefix[smallSize] / Math.Max(1, smallSize) * windowSmall;
        int bestPos = (smallSize - windowSmall) / 2;
        double best = double.MinValue;
        for (int p = 0; p + windowSmall <= smallSize; p++)
        {
            double e = prefix[p + windowSmall] - prefix[p];
            double centerDist = Math.Abs(p + windowSmall / 2.0 - smallSize / 2.0) / (smallSize / 2.0);
            double score = e - 0.25 * total * centerDist;
            if (score > best) { best = score; bestPos = p; }
        }
        int pos = (int)Math.Round((double)bestPos * fullSize / smallSize);
        return Math.Clamp(pos, 0, fullSize - windowFull);
    }

    // Bản đồ "thu hút": độ lớn đạo hàm + độ bão hòa màu, ở độ phân giải thấp
    static float[] Energy(PixelImage src, out int w, out int h)
    {
        var s = src.Downscale(160);
        w = s.Width; h = s.Height;
        var e = new float[w * h];
        byte[] p = s.Rgba;
        for (int y = 1; y < h - 1; y++)
            for (int x = 1; x < w - 1; x++)
            {
                int i = (y * w + x) * 4;
                float l = 0.299f * p[i] + 0.587f * p[i + 1] + 0.114f * p[i + 2];
                float lx = 0.299f * p[i + 4] + 0.587f * p[i + 5] + 0.114f * p[i + 6];
                float ly = 0.299f * p[i + w * 4] + 0.587f * p[i + w * 4 + 1] + 0.114f * p[i + w * 4 + 2];
                int mx = Math.Max(p[i], Math.Max(p[i + 1], p[i + 2])), mn = Math.Min(p[i], Math.Min(p[i + 1], p[i + 2]));
                e[y * w + x] = MathF.Abs(lx - l) + MathF.Abs(ly - l) + 0.35f * (mx - mn);
            }
        return e;
    }
}
