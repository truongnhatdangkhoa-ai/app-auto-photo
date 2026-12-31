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
    /// <summary>Điểm đen / điểm trắng mới (0..1): kéo giãn ảnh phẳng, nhạt.</summary>
    public double Black { get; init; }
    public double White { get; init; } = 1;
    /// <summary>Bù sáng riêng cho khuôn mặt (stop).</summary>
    public double FaceLight { get; init; }
    /// <summary>Làm đậm bầu trời còn màu / mây (0..1).</summary>
    public double Sky { get; init; }
    /// <summary>Nắng ấm ở vùng sáng (0..1).</summary>
    public double WarmLight { get; init; }
    /// <summary>Dồn ánh sáng về chủ thể, rìa ảnh tối nhẹ (0..1).</summary>
    public double Focus { get; init; }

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
            Black = Black * k, White = 1 - (1 - White) * k, FaceLight = FaceLight * k, Sky = Math.Min(1.2, Sky * k), WarmLight = WarmLight * k, Focus = Focus * k,
            FillLight = Math.Min(1, FillLight * k), Denoise = Math.Min(1, Denoise * k), Dehaze = Math.Min(1, Dehaze * k), LocalTone = Math.Min(1, LocalTone * k),
            SkinSmooth = Math.Min(1, SkinSmooth * k), Blemish = Math.Min(1, Blemish * k), Sharpen = Math.Min(1, Sharpen * k),
        };
    }
}

