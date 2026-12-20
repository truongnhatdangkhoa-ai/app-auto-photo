namespace Snapo.Core;

public enum SceneKind { General, Portrait, Landscape, LowLight }

/// <summary>Kế hoạch chỉnh tự động cho một ảnh: mọi mức đều 0..1 (riêng Grade theo thang -1..1).</summary>
public sealed record AutoPlan(
    SceneKind Scene,
    GradeOptions Grade,
    double Denoise,
    double Dehaze,
    double LocalTone,
    double SkinSmooth,
    double Blemish,
    double Sharpen,
    IReadOnlyList<string> Notes)
{
    /// <summary>Mức bù sáng cục bộ cho ảnh ngược sáng (0..1).</summary>
    public double FillLight { get; init; }

    public AutoPlan Scaled(double k)
    {
        k = Math.Clamp(k, 0, 1.5);
        static double C(double v) => Math.Clamp(v, -1, 1);
        var g = Grade;
        return this with
        {
            Grade = new GradeOptions
            {
                Exposure = C(g.Exposure * k), Contrast = C(g.Contrast * k), Highlights = C(g.Highlights * k), Shadows = C(g.Shadows * k),
                Temperature = C(g.Temperature * k), Tint = C(g.Tint * k), Saturation = C(g.Saturation * k), Vibrance = C(g.Vibrance * k), Clarity = C(g.Clarity * k),
            },
            FillLight = Math.Min(1, FillLight * k), Denoise = Math.Min(1, Denoise * k), Dehaze = Math.Min(1, Dehaze * k), LocalTone = Math.Min(1, LocalTone * k),
            SkinSmooth = Math.Min(1, SkinSmooth * k), Blemish = Math.Min(1, Blemish * k), Sharpen = Math.Min(1, Sharpen * k),
        };
    }
}