/// <summary>
/// Đọc ảnh rồi lập kế hoạch chỉnh: cảnh gì, có khuôn mặt không, sáng tối ra sao, có mù / nhiễu / ngả màu không.
/// Kế hoạch được <see cref="AutoDevelop"/>, <see cref="FaceRetouch"/> và <see cref="Sharpen"/> thực hiện.
/// </summary>
public static class AutoPro
{
    /// <param name="faces">Khuôn mặt đã tìm thấy; null = chưa tìm (đoán chân dung theo màu da, không làm đẹp da).</param>
    public static AutoPlan Plan(PixelImage img, IReadOnlyList<FaceBox>? faces = null)
    {
        var s = img.Downscale(480);
        var stats = ImageAnalysis.Analyze(s);
        int n = s.Width * s.Height;
        double faceArea = faces?.Sum(f => (double)f.W * f.H) ?? 0;
        bool hasFace = faceArea > 0.0015;

        var skyMask = SkyTool.DetectMask(s, out double skyCover, out _);
        if (faceArea > 0.10) { skyMask = null; skyCover = 0; }   // chụp cận mặt: mảng xanh nhạt phía sau thường là tường, không phải trời
        var raw = new Tones(s);
        bool portrait = faces != null ? faceArea > 0.012 : stats.SkinFraction > 0.10 && stats.SkinFraction >= stats.NatureFraction * 0.4;
        bool lowLight = !hasFace && raw.P(0.5) < 0.16 && raw.P(0.98) < 0.75;
        SceneKind scene = lowLight ? SceneKind.LowLight : portrait ? SceneKind.Portrait
            : stats.NatureFraction > 0.30 || skyCover > 0.12 ? SceneKind.Landscape : SceneKind.General;
        bool outdoor = skyCover > 0.05 || stats.NatureFraction > 0.18;
        bool sunset = stats.WarmBias > 0.15 && stats.MeanSaturation > 0.5;

        var notes = new List<string>
        {
            scene switch
            {
                SceneKind.Portrait => "Cảnh: chân dung", SceneKind.Landscape => "Cảnh: phong cảnh",
                SceneKind.LowLight => "Cảnh: thiếu sáng", _ => "Cảnh: thông thường",
            },
        };

        var (temp, tint) = sunset ? (0, 0) : WhiteBalance(s, skyMask);
        if (scene == SceneKind.Landscape || hasFace) { temp *= 0.5; tint *= 0.5; }   // cảnh vốn có màu riêng (tuyết, chiều xanh, phông màu): chỉ sửa nửa chừng
        if (temp > 0) notes.Add("Cân bằng trắng: ấm lên (ảnh bị ngả lạnh)");
        else if (temp < 0) notes.Add("Cân bằng trắng: mát lại (ảnh bị ngả vàng)");

        double haze = Haze(s);
        double dehaze = lowLight ? 0 : Math.Clamp((haze - 0.10) * 2.6, 0, 0.75) * (portrait ? 0.5 : 1);
        if (dehaze < 0.06) dehaze = 0;
        if (dehaze > 0) notes.Add("Khử lớp mờ đục, ảnh trong hơn");

        // Các số đo sáng tối tính trên ảnh đã cân màu và khử mờ, vì hai bước đó làm đổi độ sáng
        var plan = new AutoPlan(scene, new GradeOptions { Temperature = temp, Tint = tint }, 0, dehaze, 0, 0, 0, 0, notes);
        var prep = temp != 0 || tint != 0 || dehaze > 0 ? AutoDevelop.Apply(s, plan) : s;
        var t = new Tones(prep);

        // ---- điểm đen, điểm trắng ----
        double black = Math.Min(t.P(0.004), hasFace ? 0.07 : 0.12) * 0.75;
        double white = 1 - (1 - Math.Max(t.P(0.996), lowLight ? 0.80 : 0.62)) * 0.80;
        plan = plan with { Black = black, White = white };
        double Now(double x) => new AutoDevelop.ToneCurve(plan).Map((float)x);

        // ---- ngược sáng: phần lớn ảnh tối nhưng có vùng sáng gắt ----
        double p25 = Now(t.P(0.25)), p95 = Now(t.P(0.95)), range = p95 - p25, fill = 0;
        if (p25 < 0.30 && range > 0.38 && Now(t.P(0.98)) > 0.80)
        {
            double depth = Math.Clamp((0.32 - p25) / 0.22, 0, 1), wide = Math.Clamp((range - 0.38) / 0.35, 0, 1);
            fill = Math.Clamp(0.15 + 0.75 * depth * (0.4 + 0.6 * wide), 0, 0.9);
        }
        // mặt đã đủ sáng (nền tối có chủ ý, sân khấu, áo đen): đừng nâng nền lên làm ảnh xám
        var (face, faceHi) = hasFace ? FaceLuma(prep, faces!) : (0, 0);
        if (hasFace) fill *= 1 - AutoDevelop.Smooth(0.30f, 0.46f, (float)Now(face));
        if (!lowLight && Now(t.P(0.12)) < 0.10) fill = Math.Max(fill, 0.28);   // mảng đen lớn: hé một chút cho tóc, áo sẫm còn chi tiết
        if (lowLight) fill *= 0.5;
        bool rich = stats.MeanSaturation > 0.5 && range > 0.5;   // ảnh đã đậm đà sẵn (hoặc đã chỉnh rồi): nhẹ tay
        if (rich) fill *= 0.5;
        if (fill < 0.12) fill = 0; else notes.Add("Bù sáng ngược sáng (nâng vùng tối, giữ bầu trời)");
        plan = plan with { FillLight = fill };

        // ---- phơi sáng: đo tại chủ thể nếu có mặt người ----
        double target = scene switch { SceneKind.Portrait => 0.47, SceneKind.Landscape => 0.45, SceneKind.LowLight => 0.28, _ => 0.47 };
        double Solve(double from, double to)
        {
            from = Math.Clamp(from, 0.03, 0.97);
            return to > from ? Math.Log2(Math.Log(1 - to) / Math.Log(1 - from)) : -Math.Log2(Math.Log(to) / Math.Log(from));
        }
        double ev = Solve(Now(t.P(0.5)), target) * 0.62;
        if (hasFace)
        {
            // mặt trong khoảng 0,58..0,74 là đẹp sẵn; ngoài khoảng đó mới kéo về
            double fn = Now(face), fe = fn < 0.58 ? Solve(fn, 0.57) * 0.62 : fn > 0.74 ? Solve(fn, 0.72) * 0.7 : 0;
            ev = fe == 0 ? Math.Clamp(ev, -0.08, 0.08) : 0.2 * ev + 0.8 * fe;
            if (ev > 0) ev = Math.Min(ev, Math.Max(0, Solve(Now(faceHi), 0.76)));   // mặt có nửa sáng nửa tối: không để nửa sáng bị cháy
        }
        ev = Math.Clamp(ev, -0.55, lowLight ? 0.55 : 0.95);
        if (Math.Abs(ev) < 0.05) ev = 0;
        if (ev > 0) notes.Add("Phơi sáng: sáng thêm"); else if (ev < 0) notes.Add("Phơi sáng: giảm bớt, màu đậm lại");
        plan = plan with { Grade = new GradeOptions { Temperature = temp, Tint = tint, Exposure = ev / 1.5 } };

        double faceLight = 0;
        if (hasFace && Now(face) < 0.56)
        {
            faceLight = Math.Clamp(Math.Min(Solve(Now(face), 0.57) * 0.6, Solve(Now(faceHi), 0.82)), 0, 0.6);
            if (faceLight > 0.08) notes.Add("Làm sáng riêng khuôn mặt"); else faceLight = 0;
        }

        // ---- tương phản, chi tiết, màu ----
        double span = Now(t.P(0.90)) - Now(t.P(0.10));
        double contrast = Math.Clamp((hasFace ? 0.12 : 0.22) + (0.62 - span) * 0.9, 0.05, hasFace ? 0.28 : 0.45);
        if (rich) contrast *= 0.5;
        if (lowLight) contrast = Math.Min(contrast, 0.15);
        if (contrast > 0.12) notes.Add("Tăng tương phản, ảnh có chiều sâu");

        double noise = SceneAdvisor.EstimateNoise(img), seen = noise * Math.Pow(2, 1.0 * fill + Math.Max(0, ev));
        double calm = 1 - 0.7 * AutoDevelop.Smooth(3f, 9f, (float)seen);
        double denoise = Math.Clamp((seen - 4.0) / 14, 0, 0.6);
        if (denoise > 0.05) notes.Add("Giảm nhiễu"); else denoise = 0;

        double clarity = scene switch { SceneKind.Landscape => 0.42, SceneKind.Portrait => 0.18, SceneKind.LowLight => 0.12, _ => 0.32 } * calm * (rich ? 0.6 : 1);
        if (clarity > 0.2) notes.Add("Làm nổi chi tiết, vân bề mặt");
        double vib = scene switch { SceneKind.Landscape => 0.48, SceneKind.Portrait => 0.28, SceneKind.LowLight => 0.18, _ => 0.36 };
        vib *= 1 - AutoDevelop.Smooth(0.42f, 0.70f, (float)stats.MeanSaturation);
        if (vib > 0.08) notes.Add("Màu sinh động hơn");

        double sky = skyCover > 0.04 ? (portrait ? 0.5 : 0.85) : 0;
        if (stats.MeanSaturation > 0.55) sky *= 0.4;
        if (sky > 0) notes.Add("Bầu trời đậm và rõ mây hơn");
        double warm = outdoor && !sunset ? (hasFace ? 0.6 : 1.0) : 0;
        if (stats.WarmBias < -0.12) warm *= 0.3;   // biển, tuyết, chiều xanh: giữ chất lạnh
        if (warm > 0.3) notes.Add("Thêm nắng ấm ở vùng sáng");

        double sharpen = scene switch { SceneKind.Landscape => 0.60, SceneKind.Portrait => 0.42, SceneKind.LowLight => 0.25, _ => 0.55 } * calm;
        notes.Add("Tăng độ nét");
        double skin = hasFace ? 0.8 : 0;
        if (faces != null && faces.Any(f => f.W * img.Width >= 48) && skin > 0) notes.Add("Làm đều màu da, mờ mụn và vết thâm trên mặt");

        return plan with
        {
            Grade = new GradeOptions { Temperature = temp, Tint = tint, Exposure = ev / 1.5, Contrast = contrast, Vibrance = vib, Clarity = clarity },
            FaceLight = faceLight, Denoise = denoise, SkinSmooth = skin, Sharpen = sharpen, Sky = sky, WarmLight = warm, Focus = lowLight ? 0.2 : 0.32,
        };
    }

    /// <summary>
    /// Ước lượng ngả màu. Chỉ tin các điểm sáng gần trắng / xám (áo trắng, tường, mây): trung bình cả ảnh thì cỏ xanh, da người
    /// hay đất nâu sẽ bị hiểu nhầm là ngả màu và vật trắng bị nhuộm hồng.
    /// </summary>
    public static (double temperature, double tint) WhiteBalance(PixelImage s, byte[]? skip = null)
    {
        byte[] p = s.Rgba; int n = s.Width * s.Height;
        double r = 0, g = 0, b = 0, mr = 0, mb = 0, w = 0; int mid = 0;
        for (int i = 0; i < n; i++)
        {
            if (skip != null && skip[i] > 60) continue;   // trời xanh nhạt không phải là ngả màu
            int j = i * 4; int R = p[j], G = p[j + 1], B = p[j + 2], mx = Math.Max(R, Math.Max(G, B)), mn = Math.Min(R, Math.Min(G, B));
            if (mx < 60 || mx > 250) continue;
            double sat = (mx - mn) / (double)mx;
            if (sat > 0.28) continue;
            mr += R; mb += B; mid++;
            if (mx < 135) continue;
            double k = 1 - sat / 0.28; r += R * k; g += G * k; b += B * k; w += k;
        }
        if (w < n * 0.02 || mid < n * 0.05) return (0, 0);
        double cast = (b - r) / (b + r), castMid = (mb - mr) / (mb + mr);
        // vùng sáng và vùng giữa phải cùng ngả một hướng thì mới là lỗi máy ảnh
        double temp = Math.Sign(cast) == Math.Sign(castMid) ? cast / 0.22 : 0;
        double tint = (1 - (r + b) / 2 / g) / 0.19;
        temp = Math.Clamp(temp * 0.6, -0.30, 0.35); tint = Math.Clamp(tint * 0.5, -0.15, 0.15);
        if (Math.Abs(temp) < 0.05) temp = 0;
        if (Math.Abs(tint) < 0.05) tint = 0;
        return (temp, tint);
    }