/// <summary>
/// Tự chỉnh ảnh như một người chụp ảnh chuyên nghiệp: đọc cảnh (chân dung / phong cảnh / thiếu sáng),
/// cân bằng trắng, phơi sáng về mức dễ nhìn, cứu vùng cháy sáng và bóng tối, tăng tương phản, màu, độ nét,
/// và làm da khi có người. Mức chỉnh luôn có giới hạn để ảnh không bị "quá tay".
/// </summary>
public static class AutoPro
{
    public static AutoPlan Plan(PixelImage img)
    {
        var s = img.Downscale(480);
        var stats = ImageAnalysis.Analyze(s);
        int n = s.Width * s.Height;

        // ---- biểu đồ độ sáng ----
        var hist = new int[256];
        for (int i = 0; i < n; i++)
        {
            int j = i * 4;
            hist[(299 * s.Rgba[j] + 587 * s.Rgba[j + 1] + 114 * s.Rgba[j + 2]) / 1000]++;
        }
        double P(double q)
        {
            long target = (long)(q * n), acc = 0;
            for (int v = 0; v < 256; v++) { acc += hist[v]; if (acc >= target) return v / 255.0; }
            return 1;
        }
        double p02 = P(0.02), p05 = P(0.05), p25 = P(0.25), p50 = P(0.50), p95 = P(0.95), p98 = P(0.98), p995 = P(0.995);
        long clipHi = 0, clipLo = 0;
        for (int v = 250; v < 256; v++) clipHi += hist[v];
        for (int v = 0; v < 6; v++) clipLo += hist[v];
        double clippedHi = (double)clipHi / n, clippedLo = (double)clipLo / n;

        // ---- nhận diện cảnh ----
        bool portrait = stats.SkinFraction > 0.10 && stats.SkinFraction >= stats.NatureFraction * 0.4;
        bool lowLight = p50 < 0.16 && p98 < 0.75;
        SceneKind scene = lowLight ? SceneKind.LowLight
            : portrait ? SceneKind.Portrait
            : (stats.NatureFraction > 0.30 ? SceneKind.Landscape : SceneKind.General);
        bool sunset = stats.WarmBias > 0.15 && stats.MeanSaturation > 0.5;

        var notes = new List<string>();
        notes.Add(scene switch
        {
            SceneKind.Portrait => "Cảnh: chân dung",
            SceneKind.Landscape => "Cảnh: phong cảnh",
            SceneKind.LowLight => "Cảnh: thiếu sáng",
            _ => "Cảnh: thông thường",
        });

        // ---- cân bằng trắng (gray-world trên các điểm gần trung tính, có giới hạn) ----
        double sr = 0, sg = 0, sb = 0, hr = 0, hb = 0; int cnt = 0, hcnt = 0;
        for (int i = 0; i < n; i++)
        {
            int j = i * 4; int r = s.Rgba[j], g = s.Rgba[j + 1], b = s.Rgba[j + 2];
            int mx = Math.Max(r, Math.Max(g, b)), mn = Math.Min(r, Math.Min(g, b));
            double l = (0.299 * r + 0.587 * g + 0.114 * b) / 255.0;
            double sat = mx == 0 ? 0 : (mx - mn) / (double)mx;
            if (l > 0.12 && l < 0.92 && sat < 0.45) { sr += r; sg += g; sb += b; cnt++; }
            if (l > 0.60 && l < 0.92 && sat < 0.30) { hr += r; hb += b; hcnt++; }
        }
        double temp = 0, tint = 0;
        if (cnt > n * 0.12 && !sunset && clippedHi < 0.05)
        {
            sr /= cnt; sg /= cnt; sb /= cnt;
            temp = (sb - sr) / (0.22 * (sb + sr + 1e-6));
            double m = (sr + sb) / 2;
            tint = (1 - m / Math.Max(sg, 1e-6)) / 0.14;
            double damp = scene == SceneKind.Landscape ? 0.4 : 0.5;   // cây cỏ / trời làm gray-world dễ lệch
            double capT = portrait ? 0.25 : 0.35, capTint = scene == SceneKind.Landscape ? 0.10 : 0.2;
            // chỉ tin khi các vùng sáng gần trắng cũng ngả về cùng hướng (ảnh thật sự bị ngả màu, không phải cảnh có màu chủ đạo)
            if (hcnt > n * 0.02)
            {
                double hDir = (hb - hr) / Math.Max(1, hb + hr);
                if (Math.Sign(hDir) != Math.Sign(temp) || Math.Abs(hDir) < 0.01) { temp = 0; tint = 0; }
            }
            temp = Math.Clamp(temp * damp, -capT, capT);
            tint = Math.Clamp(tint * damp, -capTint, capTint);
            if (Math.Abs(temp) < 0.04) temp = 0;
            if (Math.Abs(tint) < 0.04) tint = 0;
            if (temp > 0) notes.Add("Cân bằng trắng: ấm lên (ảnh bị ngả lạnh)");
            else if (temp < 0) notes.Add("Cân bằng trắng: mát lại (ảnh bị ngả vàng)");
        }

        // ---- phơi sáng ----
        double target = scene switch { SceneKind.Portrait => 0.47, SceneKind.Landscape => 0.43, SceneKind.LowLight => 0.25, _ => 0.45 };
        double exposure = 0;
        double mid = Math.Max(p50, 0.02);
        if (Math.Abs(mid - target) > 0.04)
        {
            exposure = Math.Log2(target / mid) / 1.5 * 0.75;
            double lim = scene == SceneKind.LowLight ? 0.3 : 0.6;
            exposure = Math.Clamp(exposure, -lim, lim);
            // không đẩy sáng nếu vùng sáng đã sát trần
            if (exposure > 0)
            {
                double maxMul = 1.0 / Math.Max(p995, 0.2);
                exposure = Math.Min(exposure, Math.Max(0, Math.Log2(maxMul * 1.08) / 1.5));
            }
            if (exposure > 0.04) notes.Add("Phơi sáng: sáng thêm");
            else if (exposure < -0.04) notes.Add("Phơi sáng: giảm bớt cháy sáng");
            else exposure = 0;
        }

        // ---- ngược sáng: phần lớn ảnh tối nhưng vẫn có vùng sáng gắt (bầu trời, cửa sổ) ----
        // Phơi sáng chung bị chặn vì vùng sáng đã sát trần, nên dùng bù sáng cục bộ chỉ nâng vùng tối.
        double fill = 0;
        double dynRange = p95 - p25;
        if (p25 < 0.28 && dynRange > 0.38 && (p98 > 0.85 || clippedHi > 0.01))
        {
            double depth = Math.Clamp((0.30 - p25) / 0.22, 0, 1);       // vùng tối sâu đến đâu
            double range = Math.Clamp((dynRange - 0.38) / 0.35, 0, 1);  // chênh sáng tối lớn đến đâu
            fill = Math.Clamp(0.25 + 0.75 * depth * (0.4 + 0.6 * range), 0, 0.95);
            if (scene == SceneKind.LowLight) fill *= 0.5;
            if (fill > 0.12) notes.Add("Bù sáng ngược sáng (nâng vùng tối, giữ bầu trời)");
            else fill = 0;
        }

        // ---- vùng sáng / tối ----
        double lo = p05 * Math.Pow(2, exposure * 1.5), hi = Math.Min(1, p95 * Math.Pow(2, exposure * 1.5));
        double shadows = lo < 0.09 ? Math.Clamp((0.10 - lo) * 5, 0, 0.55) : 0;
        if (scene == SceneKind.LowLight) shadows *= 0.5;
        shadows *= 1 - 0.55 * fill;   // bù sáng cục bộ đã làm phần việc này, nâng phẳng thêm sẽ làm ảnh xám
        double highlights = (clippedHi > 0.015 || hi > 0.95) ? -Math.Clamp(Math.Max(clippedHi * 8, (hi - 0.93) * 6), 0, 0.55) : 0;
        highlights *= 1 - 0.5 * fill;  // vùng đã cháy thì không cứu được, kéo xuống chỉ làm trời xám
        if (shadows > 0.05) notes.Add("Kéo sáng vùng tối");
        if (highlights < -0.05) notes.Add("Giữ chi tiết vùng sáng");

        // ---- tương phản ----
        double span = Math.Max(0.05, (p98 - p02) * Math.Pow(2, exposure * 1.5));
        double wantSpan = scene == SceneKind.Portrait ? 0.78 : 0.88;
        double contrast = Math.Clamp((wantSpan / span - 1) / 0.85, -0.08, scene == SceneKind.Portrait ? 0.28 : 0.4) * 0.8;
        if (scene == SceneKind.LowLight) contrast = Math.Min(contrast, 0.1);
        if (contrast > 0.05) notes.Add("Tăng tương phản");
        else if (contrast < 0.01) contrast = 0;

        // ---- màu và độ đanh ----
        double vib = scene switch { SceneKind.Landscape => 0.32, SceneKind.Portrait => 0.10, SceneKind.LowLight => 0.12, _ => 0.2 };
        double sat2 = scene == SceneKind.Landscape && !sunset ? 0.06 : 0;
        if (stats.MeanSaturation > 0.50) { vib *= 0.3; sat2 = 0; }
        else if (stats.MeanSaturation < 0.12 && scene != SceneKind.Portrait) vib *= 1.2;
        double clarity = scene switch { SceneKind.Landscape => 0.14, SceneKind.Portrait => 0.05, SceneKind.LowLight => 0.1, _ => 0.18 };
        if (vib > 0.08) notes.Add("Màu sinh động hơn");

        // ---- nhiễu, sương mù, HDR nhẹ (dùng bộ đọc cảnh có sẵn) ----
        var advice = SceneAdvisor.Analyze(img);
        double denoise = advice.Denoise;
        if (scene == SceneKind.LowLight) denoise = Math.Max(denoise, 0.35);
        if (denoise > 0.1) notes.Add("Giảm nhiễu");
        double dehaze = advice.Dehaze;
        if (dehaze > 0.1) notes.Add("Khử sương mù");
        double tone = advice.LocalTone;
        if (clippedHi > 0.03 && lo < 0.1) tone = Math.Max(tone, 0.4);
        tone *= 1 - 0.75 * fill;       // HDR chung làm tối vùng sáng nên bầu trời bị xám; bù sáng cục bộ thay thế

        // ---- độ nét: giảm khi ảnh nhiễu để không khuếch đại nhiễu ----
        double sharpen = scene switch { SceneKind.Landscape => 0.45, SceneKind.Portrait => 0.28, SceneKind.LowLight => 0.2, _ => 0.38 };
        if (advice.NoiseSigma > 3.5) sharpen *= Math.Clamp(1.4 - advice.NoiseSigma / 8.0, 0.3, 1);
        notes.Add("Tăng độ nét");

        // ---- da ----
        double skin = 0, blemish = 0;
        if (portrait)
        {
            skin = 0.35; blemish = 0.4;
            notes.Add("Làm mịn da, xóa mụn nhỏ");
        }

        var grade = new GradeOptions
        {
            Exposure = exposure, Contrast = contrast, Highlights = highlights, Shadows = shadows,
            Temperature = temp, Tint = tint, Saturation = sat2, Vibrance = vib, Clarity = clarity,
        };
        _ = clippedLo;
        // vùng tối được nâng sẽ lộ nhiễu: tăng giảm nhiễu tương ứng
        if (fill > 0) denoise = Math.Max(denoise, 0.15 + 0.3 * fill);
        return new AutoPlan(scene, grade, denoise, dehaze, tone, skin, blemish, sharpen, notes) { FillLight = fill };
    }
}