    /// <summary>Độ mờ đục 0..1: phần sáng trắng phủ lên cả những chỗ đáng lẽ phải tối.</summary>
    static double Haze(PixelImage s)
    {
        int w = s.Width, h = s.Height; var d = new float[w * h];
        for (int i = 0; i < d.Length; i++) d[i] = Math.Min(s.Rgba[i * 4], Math.Min(s.Rgba[i * 4 + 1], s.Rgba[i * 4 + 2])) / 255f;
        d = AutoDevelop.MinFilter(d, w, h, Math.Max(2, Math.Max(w, h) / 60));
        Array.Sort(d);
        return d[(int)(d.Length * 0.30)] * 0.6 + d[(int)(d.Length * 0.08)] * 0.8;
    }

    /// <summary>Độ sáng tiêu biểu của mặt và của phần được chiếu sáng nhất trên mặt.</summary>
    static (double mid, double high) FaceLuma(PixelImage s, IReadOnlyList<FaceBox> faces)
    {
        // các mặt lớn quyết định; người đi đường ở xa không kéo lệch phơi sáng
        double max = faces.Max(f => f.W * f.H), sum = 0, high = 0, w = 0;
        foreach (var f in faces.Where(f => f.W * f.H > max * 0.3))
        {
            var v = new List<double>();
            int x0 = Math.Clamp((int)((f.X + f.W * 0.2) * s.Width), 0, s.Width - 1), x1 = Math.Clamp((int)((f.X + f.W * 0.8) * s.Width), x0 + 1, s.Width);
            int y0 = Math.Clamp((int)((f.Y + f.H * 0.25) * s.Height), 0, s.Height - 1), y1 = Math.Clamp((int)((f.Y + f.H * 0.85) * s.Height), y0 + 1, s.Height);
            for (int y = y0; y < y1; y++) for (int x = x0; x < x1; x++)
            {
                int j = (y * s.Width + x) * 4;
                v.Add((0.299 * s.Rgba[j] + 0.587 * s.Rgba[j + 1] + 0.114 * s.Rgba[j + 2]) / 255);
            }
            v.Sort(); double a = f.W * f.H; sum += v[(int)(v.Count * 0.6)] * a; high += v[(int)(v.Count * 0.9)] * a; w += a;
        }
        return (sum / w, high / w);
    }

    sealed class Tones
    {
        readonly int[] _h = new int[256]; readonly int _n;
        public Tones(PixelImage s)
        {
            _n = s.Width * s.Height;
            for (int i = 0; i < _n; i++) { int j = i * 4; _h[(299 * s.Rgba[j] + 587 * s.Rgba[j + 1] + 114 * s.Rgba[j + 2]) / 1000]++; }
        }
        public double P(double q)
        {
            long acc = 0, target = (long)(q * _n);
            for (int v = 0; v < 256; v++) { acc += _h[v]; if (acc >= target && acc > 0) return v / 255.0; }
            return 1;
        }
    }
}
