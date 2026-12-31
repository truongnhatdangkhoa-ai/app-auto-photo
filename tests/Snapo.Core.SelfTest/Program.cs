using System.Diagnostics;
using Snapo.Core;

// Công cụ kiểm tra tự động cho Snapo.Core (không cần gói NuGet nào).
//   dotnet run --project tests/Snapo.Core.SelfTest                       -> chạy toàn bộ kiểm tra
//   dotnet run --project tests/Snapo.Core.SelfTest -- process in.rgba W H look intensity out.rgba [dehaze] [sky:none|enhance|replace] [ref.rgba RW RH]
if (args.Length > 0 && args[0] == "process") return RawTool.Run(args);
if (args.Length > 0 && args[0] == "bench")
{
    // bench in.rgba W H [full]: đo thời gian và RAM đỉnh của chuỗi xử lý (một tiến trình mỗi cỡ ảnh để RAM đo đúng)
    var bsrc = new PixelImage(int.Parse(args[2]), int.Parse(args[3]), File.ReadAllBytes(args[1]));
    var badv = new AdvancedOptions { AutoEnhance = true, Denoise = 0.4, Sharpen = 0.4, Dehaze = 0.3, LocalTone = 0.3, SkinSmooth = args.Length > 4 ? 0.4 : 0 };
    var bw = Stopwatch.StartNew();
    var bout = Pipeline.Run(bsrc, Looks.Auto, new ProcessOptions { Intensity = 1.0 }, badv);
    long ms = bw.ElapsedMilliseconds;
    var proc = Process.GetCurrentProcess();
    Console.WriteLine($"{bsrc.Width}x{bsrc.Height}: {ms} ms, RAM đỉnh {proc.PeakWorkingSet64 / 1048576} MB, GC gen2={GC.CollectionCount(2)}, tổng cấp phát {GC.GetTotalAllocatedBytes() / 1048576} MB");
    return bout.Width == bsrc.Width ? 0 : 1;
}
if (args.Length > 0 && args[0] == "inpaint")
{
    // inpaint in.rgba W H out.rgba x0 y0 x1 y1 [ellipse]: xóa một hình chữ nhật / elip bằng PatchInpaint
    int iw = int.Parse(args[2]), ih = int.Parse(args[3]);
    var isrc = new PixelImage(iw, ih, File.ReadAllBytes(args[1]));
    int ax0 = int.Parse(args[5]), ay0 = int.Parse(args[6]), ax1 = int.Parse(args[7]), ay1 = int.Parse(args[8]);
    bool ell = args.Length > 9;
    var im = new byte[iw * ih];
    for (int y = ay0; y <= ay1; y++) for (int x = ax0; x <= ax1; x++)
    {
        if (ell) { double ex = (x - (ax0 + ax1) / 2.0) / ((ax1 - ax0) / 2.0), ey = (y - (ay0 + ay1) / 2.0) / ((ay1 - ay0) / 2.0); if (ex * ex + ey * ey > 1) continue; }
        im[y * iw + x] = 255;
    }
    var swp = Stopwatch.StartNew();
    var outp = PatchInpaint.Remove(isrc, im);
    Console.WriteLine($"PatchInpaint {iw}x{ih}: {swp.ElapsedMilliseconds} ms");
    File.WriteAllBytes(args[4], outp.Rgba);
    File.WriteAllBytes(args[4] + ".simple", Inpaint.Remove(isrc, im).Rgba);
    return 0;
}
if (args.Length > 0 && args[0] == "autopro")
{
    // autopro in.rgba W H out.rgba [strength]: chạy chế độ tự động chuyên nghiệp, in ra các việc đã làm
    var src0 = new PixelImage(int.Parse(args[2]), int.Parse(args[3]), File.ReadAllBytes(args[1]));
    double k = args.Length > 5 ? double.Parse(args[5], System.Globalization.CultureInfo.InvariantCulture) : 1;
    var plan0 = AutoPro.Plan(src0);
    Console.WriteLine(string.Join("; ", plan0.Notes) + $" | E={plan0.Grade.Exposure:F2} C={plan0.Grade.Contrast:F2} Sh={plan0.Grade.Shadows:F2} Hi={plan0.Grade.Highlights:F2} T={plan0.Grade.Temperature:F2} Ti={plan0.Grade.Tint:F2} V={plan0.Grade.Vibrance:F2}");
    var o0 = Pipeline.Run(src0, Looks.Auto, new ProcessOptions(), new AdvancedOptions { AutoEnhance = true, AutoStrength = k });
    File.WriteAllBytes(args[4], o0.Rgba);
    return 0;
}
return SelfTests.Run();

static class RawTool
{
    public static int Run(string[] a)
    {
        var data = File.ReadAllBytes(a[1]);
        int w = int.Parse(a[2]), h = int.Parse(a[3]);
        var look = Looks.Find(a[4]) ?? throw new ArgumentException("look?");
        double inten = double.Parse(a[5], System.Globalization.CultureInfo.InvariantCulture);
        double dehaze = a.Length > 7 ? double.Parse(a[7], System.Globalization.CultureInfo.InvariantCulture) : 0;
        var sky = a.Length > 8 ? Enum.Parse<SkyMode>(a[8], true) : SkyMode.None;
        StyleProfile? style = null;
        if (a.Length > 11)
        {
            var rdata = File.ReadAllBytes(a[9]);
            style = StyleTransfer.Learn(new PixelImage(int.Parse(a[10]), int.Parse(a[11]), rdata));
        }
        var adv = new AdvancedOptions { Dehaze = dehaze, Sky = sky, Style = style };
        var src = new PixelImage(w, h, data);
        var sw = Stopwatch.StartNew();
        var res = Pipeline.Run(src, look, new ProcessOptions { Intensity = inten }, adv);
        File.WriteAllBytes(a[6], res.Rgba);
        Console.WriteLine($"{look.Id} {w}x{h} {sw.ElapsedMilliseconds} ms");
        return 0;
    }
}

static class SelfTests
{
    static int failed, passed;

    static void Check(bool ok, string name, string detail = "")
    {
        if (ok) { passed++; Console.WriteLine($"  OK   {name}"); }
        else { failed++; Console.WriteLine($"  FAIL {name} {detail}"); }
    }

    // Phong cảnh giả: trời xanh, đồi cỏ, đất
    public static PixelImage Landscape(int w, int h, bool hazy = false)
    {
        var img = new PixelImage(w, h);
        var p = img.Rgba;
        for (int y = 0; y < h; y++)
            for (int x = 0; x < w; x++)
            {
                int i = (y * w + x) * 4;
                double fy = (double)y / h;
                double r, g, b;
                double hill = 0.55 + 0.06 * Math.Sin(x * 6.0 / w);
                if (fy < hill) { r = 70 + 90 * fy; g = 130 + 90 * fy; b = 215 - 20 * fy; }
                else if (fy < 0.8) { r = 60; g = 140 - 40 * (fy - hill); b = 55; }
                else { r = 120; g = 95; b = 70; }
                if (hazy) { r = r * 0.55 + 150; g = g * 0.55 + 150; b = b * 0.55 + 150; r *= 0.8; g *= 0.8; b *= 0.8; }
                p[i] = (byte)Math.Clamp(r, 0, 255); p[i + 1] = (byte)Math.Clamp(g, 0, 255); p[i + 2] = (byte)Math.Clamp(b, 0, 255); p[i + 3] = 200;
            }
        return img;
    }

    static PixelImage Solid(int w, int h, byte r, byte g, byte b)
    {
        var img = new PixelImage(w, h);
        for (int i = 0; i < img.Rgba.Length; i += 4) { img.Rgba[i] = r; img.Rgba[i + 1] = g; img.Rgba[i + 2] = b; img.Rgba[i + 3] = 255; }
        return img;
    }

    static double MeanAbsDiff(byte[] a, byte[] b)
    {
        double s = 0; long n = 0;
        for (int i = 0; i < a.Length; i += 4) { for (int c = 0; c < 3; c++) { s += Math.Abs(a[i + c] - b[i + c]); n++; } }
        return s / n;
    }

    static double LumaStd(PixelImage img)
    {
        double s = 0, q = 0; long n = img.Width * (long)img.Height;
        for (int i = 0; i < img.Rgba.Length; i += 4)
        {
            double l = 0.299 * img.Rgba[i] + 0.587 * img.Rgba[i + 1] + 0.114 * img.Rgba[i + 2];
            s += l; q += l * l;
        }
        double m = s / n; return Math.Sqrt(q / n - m * m);
    }

    public static int Run()
    {
        var src = Landscape(320, 200);

        Console.WriteLine("Phong cách cơ bản");
        foreach (var look in Looks.All)
        {
            var o = PhotoProcessor.Apply(src, look);
            Check(o.Width == src.Width && o.Height == src.Height && o.Rgba.Length == src.Rgba.Length, $"{look.Id}: giữ kích thước");
            bool alphaOk = true;
            for (int i = 3; i < o.Rgba.Length; i += 4) if (o.Rgba[i] != 200) { alphaOk = false; break; }
            Check(alphaOk, $"{look.Id}: giữ nguyên alpha");
            Check(MeanAbsDiff(src.Rgba, o.Rgba) > 0.5, $"{look.Id}: có thay đổi ảnh");
        }

        Console.WriteLine("Cường độ & tính xác định");
        var cin = Looks.Cinematic;
        Check(src.Rgba.SequenceEqual(PhotoProcessor.Apply(src, cin, new ProcessOptions { Intensity = 0 }).Rgba), "cường độ 0 = ảnh gốc");
        double d50 = MeanAbsDiff(src.Rgba, PhotoProcessor.Apply(src, cin, new ProcessOptions { Intensity = 0.5 }).Rgba);
        double d100 = MeanAbsDiff(src.Rgba, PhotoProcessor.Apply(src, cin, new ProcessOptions { Intensity = 1 }).Rgba);
        Check(d50 < d100 && d50 > 0, "cường độ 50% < 100%", $"{d50:F2} vs {d100:F2}");
        Check(PhotoProcessor.Apply(src, Looks.Film).Rgba.SequenceEqual(PhotoProcessor.Apply(src, Looks.Film).Rgba), "kết quả lặp lại giống hệt (hạt phim có seed)");

        Console.WriteLine("Đen trắng");
        var bw = PhotoProcessor.Apply(src, Looks.BlackWhite);
        bool gray = true;
        for (int i = 0; i < bw.Rgba.Length; i += 4) if (bw.Rgba[i] != bw.Rgba[i + 1] || bw.Rgba[i + 1] != bw.Rgba[i + 2]) { gray = false; break; }
        Check(gray, "R=G=B ở mọi điểm ảnh");

        Console.WriteLine("Tự cân bằng & chọn phong cách");
        var dark = Solid(100, 100, 30, 30, 30);
        for (int y = 0; y < 100; y++) for (int x = 0; x < 100; x++) { int i = (y * 100 + x) * 4; dark.Rgba[i] = (byte)(20 + x / 4); dark.Rgba[i + 1] = (byte)(20 + x / 4); dark.Rgba[i + 2] = (byte)(20 + x / 4); }
        var darkOut = PhotoProcessor.Apply(dark, new Look("neutral", "n", "n", new LookParams()));
        Check(ImageAnalysis.Analyze(darkOut).MeanLuma > ImageAnalysis.Analyze(dark).MeanLuma + 0.05, "ảnh tối được làm sáng");
        Check(Looks.Suggest(ImageAnalysis.Analyze(src)).Id == "landscape", "ảnh trời + cỏ → Phong cảnh", Looks.Suggest(ImageAnalysis.Analyze(src)).Id);
        Check(Looks.Suggest(ImageAnalysis.Analyze(Solid(100, 100, 205, 140, 110))).Id == "portrait", "màu da → Chân dung");
        Check(Looks.Suggest(ImageAnalysis.Analyze(Solid(100, 100, 230, 150, 70))).Id == "sunset", "tông cam → Hoàng hôn");
        Check(PhotoProcessor.Apply(src, Looks.Auto).Rgba.SequenceEqual(PhotoProcessor.Apply(src, Looks.Landscape).Rgba), "Tự động = phong cách được gợi ý");

        Console.WriteLine("Công cụ ảnh");
        var big = Solid(1001, 667, 90, 120, 200);
        var small = big.Downscale(300);
        Check(Math.Max(small.Width, small.Height) == 300 && Math.Abs(small.Width / (double)small.Height - 1001 / 667.0) < 0.01, "Downscale đúng tỉ lệ");
        Check(small.Rgba[0] == 90 && small.Rgba[1] == 120 && small.Rgba[2] == 200, "Downscale giữ màu");
        var blurred = BoxBlur.Apply(Solid(64, 48, 100, 150, 200).Rgba, 64, 48, 3);
        Check(blurred[0] == 100 && blurred[(30 * 64 + 20) * 4 + 1] == 150 && blurred[(47 * 64 + 63) * 4 + 2] == 200, "BoxBlur giữ nguyên ảnh phẳng");

        var tag = new PixelImage(3, 2); // 3 rộng, 2 cao; pixel (x,y) có R = 10*y + x + 1
        for (int y = 0; y < 2; y++) for (int x = 0; x < 3; x++) { int i = (y * 3 + x) * 4; tag.Rgba[i] = (byte)(10 * y + x + 1); tag.Rgba[i + 3] = 255; }
        var r90 = tag.ApplyExifOrientation(6);
        Check(r90.Width == 2 && r90.Height == 3 && r90.Rgba[0] == 11 && r90.Rgba[4] == 1, "EXIF 6: xoay 90° thuận kim đồng hồ");
        var r180 = tag.ApplyExifOrientation(3);
        Check(r180.Width == 3 && r180.Rgba[0] == 13 && r180.Rgba[(1 * 3 + 2) * 4] == 1, "EXIF 3: xoay 180°");
        var r270 = tag.ApplyExifOrientation(8);
        Check(r270.Width == 2 && r270.Height == 3 && r270.Rgba[0] == 3 && r270.Rgba[4] == 13, "EXIF 8: xoay 270°");
        Check(ReferenceEquals(tag.ApplyExifOrientation(1), tag), "EXIF 1: giữ nguyên");

        Console.WriteLine("Nâng cao: khử sương mù");
        var hazy = Landscape(320, 200, hazy: true);
        var clear = Dehaze.Apply(hazy, 1.0);
        Check(LumaStd(clear) > LumaStd(hazy) * 1.15, "tăng độ tương phản ảnh mờ sương", $"{LumaStd(hazy):F1} → {LumaStd(clear):F1}");
        Check(src.Rgba.Length == Dehaze.Apply(src, 0).Rgba.Length && MeanAbsDiff(src.Rgba, Dehaze.Apply(src, 0).Rgba) == 0, "mức 0 không đổi");

        Console.WriteLine("Nâng cao: bầu trời");
        var mask = SkyTool.DetectMask(src, out double cov, out double ext);
        Check(mask != null && cov > 0.35 && cov < 0.65, "nhận diện được bầu trời (≈ 50% ảnh)", $"coverage={cov:F2}");
        var replaced = SkyTool.Apply(src, SkyMode.Replace, SkyPreset.Sunset);
        double skyDiff = 0, groundDiff = 0; long sn = 0, gn = 0;
        for (int y = 0; y < src.Height; y++)
            for (int x = 0; x < src.Width; x++)
            {
                int i = (y * src.Width + x) * 4;
                double d = Math.Abs(src.Rgba[i] - replaced.Rgba[i]) + Math.Abs(src.Rgba[i + 2] - replaced.Rgba[i + 2]);
                if (y < src.Height * 0.4) { skyDiff += d; sn++; } else if (y > src.Height * 0.7) { groundDiff += d; gn++; }
            }
        Check(skyDiff / sn > 30, "thay trời: vùng trời đổi nhiều", $"{skyDiff / sn:F1}");
        Check(groundDiff / gn < 2, "thay trời: mặt đất gần như giữ nguyên", $"{groundDiff / gn:F2}");
        var enh = SkyTool.Apply(src, SkyMode.Enhance);
        Check(MeanAbsDiff(src.Rgba, enh.Rgba) > 0.5, "làm đậm trời có tác dụng");
        var indoor = Solid(200, 150, 90, 70, 60);
        Check(SkyTool.DetectMask(indoor, out _, out _) == null, "ảnh không có trời → không đổi");
        Check(SkyTool.Apply(indoor, SkyMode.Replace).Rgba.SequenceEqual(indoor.Rgba), "ảnh không có trời: Replace giữ nguyên");

        Console.WriteLine("Nâng cao: học phong cách từ ảnh mẫu");
        var warmRef = Solid(120, 120, 230, 150, 90);
        var prof = StyleTransfer.Learn(warmRef);
        var parsed = StyleProfile.TryParse(prof.Serialize());
        Check(parsed != null && Math.Abs(parsed.MeanA - prof.MeanA) < 0.01, "lưu / đọc lại hồ sơ phong cách");
        var neutral = Landscape(200, 120);
        double beforeWarm = ImageAnalysis.Analyze(neutral).WarmBias;
        double afterWarm = ImageAnalysis.Analyze(StyleTransfer.Apply(neutral, prof, 0.8)).WarmBias;
        Check(afterWarm > beforeWarm + 0.05, "ảnh ngả ấm theo ảnh mẫu", $"{beforeWarm:F2} → {afterWarm:F2}");
        Check(StyleTransfer.Apply(neutral, prof, 0).Rgba.SequenceEqual(neutral.Rgba), "mức 0 không đổi");

        Console.WriteLine("Chuỗi xử lý đầy đủ");
        var full = Pipeline.Run(src, Looks.Cinematic, null, new AdvancedOptions { Dehaze = 0.5, Sky = SkyMode.Enhance, Style = prof });
        Check(full.Width == src.Width && MeanAbsDiff(full.Rgba, src.Rgba) > 1, "Pipeline chạy đủ các bước");
        Check(Pipeline.Run(src, Looks.Vivid, new ProcessOptions { Intensity = 0 }, new AdvancedOptions { Style = prof }).Rgba.SequenceEqual(src.Rgba), "cường độ 0 → ảnh gốc kể cả khi có ảnh mẫu");

        Console.WriteLine("Công cụ mới: giảm nhiễu, HDR, da, tự gợi ý");
        var rng = new Random(11);
        PixelImage Noisy(int nw, int nh, double sigma, int baseL)
        {
            var im = new PixelImage(nw, nh);
            for (int y = 0; y < nh; y++)
                for (int x = 0; x < nw; x++)
                {
                    int i = (y * nw + x) * 4;
                    double g1 = Math.Sqrt(-2 * Math.Log(1 - rng.NextDouble())) * Math.Cos(2 * Math.PI * rng.NextDouble());
                    for (int c = 0; c < 3; c++) im.Rgba[i + c] = (byte)Math.Clamp(baseL + 20.0 * x / nw + g1 * sigma + c * 2, 0, 255);
                    im.Rgba[i + 3] = 255;
                }
            return im;
        }
        var noisy = Noisy(300, 200, 6, 40);
        double n0 = SceneAdvisor.EstimateNoise(noisy), n1 = SceneAdvisor.EstimateNoise(Denoise.Apply(noisy, 0.8));
        Check(n0 > 4 && n0 < 8, "ước lượng nhiễu ≈ giá trị thật (σ=6)", $"{n0:F1}");
        Check(n1 < n0 * 0.6, "giảm nhiễu làm nhiễu giảm hơn 40%", $"{n0:F1} → {n1:F1}");
        Check(SceneAdvisor.Analyze(noisy).Denoise > 0.3, "ảnh nhiễu tối → gợi ý giảm nhiễu");
        Check(SceneAdvisor.Analyze(Landscape(300, 200)).Denoise < 0.15, "ảnh sạch → ít giảm nhiễu");

        var back = new PixelImage(200, 100);
        for (int y = 0; y < 100; y++) for (int x = 0; x < 200; x++) { int i = (y * 200 + x) * 4; byte v = (byte)(x < 100 ? 25 + (x * 7 + y * 3) % 10 : 225 - (x * 5 + y) % 10); back.Rgba[i] = back.Rgba[i + 1] = back.Rgba[i + 2] = v; back.Rgba[i + 3] = 255; }
        double Mean(PixelImage im, int x0, int x1) { double sm = 0; int cn = 0; for (int y = 0; y < im.Height; y++) for (int x = x0; x < x1; x++) { sm += im.Rgba[(y * im.Width + x) * 4 + 1]; cn++; } return sm / cn; }
        var toned = LocalTone.Apply(back, 1.0);
        double gapBefore = Mean(back, 130, 170) - Mean(back, 30, 70), gapAfter = Mean(toned, 130, 170) - Mean(toned, 30, 70);
        Check(Mean(toned, 30, 70) > Mean(back, 30, 70) + 5 && gapAfter < gapBefore - 20, "HDR nhẹ: nâng vùng tối, giảm chênh sáng", $"{gapBefore:F0} → {gapAfter:F0}");
        Check(SceneAdvisor.Analyze(back).LocalTone > 0.3, "ảnh ngược sáng → gợi ý HDR");

        var skinTest = new PixelImage(200, 100);
        for (int y = 0; y < 100; y++)
            for (int x = 0; x < 200; x++)
            {
                int i = (y * 200 + x) * 4; int jit = (int)(rng.NextDouble() * 14 - 7);
                if (x < 100) { skinTest.Rgba[i] = (byte)(205 + jit); skinTest.Rgba[i + 1] = (byte)(150 + jit); skinTest.Rgba[i + 2] = (byte)(120 + jit); }
                else { skinTest.Rgba[i] = (byte)(40 + jit); skinTest.Rgba[i + 1] = (byte)(90 + jit); skinTest.Rgba[i + 2] = (byte)(200 + jit); }
                skinTest.Rgba[i + 3] = 255;
            }
        double Var(PixelImage im, int x0, int x1) { double m = Mean(im, x0, x1), q = 0; int cn = 0; for (int y = 10; y < 90; y++) for (int x = x0; x < x1; x++) { double v = im.Rgba[(y * im.Width + x) * 4 + 1] - m; q += v * v; cn++; } return q / cn; }
        var smoothed = SkinSmooth.Apply(skinTest, 1.0);
        Check(Var(smoothed, 20, 80) < Var(skinTest, 20, 80) * 0.5, "da: vùng da được làm mịn");
        Check(Math.Abs(Var(smoothed, 120, 180) - Var(skinTest, 120, 180)) < Var(skinTest, 120, 180) * 0.15, "da: vùng không phải da (xanh) giữ nguyên");
        Check(SceneAdvisor.Analyze(skinTest).SkinSmooth > 0, "có vùng da → gợi ý làm mịn da");

        Console.WriteLine("Công cụ mới: căn thẳng");
        var arch = new PixelImage(640, 420);
        for (int y = 0; y < 420; y++)
            for (int x = 0; x < 640; x++)
            {
                int i = (y * 640 + x) * 4;
                byte v = y < 210 ? (byte)200 : (byte)70;                       // đường chân trời ngang
                if (x % 120 >= 40 && x % 120 < 56 && y > 60 && y < 360) v = 20; // vài cột dọc
                arch.Rgba[i] = arch.Rgba[i + 1] = arch.Rgba[i + 2] = v; arch.Rgba[i + 3] = 255;
            }
        var tilted = Straighten.Rotate(arch, 3.0);
        double tilt = Straighten.DetectTilt(tilted, out double conf);
        Check(Math.Abs(tilt - 3.0) < 0.8 && conf > 0.35, "phát hiện ảnh nghiêng ≈ 3°", $"tilt={tilt:F2} conf={conf:F2}");
        var fixedImg = Straighten.Auto(tilted, out double applied);
        double after = Straighten.DetectTilt(fixedImg, out _);
        Check(Math.Abs(applied + 3.0) < 0.8 && Math.Abs(after) < 0.8, "tự căn thẳng về ≈ 0°", $"xoay {applied:F2}, còn lại {after:F2}");
        Check(fixedImg.Width == arch.Width && fixedImg.Height == arch.Height, "căn thẳng giữ nguyên kích thước");
        var straightAlready = Straighten.Auto(arch, out double noApply);
        Check(noApply == 0 && ReferenceEquals(straightAlready, arch), "ảnh đã thẳng → không đổi");
        var rnd = new PixelImage(300, 200); rng.NextBytes(rnd.Rgba); for (int i = 3; i < rnd.Rgba.Length; i += 4) rnd.Rgba[i] = 255;
        Straighten.Auto(rnd, out double noiseApplied);
        Check(noiseApplied == 0, "ảnh nhiễu không có đường thẳng → không xoay bừa", $"{noiseApplied:F2}");

        Console.WriteLine("Công cụ mới: cắt, khung, đóng dấu");
        var wide = Solid(400, 300, 100, 100, 100);
        Check(Cropper.ToAspect(wide, 1.0, false) is { Width: 300, Height: 300 }, "cắt vuông 1:1");
        Check(Cropper.ToAspect(wide, 16.0 / 9, false) is { Width: 400, Height: 225 }, "cắt 16:9");
        Check(Cropper.ToAspect(wide, 0.8, false) is { Width: 240, Height: 300 }, "cắt 4:5");
        var busy = Solid(400, 300, 100, 100, 100);
        for (int y = 0; y < 300; y++) for (int x = 300; x < 400; x++) { int i = (y * 400 + x) * 4; byte v = (byte)(((x + y) & 1) == 0 ? 20 : 230); busy.Rgba[i] = v; busy.Rgba[i + 1] = (byte)(v / 2); busy.Rgba[i + 2] = 200; }
        var smartCrop = Cropper.ToAspect(busy, 1.0, true);
        Check(smartCrop.Width == 300 && smartCrop.Rgba[(0 * 300 + 299) * 4] == busy.Rgba[(0 * 400 + 399) * 4], "cắt thông minh chọn vùng nhiều chi tiết");
        var centerCrop = Cropper.ToAspect(busy, 1.0, false);
        Check(centerCrop.Rgba[(0 * 300 + 299) * 4] == busy.Rgba[(0 * 400 + 349) * 4], "cắt giữa lấy chính giữa ảnh");
        var pol = Frames.Apply(wide, FrameStyle.Polaroid);
        Check(pol.Width > wide.Width && pol.Height - wide.Height > pol.Width - wide.Width, "khung Polaroid có viền dưới dày hơn");
        Check(ReferenceEquals(Frames.Apply(wide, FrameStyle.None), wide) && Frames.Apply(wide, FrameStyle.Black).Rgba[0] < 30, "khung đen / không khung");
        var stamp = Solid(40, 20, 255, 255, 255);
        var stamped = Overlay.Apply(Solid(400, 300, 10, 10, 10), stamp, OverlayPosition.BottomRight, 0.25, 1.0);
        Check(stamped.Rgba[(280 * 400 + 380) * 4] > 200 && stamped.Rgba[0] == 10, "đóng dấu ở góc dưới phải, không đụng chỗ khác");
        Check(ReferenceEquals(Overlay.Apply(wide, stamp, OverlayPosition.Center, 0.2, 0), wide), "độ đậm 0 → không đóng dấu");
        var big2 = new PixelImage(100, 50); for (int i = 0; i < big2.Rgba.Length; i += 4) { big2.Rgba[i] = 200; big2.Rgba[i + 3] = 255; }
        Check(big2.Resized(50, 25) is { Width: 50, Height: 25 } r1 && r1.Rgba[0] == 200 && big2.Resized(200, 100).Rgba[3] == 255, "Resized thu / phóng đúng");

        Console.WriteLine("Công cụ mới: xóa vật nhỏ");
        var ramp = new PixelImage(200, 120);
        for (int y = 0; y < 120; y++) for (int x = 0; x < 200; x++) { int i = (y * 200 + x) * 4; ramp.Rgba[i] = (byte)(40 + x); ramp.Rgba[i + 1] = (byte)(60 + y); ramp.Rgba[i + 2] = 120; ramp.Rgba[i + 3] = 255; }
        var broken = ramp.Clone();
        var rmask = new byte[200 * 120];
        for (int y = 50; y < 58; y++) for (int x = 90; x < 100; x++) { rmask[y * 200 + x] = 255; broken.Rgba[(y * 200 + x) * 4] = 255; broken.Rgba[(y * 200 + x) * 4 + 1] = 0; }
        for (int x = 0; x < 200; x++) { rmask[20 * 200 + x] = 255; broken.Rgba[(20 * 200 + x) * 4] = 0; broken.Rgba[(20 * 200 + x) * 4 + 1] = 255; }
        var healed = Inpaint.Remove(broken, rmask);
        int worst = 0;
        foreach (var (px, py) in new[] { (94, 53), (91, 51), (98, 56), (30, 20), (100, 20), (170, 20) })
        {
            int idx = (py * 200 + px) * 4;
            worst = Math.Max(worst, Math.Max(Math.Abs(healed.Rgba[idx] - ramp.Rgba[idx]), Math.Abs(healed.Rgba[idx + 1] - ramp.Rgba[idx + 1])));
        }
        Check(worst <= 8, "xóa khối và dây: màu vá khớp nền", $"lệch lớn nhất {worst}");
        Check(healed.Rgba[(100 * 200 + 20) * 4] == ramp.Rgba[(100 * 200 + 20) * 4], "vùng ngoài mặt nạ không bị đổi");
        Check(ReferenceEquals(Inpaint.Remove(ramp, new byte[200 * 120]), ramp), "mặt nạ trống → không đổi");
        var up = MaskOps.Resize(rmask, 200, 120, 400, 240);
        Check(up.Length == 400 * 240 && up[(2 * 20) * 400 + 10] == 255, "đổi kích thước mặt nạ theo ảnh gốc");

        var strokeMask = BrushMask.Build(new[] { new BrushStroke(new[] { (0.25, 0.5), (0.75, 0.5) }, 0.02) }, 200, 100);
        Check(strokeMask[50 * 200 + 100] == 255 && strokeMask[50 * 200 + 51] == 255 && strokeMask[10 * 200 + 100] == 0 && strokeMask[50 * 200 + 190] == 0, "cọ vẽ: nét liền giữa hai điểm, không tràn ra ngoài");
        Check(BrushMask.Build(Array.Empty<BrushStroke>(), 50, 50).All(b => b == 0) && MaskOps.IsEmpty(BrushMask.Build(Array.Empty<BrushStroke>(), 50, 50)), "cọ vẽ: chưa vẽ → mặt nạ trống");
        Check(BrushMask.Build(new[] { new BrushStroke(new[] { (0.5, 0.5) }, 0.05) }, 400, 400)[200 * 400 + 200] == 255, "cọ vẽ: chấm một điểm");

        Console.WriteLine("Chuỗi xử lý với công cụ mới");
        var toolsFull = Pipeline.Run(broken, Looks.Vivid, null,
            new AdvancedOptions { AutoEnhance = true, Denoise = 0.3, LocalTone = 0.3, SkinSmooth = 0.4 },
            new ToolOptions { CropAspect = 1.0, Frame = FrameStyle.WhiteThin, Watermark = stamp }, rmask);
        Check(toolsFull.Width > 100 && toolsFull.Height > 100 && Math.Abs(toolsFull.Width - toolsFull.Height) <= 2, "Pipeline: xóa → cắt vuông → khung → dấu");
        var advOnly = Pipeline.Run(src, Looks.Vivid, null, new AdvancedOptions { AutoEnhance = true });
        Check(advOnly.Width == src.Width && advOnly.Height == src.Height, "Pipeline: tự động nâng cao giữ kích thước");
        Check(new ToolOptions().IsEmpty && new AdvancedOptions().IsEmpty && !new ToolOptions { Straighten = true }.IsEmpty, "cờ IsEmpty đúng");

        Console.WriteLine("Cập nhật trực tiếp: đọc bản phát hành");
        const string prefix = "https://github.com/o/r/releases/download/";
        string RelJson(string tag, string extra = "") => "{\"tag_name\":\"" + tag + "\"," + extra + "\"body\":\"ghi chú\",\"assets\":[" +
            "{\"name\":\"SnapoPhoto-android.apk\",\"size\":100,\"browser_download_url\":\"" + prefix + tag + "/SnapoPhoto-android.apk\"}," +
            "{\"name\":\"SnapoPhoto-win-x64.zip\",\"size\":200,\"browser_download_url\":\"" + prefix + tag + "/SnapoPhoto-win-x64.zip\"}]}";
        bool IsWin(string n) => n.Contains("win-x64") && n.EndsWith(".zip");
        bool IsApk(string n) => n.EndsWith(".apk");
        Check(UpdateParser.TryParseVersion("v1.2.3", out var pv) && pv == new Version(1, 2, 3) && UpdateParser.TryParseVersion("2.0", out var pv2) && pv2 == new Version(2, 0, 0), "đọc số phiên bản từ tag");
        Check(!UpdateParser.TryParseVersion("abc", out _) && !UpdateParser.TryParseVersion("", out _) && !UpdateParser.TryParseVersion(null, out _), "tag không phải số → bỏ qua");
        var upd = UpdateParser.FindUpdate(RelJson("v1.2.0"), new Version(1, 1, 0, 0), IsWin, prefix);
        Check(upd != null && upd.AssetName == "SnapoPhoto-win-x64.zip" && upd.Size == 200 && upd.Latest == new Version(1, 2, 0), "có bản mới → chọn đúng file Windows");
        Check(UpdateParser.FindUpdate(RelJson("v1.2.0"), new Version(1, 1, 0), IsApk, prefix)?.AssetName == "SnapoPhoto-android.apk", "có bản mới → chọn đúng file APK");
        Check(UpdateParser.FindUpdate(RelJson("v1.1.0"), new Version(1, 1, 0, 0), IsWin, prefix) == null, "cùng phiên bản → không báo cập nhật");
        Check(UpdateParser.FindUpdate(RelJson("v1.0.9"), new Version(1, 1, 0), IsWin, prefix) == null, "bản cũ hơn → không báo cập nhật");
        Check(UpdateParser.FindUpdate(RelJson("v1.10.0"), new Version(1, 9, 0), IsWin, prefix) != null, "so sánh số, không so sánh chữ (1.10 > 1.9)");
        Check(UpdateParser.FindUpdate(RelJson("v2.0.0", "\"prerelease\":true,"), new Version(1, 1, 0), IsWin, prefix) == null, "bỏ qua bản thử nghiệm");
        Check(UpdateParser.FindUpdate(RelJson("v2.0.0"), new Version(1, 1, 0), IsWin, "https://evil.example/") == null, "link tải ngoài kho cho phép → từ chối");
        Check(UpdateParser.FindUpdate("{}", new Version(1, 0, 0), IsWin, prefix) == null && UpdateParser.FindUpdate("[1]", new Version(1, 0, 0), IsWin, prefix) == null, "JSON lạ → không lỗi");

        Console.WriteLine("Chỉnh màu chuyên nghiệp, nét, mụn, ánh sáng studio");
        var flatGrey = Solid(120, 80, 128, 128, 128);
        double Avg(PixelImage im, int ch) { double sm = 0; for (int i = ch; i < im.Rgba.Length; i += 4) sm += im.Rgba[i]; return sm / (im.Rgba.Length / 4); }
        Check(ReferenceEquals(ColorGrade.Apply(flatGrey, new GradeOptions()), flatGrey), "chỉnh màu: để mặc định thì không đổi");
        Check(Avg(ColorGrade.Apply(flatGrey, new GradeOptions { Exposure = 0.5 }), 1) > 150 && Avg(ColorGrade.Apply(flatGrey, new GradeOptions { Exposure = -0.5 }), 1) < 105, "chỉnh màu: phơi sáng tăng / giảm");
        var warm = ColorGrade.Apply(flatGrey, new GradeOptions { Temperature = 0.8 });
        Check(Avg(warm, 0) > Avg(warm, 2) + 25, "chỉnh màu: nhiệt độ ấm → đỏ > xanh dương");
        var cool = ColorGrade.Apply(flatGrey, new GradeOptions { Temperature = -0.8 });
        Check(Avg(cool, 2) > Avg(cool, 0) + 25, "chỉnh màu: nhiệt độ lạnh → xanh dương > đỏ");
        var greyRamp = new PixelImage(256, 8);
        for (int y = 0; y < 8; y++) for (int x = 0; x < 256; x++) { int i = (y * 256 + x) * 4; greyRamp.Rgba[i] = greyRamp.Rgba[i + 1] = greyRamp.Rgba[i + 2] = (byte)x; greyRamp.Rgba[i + 3] = 255; }
        var shadowsUp = ColorGrade.Apply(greyRamp, new GradeOptions { Shadows = 0.8 });
        Check(shadowsUp.Rgba[40 * 4] > greyRamp.Rgba[40 * 4] + 8 && Math.Abs(shadowsUp.Rgba[240 * 4] - 240) <= 6, "chỉnh màu: nâng vùng tối, vùng sáng gần như giữ");
        var highsDown = ColorGrade.Apply(greyRamp, new GradeOptions { Highlights = -0.8 });
        Check(highsDown.Rgba[220 * 4] < 220 - 8 && Math.Abs(highsDown.Rgba[30 * 4] - 30) <= 6, "chỉnh màu: kéo vùng sáng xuống, vùng tối giữ");
        var contrasty = ColorGrade.Apply(greyRamp, new GradeOptions { Contrast = 0.7 });
        Check(contrasty.Rgba[60 * 4] < 60 && contrasty.Rgba[200 * 4] > 200, "chỉnh màu: tương phản mở rộng hai đầu");
        var colorful = Solid(60, 40, 200, 110, 90);
        double Spread(PixelImage im) { double r = im.Rgba[0], g = im.Rgba[1], b = im.Rgba[2]; return Math.Max(r, Math.Max(g, b)) - Math.Min(r, Math.Min(g, b)); }
        Check(Spread(ColorGrade.Apply(colorful, new GradeOptions { Saturation = -1 })) < 6 && Spread(ColorGrade.Apply(colorful, new GradeOptions { Saturation = 0.5 })) > Spread(colorful), "chỉnh màu: bão hòa về 0 → xám; tăng → đậm hơn");
        var pale = Solid(60, 40, 140, 120, 115); var vivid = Solid(60, 40, 220, 90, 60);
        double gainPale = Spread(ColorGrade.Apply(pale, new GradeOptions { Vibrance = 0.8 })) / Spread(pale), gainVivid = Spread(ColorGrade.Apply(vivid, new GradeOptions { Vibrance = 0.8 })) / Spread(vivid);
        Check(gainPale > gainVivid, "chỉnh màu: vibrance tăng nhiều ở vùng nhạt hơn vùng đậm");
        var soft = new PixelImage(200, 100);
        for (int y = 0; y < 100; y++) for (int x = 0; x < 200; x++) { int i = (y * 200 + x) * 4; byte v = (byte)(x < 100 ? 90 : 160); if (x >= 98 && x < 102) v = (byte)(90 + (x - 97) * 17); soft.Rgba[i] = soft.Rgba[i + 1] = soft.Rgba[i + 2] = v; soft.Rgba[i + 3] = 255; }
        var clar = ColorGrade.Apply(soft, new GradeOptions { Clarity = 0.8 });
        Check(clar.Rgba[(50 * 200 + 96) * 4] <= soft.Rgba[(50 * 200 + 96) * 4] && clar.Rgba[(50 * 200 + 104) * 4] >= soft.Rgba[(50 * 200 + 104) * 4], "chỉnh màu: clarity làm cạnh đanh hơn");

        var blurry = new PixelImage(200, 100);
        for (int y = 0; y < 100; y++) for (int x = 0; x < 200; x++) { int i = (y * 200 + x) * 4; double t = Math.Clamp((x - 96) / 8.0, 0, 1); byte v = (byte)(80 + 100 * t); blurry.Rgba[i] = blurry.Rgba[i + 1] = blurry.Rgba[i + 2] = v; blurry.Rgba[i + 3] = 255; }
        var sharp = Sharpen.Apply(blurry, 0.7);
        int stepBefore = blurry.Rgba[(50 * 200 + 102) * 4] - blurry.Rgba[(50 * 200 + 94) * 4], stepAfter = sharp.Rgba[(50 * 200 + 102) * 4] - sharp.Rgba[(50 * 200 + 94) * 4];
        Check(stepAfter > stepBefore + 10, "tăng nét: cạnh mờ dốc hơn", $"{stepBefore} → {stepAfter}");
        Check(ReferenceEquals(Sharpen.Apply(blurry, 0), blurry), "tăng nét: mức 0 thì không đổi");
        var flatNoise = Noisy(200, 100, 1.2, 120);
        var sharpFlat = Sharpen.Apply(flatNoise, 0.5);
        Check(SceneAdvisor.EstimateNoise(sharpFlat) < SceneAdvisor.EstimateNoise(flatNoise) * 1.8 + 0.3, "tăng nét: ngưỡng chống khuếch đại nhiễu nhẹ");
        Check(Sharpen.Apply(Solid(50, 50, 10, 200, 30), 1.0).Rgba[0] == 10, "tăng nét: vùng phẳng giữ nguyên màu");

        var face = new PixelImage(240, 240);
        for (int y = 0; y < 240; y++) for (int x = 0; x < 240; x++) { int i = (y * 240 + x) * 4; int j = (int)(rng.NextDouble() * 4 - 2); face.Rgba[i] = (byte)(205 + j); face.Rgba[i + 1] = (byte)(150 + j); face.Rgba[i + 2] = (byte)(120 + j); face.Rgba[i + 3] = 255; }
        void Dot(int cx, int cy, int r, int dr, int dg, int db) { for (int y = cy - r; y <= cy + r; y++) for (int x = cx - r; x <= cx + r; x++) if ((x - cx) * (x - cx) + (y - cy) * (y - cy) <= r * r) { int i = (y * 240 + x) * 4; face.Rgba[i] = (byte)(face.Rgba[i] + dr); face.Rgba[i + 1] = (byte)(face.Rgba[i + 1] + dg); face.Rgba[i + 2] = (byte)(face.Rgba[i + 2] + db); } }
        Dot(80, 90, 3, -25, -35, -30);   // nốt tối nhỏ
        Dot(150, 70, 3, 0, -40, -30);    // mụn đỏ
        for (int x = 40; x < 200; x++) for (int y = 160; y < 163; y++) { int i = (y * 240 + x) * 4; face.Rgba[i] = 170; face.Rgba[i + 1] = 110; face.Rgba[i + 2] = 90; } // đường dài (như nếp / lông mày)
        var cleaned = Blemish.Apply(face, 0.9);
        int P(PixelImage im, int x, int y, int ch) => im.Rgba[(y * 240 + x) * 4 + ch];
        Check(Math.Abs(P(cleaned, 80, 90, 1) - 150) < 14, "xóa mụn: nốt tối nhỏ biến mất", $"G={P(cleaned, 80, 90, 1)} (trước {P(face, 80, 90, 1)})");
        Check(Math.Abs(P(cleaned, 150, 70, 1) - 150) < 14, "xóa mụn: mụn đỏ biến mất", $"G={P(cleaned, 150, 70, 1)} (trước {P(face, 150, 70, 1)})");
        Check(P(cleaned, 100, 161, 0) == 170, "xóa mụn: đường dài (lông mày / nếp) được giữ nguyên");
        Check(ReferenceEquals(Blemish.Apply(Solid(100, 100, 30, 60, 200), 1.0), null) == false && Blemish.Detect(Solid(100, 100, 30, 60, 200), 1.0).All(b => b == 0), "xóa mụn: ảnh không có da thì không đụng");

        var portrait = Solid(300, 200, 200, 150, 120);
        var lit = StudioLight.Apply(portrait, 0.8);
        double brightC = lit.Rgba[(80 * 300 + 150) * 4 + 1], brightE = lit.Rgba[(5 * 300 + 5) * 4 + 1];
        Check(brightC > 150 && brightE < brightC - 25, "ánh sáng studio: tâm sáng hơn, viền tối hơn", $"giữa={brightC} góc={brightE}");
        Check(ReferenceEquals(StudioLight.Apply(portrait, 0), portrait), "ánh sáng studio: mức 0 thì không đổi");
        var proFull = Pipeline.Run(face, Looks.Vivid, null, new AdvancedOptions { Blemish = 0.6, Sharpen = 0.5, Studio = 0.4, Grade = new GradeOptions { Exposure = 0.1, Clarity = 0.3, Temperature = 0.2 } });
        Check(proFull.Width == 240 && proFull.Height == 240, "Pipeline: màu + mụn + studio + nét giữ kích thước");
        Check(new AdvancedOptions { Sharpen = 0.2 }.IsEmpty == false && new AdvancedOptions { Grade = new GradeOptions() }.IsEmpty, "IsEmpty nhận ra thanh mới");


        Console.WriteLine("Đổi nền");
        {
            // ảnh: nền xanh lá, "người" hình elip da cam ở giữa
            int pw = 240, ph = 320; var person = new PixelImage(pw, ph);
            for (int y = 0; y < ph; y++) for (int x = 0; x < pw; x++)
            {
                double dx = (x - 120) / 70.0, dy = (y - 160) / 120.0; bool inside = dx * dx + dy * dy < 1;
                int i = (y * pw + x) * 4; person.Rgba[i] = (byte)(inside ? 220 : 40); person.Rgba[i + 1] = (byte)(inside ? 160 : 150); person.Rgba[i + 2] = (byte)(inside ? 130 : 60); person.Rgba[i + 3] = 255;
            }
            // mặt nạ thô 32x32 (cố ý thô hơn ảnh)
            var coarse = new byte[32 * 32];
            for (int y = 0; y < 32; y++) for (int x = 0; x < 32; x++) { double dx = (x + 0.5 - 16) / 9.5, dy = (y + 0.5 - 16) / 12.5; coarse[y * 32 + x] = (byte)(dx * dx + dy * dy < 1 ? 255 : 0); }
            var matte = new AlphaMatte(32, 32, coarse);
            var white = Background.Apply(person, new BackgroundOptions { Matte = matte, Mode = BackgroundMode.Color, Color = new Rgb(255, 255, 255) });
            int Px(PixelImage im, int x, int y, int c) => im.Rgba[(y * im.Width + x) * 4 + c];
            Check(Px(white, 120, 160, 0) is > 200 and < 235 && Px(white, 120, 160, 1) is > 140 and < 175, "đổi nền: chủ thể giữ nguyên màu", $"{Px(white, 120, 160, 0)},{Px(white, 120, 160, 1)}");
            Check(Px(white, 5, 5, 0) > 245 && Px(white, 5, 5, 1) > 245 && Px(white, 230, 310, 2) > 245, "đổi nền: nền thành màu trắng");
            // viền bám theo cạnh thật: tại hàng giữa, cạnh thật ở x=50 và x=190
            int leftEdge = -1; for (int x = 0; x < pw; x++) if (Px(white, x, 160, 2) < 200) { leftEdge = x; break; }
            Check(leftEdge is >= 44 and <= 56, "đổi nền: viền bám theo cạnh thật dù mặt nạ thô", $"mép trái={leftEdge}");
            var bgBlur = Background.Apply(person, new BackgroundOptions { Matte = matte, Mode = BackgroundMode.Blur, Blur = 0.8 });
            Check(Px(bgBlur, 120, 160, 0) is > 200, "làm mờ phông: chủ thể vẫn nét");
            var tile = new PixelImage(40, 40); for (int i = 0; i < tile.Rgba.Length; i += 4) { tile.Rgba[i] = 10; tile.Rgba[i + 1] = 20; tile.Rgba[i + 2] = 250; tile.Rgba[i + 3] = 255; }
            var withImg = Background.Apply(person, new BackgroundOptions { Matte = matte, Mode = BackgroundMode.Image, Image = tile });
            Check(Px(withImg, 5, 5, 2) > 240 && Px(withImg, 5, 5, 0) < 30, "ảnh nền: phủ kín khung");
            var gradImg = Background.Apply(person, new BackgroundOptions { Matte = matte, Mode = BackgroundMode.Gradient, Color = new Rgb(255, 0, 0), Color2 = new Rgb(0, 0, 255) });
            Check(Px(gradImg, 5, 5, 0) > 240 && Px(gradImg, 5, 314, 2) > 240, "nền chuyển sắc: trên đỏ, dưới xanh");
            var pr = Pipeline.Run(person, Looks.Vivid, null, new AdvancedOptions { Background = new BackgroundOptions { Matte = matte, Mode = BackgroundMode.Color, Color = new Rgb(0, 0, 0) } });
            Check(pr.Width == pw && Px(pr, 5, 5, 0) < 20, "Pipeline: đổi nền chạy trước các bước khác");
            Check(new AdvancedOptions { Background = new BackgroundOptions { Mode = BackgroundMode.Color } }.IsEmpty, "IsEmpty: chưa có mặt nạ thì coi như trống");
            var bigPerson = Landscape(3000, 2000);
            var bigBg = Background.Apply(bigPerson, new BackgroundOptions { Matte = matte, Mode = BackgroundMode.Blur });
            Check(bigBg.Width == 3000 && bigBg.Height == 2000, "đổi nền: ảnh lớn (6 MP) giữ kích thước");
            // chuẩn bị tensor / đọc kết quả mô hình
            var tensor = Matting.ToTensor(person);
            Check(tensor.Length == 3 * 320 * 320 && float.IsFinite(tensor[0]) && tensor[0] < 0 && tensor[160 * 320 + 160] > 0, "tensor mô hình: kích thước và chuẩn hoá", $"{tensor[0]:F2} {tensor[160 * 320 + 160]:F2}");
            var fake = new float[320 * 320]; for (int i = 0; i < fake.Length; i++) fake[i] = 0.2f + 0.5f * (i % 320 > 160 ? 1 : 0);
            var fm = Matting.FromModelOutput(fake);
            Check(fm.Alpha[0] == 0 && fm.Alpha[319] == 255, "kết quả mô hình: kéo giãn về 0..255");
        }


        Console.WriteLine("Tự động chuyên nghiệp");
        {
            // cảnh trung tính: nhiều mảng xám / trắng / đen với chút chi tiết
            PixelImage Neutral(double gain, double r, double g, double b, double contrast = 1.0)
            {
                var im = new PixelImage(300, 200); var rnd = new Random(7);
                for (int y = 0; y < 200; y++) for (int x = 0; x < 300; x++)
                {
                    double v = 0.15 + 0.7 * ((x / 30 + y / 25) % 5) / 4.0 + (rnd.NextDouble() - 0.5) * 0.04;
                    v = 0.5 + (v - 0.5) * contrast; v = Math.Clamp(v * gain, 0, 1);
                    int i = (y * 300 + x) * 4; im.Rgba[i] = (byte)Math.Clamp(v * r * 255, 0, 255); im.Rgba[i + 1] = (byte)Math.Clamp(v * g * 255, 0, 255); im.Rgba[i + 2] = (byte)Math.Clamp(v * b * 255, 0, 255); im.Rgba[i + 3] = 255;
                }
                return im;
            }
            double Med(PixelImage im) { var l = new List<double>(); for (int i = 0; i < im.Rgba.Length; i += 16) l.Add(0.299 * im.Rgba[i] + 0.587 * im.Rgba[i + 1] + 0.114 * im.Rgba[i + 2]); l.Sort(); return l[l.Count / 2] / 255; }
            double RB(PixelImage im) { double r = 0, b = 0; for (int i = 0; i < im.Rgba.Length; i += 4) { r += im.Rgba[i]; b += im.Rgba[i + 2]; } return (b - r) / (b + r); }
            double Span(PixelImage im) { var l = new List<double>(); for (int i = 0; i < im.Rgba.Length; i += 8) l.Add(0.299 * im.Rgba[i] + 0.587 * im.Rgba[i + 1] + 0.114 * im.Rgba[i + 2]); l.Sort(); return (l[(int)(l.Count * 0.98)] - l[(int)(l.Count * 0.02)]) / 255; }
            var apAdv = new AdvancedOptions { AutoEnhance = true };
            var noInt = new ProcessOptions { Intensity = 0 };
            var asUser = new ProcessOptions();   // đúng như người dùng thấy: cường độ 100%, tự cân bằng bật

            var apDark = Neutral(0.35, 1, 1, 1);
            var apDarkOut = Pipeline.Run(apDark, Looks.Auto, asUser, apAdv);
            Check(Med(apDarkOut) > Med(apDark) + 0.08, "tự động: ảnh tối được làm sáng", $"{Med(apDark):F2} → {Med(apDarkOut):F2}");

            var apCold = Neutral(0.9, 0.88, 0.98, 1.1);
            var apColdOut = Pipeline.Run(apCold, Looks.Auto, asUser, apAdv);
            Check(AutoPro.Plan(apCold).Grade.Temperature > 0.15 && Math.Abs(RB(apColdOut)) < Math.Abs(RB(apCold)) * 0.8, "tự động: ảnh ngả xanh được cân lại màu", $"{RB(apCold):F3} → {RB(apColdOut):F3}");

            var apFlat = Neutral(1.0, 1, 1, 1, 0.4);
            var apFlatOut = Pipeline.Run(apFlat, Looks.Auto, asUser, apAdv);
            Check(Span(apFlatOut) > Span(apFlat) + 0.08, "tự động: ảnh phẳng được tăng tương phản", $"{Span(apFlat):F2} → {Span(apFlatOut):F2}");

            var apOver = Neutral(1.0, 1, 1, 1);
            var apOver2 = Neutral(1.6, 1, 1, 1);
            Check(Med(Pipeline.Run(apOver2, Looks.Auto, asUser, apAdv)) < Med(apOver2) - 0.03, "tự động: ảnh dư sáng được giảm bớt", $"{Med(apOver2):F2}");

            var apGood = Neutral(1.0, 1, 1, 1);
            var apPlan = AutoPro.Plan(apGood);
            Check(Math.Abs(apPlan.Grade.Exposure) < 0.2 && Math.Abs(apPlan.Grade.Temperature) < 0.1 && apPlan.Grade.Highlights > -0.2, "tự động: ảnh đã đẹp thì chỉ chỉnh nhẹ", $"E={apPlan.Grade.Exposure:F2} T={apPlan.Grade.Temperature:F2}");
            Check(Pipeline.Run(apDark, Looks.Auto, asUser, new AdvancedOptions { AutoEnhance = true, AutoStrength = 0 }).Rgba.SequenceEqual(apDark.Rgba), "tự động: mức 0 thì không chỉnh");
            var apHalf = AutoPro.Plan(apDark).Scaled(0.5); var apFull = AutoPro.Plan(apDark);
            Check(Math.Abs(apHalf.Grade.Exposure - apFull.Grade.Exposure * 0.5) < 1e-9, "tự động: kéo thanh mức giảm đúng tỉ lệ");
            // ngược sáng: nửa trên là bầu trời cháy sáng, nửa dưới là vùng tối chứa vật thể
            {
                int bk_bw = 320, bk_bh = 240; var bk_bl = new byte[bk_bw * bk_bh * 4];
                var bk_rnd = new Random(5);
                for (int y = 0; y < bk_bh; y++) for (int x = 0; x < bk_bw; x++)
                {
                    int i = (y * bk_bw + x) * 4; bool sky = y < bk_bh * 0.4;
                    int nz = bk_rnd.Next(-3, 4);
                    byte r = (byte)(sky ? 250 : 32 + nz + x / 20), g = (byte)(sky ? 252 : 46 + nz + x / 25), bk_bb = (byte)(sky ? 255 : 30 + nz);
                    bk_bl[i] = r; bk_bl[i + 1] = g; bk_bl[i + 2] = bk_bb; bk_bl[i + 3] = 255;
                }
                var bk_back = new PixelImage(bk_bw, bk_bh, bk_bl);
                var bk_bPlan = AutoPro.Plan(bk_back);
                Check(bk_bPlan.FillLight > 0.3, "ngược sáng: được nhận ra và bật bù sáng cục bộ", $"fill={bk_bPlan.FillLight:F2}");
                double bk_Lum(PixelImage im, int y0, int y1) { double t = 0; int c = 0; for (int y = y0; y < y1; y++) for (int x = 0; x < im.Width; x++) { int i = (y * im.Width + x) * 4; t += 0.299 * im.Rgba[i] + 0.587 * im.Rgba[i + 1] + 0.114 * im.Rgba[i + 2]; c++; } return t / c / 255; }
                var bk_bOut = Pipeline.Run(bk_back, Looks.Auto, asUser, new AdvancedOptions { AutoEnhance = true, AutoStrength = 1 });
                double bk_darkIn = bk_Lum(bk_back, (int)(bk_bh * 0.5), bk_bh), bk_darkOut = bk_Lum(bk_bOut, (int)(bk_bh * 0.5), bk_bh);
                double bk_skyIn = bk_Lum(bk_back, 0, (int)(bk_bh * 0.3)), bk_skyOut = bk_Lum(bk_bOut, 0, (int)(bk_bh * 0.3));
                Check(bk_darkOut > bk_darkIn * 1.6, "ngược sáng: vùng tối được nâng rõ rệt", $"{bk_darkIn:F3} → {bk_darkOut:F3}");
                Check(bk_skyOut > bk_skyIn - 0.09, "ngược sáng: bầu trời không bị làm tối / xám", $"{bk_skyIn:F3} → {bk_skyOut:F3}");
                var bk_fl = FillLight.Apply(bk_back, 0.8);
                Check(bk_Lum(bk_fl, 0, (int)(bk_bh * 0.3)) >= bk_skyIn - 0.01, "bù sáng cục bộ không bao giờ làm tối vùng sáng");
                Check(FillLight.Apply(bk_back, 0).Rgba.AsSpan().SequenceEqual(bk_back.Rgba), "bù sáng cục bộ mức 0 giữ nguyên ảnh");
                Check(AutoPro.Plan(Landscape(320, 200)).FillLight == 0, "ảnh bình thường không bị bật bù sáng ngược sáng");
            }
            Check(AutoPro.Plan(Landscape(320, 200)).Notes.Count > 0, "tự động: có ghi chú các việc đã làm");
            Check(Pipeline.Run(apDark, Looks.Auto, noInt, apAdv).Rgba.SequenceEqual(apDark.Rgba), "tự động: cường độ 0% trả về ảnh gốc");

            // vật trắng trên nền cỏ xanh phải giữ màu trắng (lỗi cũ: chó trắng thành hồng)
            {
                var lawn = new PixelImage(300, 220); var lr = new Random(4);
                for (int y = 0; y < 220; y++) for (int x = 0; x < 300; x++)
                {
                    int i = (y * 300 + x) * 4, nz = lr.Next(-10, 11); bool white = x > 90 && x < 200 && y > 40 && y < 180;
                    lawn.Rgba[i] = (byte)(white ? 205 + nz : 45 + nz); lawn.Rgba[i + 1] = (byte)(white ? 206 + nz : 88 + nz); lawn.Rgba[i + 2] = (byte)(white ? 208 + nz : 38 + nz); lawn.Rgba[i + 3] = 255;
                }
                (double r, double g, double b) MeanBox(PixelImage im) { double r = 0, g = 0, b = 0; int c = 0; for (int y = 70; y < 150; y++) for (int x = 115; x < 175; x++) { int i = (y * 300 + x) * 4; r += im.Rgba[i]; g += im.Rgba[i + 1]; b += im.Rgba[i + 2]; c++; } return (r / c, g / c, b / c); }
                foreach (var (name, adv) in new[] { ("tự động", apAdv), ("không bật tự động", (AdvancedOptions?)null) })
                {
                    var m = MeanBox(Pipeline.Run(lawn, adv == null ? Looks.Vivid : Looks.Auto, asUser, adv));
                    Check(Math.Max(m.r, Math.Max(m.g, m.b)) - Math.Min(m.r, Math.Min(m.g, m.b)) < 9, $"vật trắng trên cỏ không bị nhuộm màu ({name})", $"{m.r:F0},{m.g:F0},{m.b:F0}");
                }
            }

            // cạnh sáng / tối: phía sáng không có viền trắng, phía tối không có viền đen
            {
                var step = new PixelImage(400, 200);
                for (int y = 0; y < 200; y++) for (int x = 0; x < 400; x++) { int i = (y * 400 + x) * 4; byte v = (byte)(x < 200 ? 60 : 180); step.Rgba[i] = step.Rgba[i + 1] = step.Rgba[i + 2] = v; step.Rgba[i + 3] = 255; }
                var so = Pipeline.Run(step, Looks.Auto, asUser, apAdv);
                int At(int x) => so.Rgba[(100 * 400 + x) * 4];
                Check(Math.Abs(At(203) - At(240)) < 14 && Math.Abs(At(196) - At(160)) < 14, "tự động: không có quầng sáng ở cạnh", $"{At(160)},{At(196)} | {At(203)},{At(240)}");
            }

            // ảnh xem trước (nhỏ) và ảnh xuất ra (lớn) phải giống nhau
            {
                var hiRes = Landscape(1600, 1000);
                var a1 = Pipeline.Run(hiRes, Looks.Auto, asUser, apAdv).Downscale(400); var a2 = Pipeline.Run(hiRes.Downscale(800), Looks.Auto, asUser, apAdv).Downscale(400);
                double df = 0; for (int i = 0; i < a1.Rgba.Length; i++) df += Math.Abs(a1.Rgba[i] - a2.Rgba[i]); df /= a1.Rgba.Length;
                Check(df < 5, "tự động: ảnh xem trước khớp ảnh xuất", $"lệch {df:F2}");
            }

            // khuôn mặt giả: có mắt, miệng và một vết đỏ sẫm trên má
            {
                const int FN = 400; var fi = new PixelImage(FN, FN); var fr = new Random(9);
                void Px(int x, int y, int r, int g, int b) { int i = (y * FN + x) * 4; fi.Rgba[i] = (byte)r; fi.Rgba[i + 1] = (byte)g; fi.Rgba[i + 2] = (byte)b; fi.Rgba[i + 3] = 255; }
                bool In(int x, int y, double cx, double cy, double rx, double ry) => (x - cx) * (x - cx) / (rx * rx) + (y - cy) * (y - cy) / (ry * ry) < 1;
                for (int y = 0; y < FN; y++) for (int x = 0; x < FN; x++)
                {
                    int q = fr.Next(-3, 4);
                    if (!In(x, y, 200, 200, 110, 145)) Px(x, y, 70 + q, 90 + q, 110 + q);
                    else if (In(x, y, 160, 170, 14, 8) || In(x, y, 240, 170, 14, 8)) Px(x, y, 40, 30, 28);
                    else if (In(x, y, 200, 275, 32, 9)) Px(x, y, 160, 70, 70);
                    else if (In(x, y, 140, 225, 5, 5)) Px(x, y, 180, 125, 108);
                    else Px(x, y, 205 + q, 160 + q, 138 + q);
                }
                var fb = new FaceBox(0.225f, 0.1375f, 0.55f, 0.725f, 0.95f, new[] { (0.40f, 0.425f), (0.60f, 0.425f), (0.50f, 0.55f), (0.42f, 0.6875f), (0.58f, 0.6875f) });
                var fo = FaceRetouch.Apply(fi, new[] { fb }, 0.8);
                int G(PixelImage im, int x, int y) => im.Rgba[(y * FN + x) * 4 + 1];
                Check(G(fo, 140, 225) > 140, "làm đẹp da: vết trên má được xóa", $"{G(fi, 140, 225)} → {G(fo, 140, 225)}");
                Check(Math.Abs(G(fo, 160, 170) - G(fi, 160, 170)) < 4 && Math.Abs(G(fo, 200, 275) - G(fi, 200, 275)) < 4, "làm đẹp da: mắt và miệng giữ nguyên");
                Check(G(fo, 20, 20) == G(fi, 20, 20), "làm đẹp da: nền ngoài mặt không đổi");
                Check(ReferenceEquals(FaceRetouch.Apply(fi, null, 0.8), fi), "không có khuôn mặt thì không làm da");
                var dim = fi.Clone(); for (int i = 0; i < dim.Rgba.Length; i++) if (i % 4 != 3) dim.Rgba[i] = (byte)(dim.Rgba[i] * 0.4);
                var litFace = Pipeline.Run(dim, Looks.Auto, asUser, new AdvancedOptions { AutoEnhance = true, FaceFinder = _ => new[] { fb } });
                Check(G(litFace, 200, 215) > G(dim, 200, 215) * 1.6, "tự động: mặt tối được làm sáng rõ", $"{G(dim, 200, 215)} → {G(litFace, 200, 215)}");
            }

            // đọc kết quả mô hình khuôn mặt: một ô có điểm cao, một ô trùng bị loại
            {
                var outp = new Dictionary<string, float[]>();
                foreach (int st in new[] { 8, 16, 32 }) { int c = 640 / st * (640 / st); outp["cls_" + st] = new float[c]; outp["obj_" + st] = new float[c]; outp["bbox_" + st] = new float[c * 4]; outp["kps_" + st] = new float[c * 10]; }
                foreach (var (cell, sc) in new[] { (10 * 20 + 10, 0.95f), (10 * 20 + 11, 0.85f) }) { outp["cls_32"][cell] = sc; outp["obj_32"][cell] = sc; outp["bbox_32"][cell * 4 + 2] = outp["bbox_32"][cell * 4 + 3] = MathF.Log(4); }
                var fd = FaceDecoder.Decode(k => outp[k], 640, 320);
                Check(fd.Count == 1 && Math.Abs(fd[0].X + fd[0].W / 2 - 0.5f) < 1e-3 && Math.Abs(fd[0].H - 128f / 320) < 1e-3, "đọc khuôn mặt từ mô hình: đúng vị trí, bỏ khung trùng", $"{fd.Count}");
            }
        }


        Console.WriteLine("Xóa người / vật lớn (PatchInpaint)");
        {
            // nền có hoa văn: các vạch chéo màu + nhiễu nhẹ
            var tex = new PixelImage(360, 260); var trnd = new Random(3);
            for (int y = 0; y < 260; y++) for (int x = 0; x < 360; x++)
            {
                int i = (y * 360 + x) * 4; double v = Math.Sin((x + y) * 0.45) * 0.5 + 0.5;
                tex.Rgba[i] = (byte)(60 + 140 * v + trnd.Next(-4, 5)); tex.Rgba[i + 1] = (byte)(120 + 60 * v + trnd.Next(-4, 5)); tex.Rgba[i + 2] = (byte)(40 + 30 * v + trnd.Next(-4, 5)); tex.Rgba[i + 3] = 255;
            }
            var hole = new byte[360 * 260];
            for (int y = 80; y < 190; y++) for (int x = 130; x < 220; x++) hole[y * 360 + x] = 255;
            var withObj = tex.Clone();
            for (int y = 80; y < 190; y++) for (int x = 130; x < 220; x++) { int i = (y * 360 + x) * 4; withObj.Rgba[i] = 250; withObj.Rgba[i + 1] = 20; withObj.Rgba[i + 2] = 20; }
            var swp = Stopwatch.StartNew();
            var patched = PatchInpaint.Remove(withObj, hole);
            long ms = swp.ElapsedMilliseconds;
            var simple = Inpaint.Remove(withObj, hole);
            double Mae(PixelImage a, PixelImage b) { double t = 0; int n = 0; for (int y = 85; y < 185; y++) for (int x = 135; x < 215; x++) { int i = (y * 360 + x) * 4; t += Math.Abs(a.Rgba[i] - b.Rgba[i]) + Math.Abs(a.Rgba[i + 1] - b.Rgba[i + 1]); n += 2; } return t / n; }
            double mp = Mae(patched, tex), ms2 = Mae(simple, tex);
            Check(mp < ms2 * 0.8, "PatchInpaint: tái tạo hoa văn tốt hơn cách tô mờ", $"patch={mp:F1} mờ={ms2:F1}");
            Check(patched.Rgba[(135 * 360 + 175) * 4] < 240 || patched.Rgba[(135 * 360 + 175) * 4 + 1] > 60, "PatchInpaint: vật bị xóa không còn màu đỏ chói");
            bool outsideSame = true;
            for (int y = 0; y < 260 && outsideSame; y++) for (int x = 0; x < 360; x++)
                if ((x < 100 || x > 250 || y < 50 || y > 220) && !(patched.Rgba[(y * 360 + x) * 4] == withObj.Rgba[(y * 360 + x) * 4])) { outsideSame = false; break; }
            Check(outsideSame, "PatchInpaint: vùng xa chỗ xóa giữ nguyên từng điểm ảnh");
            Check(ms < 15000, "PatchInpaint: thời gian chấp nhận được", $"{ms} ms");
            var corner = new byte[360 * 260]; for (int y = 0; y < 60; y++) for (int x = 0; x < 70; x++) corner[y * 360 + x] = 255;
            Check(PatchInpaint.Remove(withObj, corner).Width == 360, "PatchInpaint: vùng xóa sát góc ảnh không lỗi");
            Check(ReferenceEquals(PatchInpaint.Remove(withObj, new byte[360 * 260]), withObj), "PatchInpaint: mặt nạ rỗng thì không đổi");
            var tiny = new PixelImage(20, 20); var tm = new byte[400]; for (int i = 100; i < 200; i++) tm[i] = 255;
            Check(PatchInpaint.Remove(tiny, tm).Width == 20, "PatchInpaint: ảnh quá nhỏ vẫn chạy (dùng cách tô đơn giản)");
            var allHole = new byte[360 * 260]; Array.Fill(allHole, (byte)255);
            Check(PatchInpaint.Remove(withObj, allHole).Width == 360, "PatchInpaint: xóa toàn bộ ảnh không sập");
        }


        Console.WriteLine("Chọn vùng (người)");
        {
            int rw = 60, rh = 40; var rm = new byte[rw * rh];
            for (int y = 5; y < 20; y++) for (int x = 5; x < 20; x++) rm[y * rw + x] = 255;          // vùng 1
            for (int y = 10; y < 35; y++) for (int x = 35; x < 55; x++) rm[y * rw + x] = 255;        // vùng 2 (lớn hơn)
            rm[38 * rw + 2] = 255;                                                                     // chấm nhiễu
            var lab = Regions.Label(rm, rw, rh, 20, out int cnt);
            Check(cnt == 2 && lab[38 * rw + 2] == 0, "vùng: tách 2 vùng, bỏ chấm nhiễu", $"đếm={cnt}");
            int l1 = Regions.FindAt(lab, rw, rh, 10, 10, 5), l2 = Regions.FindAt(lab, rw, rh, 40, 20, 5);
            Check(l1 != 0 && l2 != 0 && l1 != l2, "vùng: bấm vào từng vùng trả đúng nhãn");
            Check(Regions.FindAt(lab, rw, rh, 22, 12, 6) == l1 && Regions.FindAt(lab, rw, rh, 28, 30, 3) == 0, "vùng: bấm gần thì chọn vùng gần nhất, xa thì không chọn");
            var sel = Regions.Extract(lab, new HashSet<int> { l2 });
            Check(sel[20 * rw + 40] == 255 && sel[10 * rw + 10] == 0, "vùng: trích đúng vùng đã chọn");
        }


        Console.WriteLine("Lịch sử, EXIF, hủy xử lý");
        {
            var hist = new UndoHistory<int>(5);
            hist.Reset(0);
            hist.Push(1, "a"); hist.Push(2, "b"); hist.Push(2, "trùng");
            Check(hist.Count == 3 && hist.Current == 2, "lịch sử: bỏ qua trạng thái trùng");
            Check(hist.Undo() == 1 && hist.Undo() == 0 && !hist.CanUndo, "lịch sử: hoàn tác tới bước đầu thì dừng");
            Check(hist.Redo() == 1 && hist.CanRedo, "lịch sử: làm lại");
            hist.Push(9, "rẽ nhánh");
            Check(!hist.CanRedo && hist.Count == 3 && hist.Current == 9, "lịch sử: sửa sau khi hoàn tác thì bỏ các bước làm lại cũ");
            Check(hist.JumpTo(0) == 0 && hist.Index == 0, "lịch sử: nhảy tới bước bất kỳ");
            for (int i = 100; i < 110; i++) hist.Push(i, "x" + i);
            Check(hist.Count == 5 && hist.Current == 109, "lịch sử: giới hạn dung lượng, giữ bước mới nhất");
            bool undoThrew = false; var h2 = new UndoHistory<int>(); h2.Reset(1);
            try { h2.Undo(); } catch (InvalidOperationException) { undoThrew = true; }
            Check(undoThrew, "lịch sử: hoàn tác khi hết bước thì báo lỗi rõ ràng");

            // ảnh chụp thông số (EditSnapshot) dùng cho Hoàn tác / Làm lại / Lịch sử
            var snapA = new EditSnapshot(new Dictionary<string, string> { ["ExposureSlider"] = EditSnapshot.Format(10), ["look"] = "2", ["StraightenCheck"] = "0" });
            var snapB = new EditSnapshot(new Dictionary<string, string> { ["look"] = "2", ["StraightenCheck"] = "0", ["ExposureSlider"] = EditSnapshot.Format(10) });
            var snapC = new EditSnapshot(new Dictionary<string, string> { ["ExposureSlider"] = EditSnapshot.Format(12.5), ["look"] = "3", ["StraightenCheck"] = "0" });
            Check(snapA.Equals(snapB) && snapA.GetHashCode() == snapB.GetHashCode(), "ảnh chụp thông số: bằng nhau không phụ thuộc thứ tự");
            var dAC = snapA.Diff(snapC);
            Check(dAC.Count == 2 && dAC.Contains("ExposureSlider") && dAC.Contains("look"), "ảnh chụp thông số: chỉ ra đúng thông số đã đổi");
            Check(Math.Abs(snapC.GetDouble("ExposureSlider") - 12.5) < 1e-12 && snapC.GetDouble("none", 7) == 7, "ảnh chụp thông số: đọc số, có giá trị mặc định");
            var sh = new UndoHistory<EditSnapshot>(50);
            sh.Reset(snapA, "Ban đầu"); sh.Push(snapB, "trùng"); sh.Push(snapC, "đổi");
            Check(sh.Count == 2 && sh.Undo().Equals(snapA) && sh.Redo().Equals(snapC), "lịch sử thông số: bỏ trùng, hoàn tác và làm lại đúng");

            // EXIF: JPEG giả có JFIF + APP1 Exif (little-endian, Orientation = 6) + dữ liệu ảnh
            byte[] MakeJpeg(bool withExif, byte orientation)
            {
                var m = new List<byte> { 0xFF, 0xD8, 0xFF, 0xE0, 0x00, 0x10, (byte)'J', (byte)'F', (byte)'I', (byte)'F', 0, 1, 1, 0, 0, 1, 0, 1, 0, 0 };
                if (withExif)
                {
                    var tiff = new List<byte> { (byte)'I', (byte)'I', 0x2A, 0, 8, 0, 0, 0, 1, 0, 0x12, 0x01, 3, 0, 1, 0, 0, 0, orientation, 0, 0, 0, 0, 0, 0, 0 };
                    int len = 2 + 6 + tiff.Count;
                    m.AddRange(new byte[] { 0xFF, 0xE1, (byte)(len >> 8), (byte)len, (byte)'E', (byte)'x', (byte)'i', (byte)'f', 0, 0 });
                    m.AddRange(tiff);
                }
                m.AddRange(new byte[] { 0xFF, 0xDB, 0, 4, 1, 2, 0xFF, 0xDA, 0, 4, 9, 9, 0x11, 0x22, 0xFF, 0xD9 });
                return m.ToArray();
            }
            var orig = MakeJpeg(true, 6);
            var exp = JpegMetadata.ExtractExif(orig);
            Check(exp != null && exp.Length > 20, "EXIF: tìm thấy đoạn APP1 trong ảnh gốc");
            Check(JpegMetadata.ExtractExif(MakeJpeg(false, 1)) == null, "EXIF: ảnh không có EXIF thì trả null");
            var reset = JpegMetadata.ResetOrientation(exp!);
            Check(reset[10 + 8 + 2 + 2 + 8 + 2 + 2 - 2 + 0] == 1 || reset.AsSpan().IndexOf(new byte[] { 0x12, 0x01, 3, 0, 1, 0, 0, 0, 1, 0 }) > 0, "EXIF: đặt hướng ảnh về 1");
            Check(exp.AsSpan().IndexOf(new byte[] { 0x12, 0x01, 3, 0, 1, 0, 0, 0, 6, 0 }) > 0, "EXIF: không sửa bản gốc (chỉ sửa bản sao)");
            var outJpeg = MakeJpeg(false, 1);
            var merged = JpegMetadata.CopyExif(orig, outJpeg);
            var exBack = JpegMetadata.ExtractExif(merged);
            Check(exBack != null && exBack.Length == exp.Length && merged[0] == 0xFF && merged[1] == 0xD8 && merged[2] == 0xFF && merged[3] == 0xE0, "EXIF: sao sang ảnh xuất, JFIF vẫn đứng trước");
            Check(merged.AsSpan().IndexOf(new byte[] { 0xFF, 0xDA }) > 0 && merged[^2] == 0xFF && merged[^1] == 0xD9 && merged.Length == outJpeg.Length + exp.Length, "EXIF: dữ liệu ảnh còn nguyên");
            var twice = JpegMetadata.CopyExif(orig, merged);
            Check(twice.Length == merged.Length, "EXIF: sao hai lần không nhân đôi đoạn Exif");
            Check(JpegMetadata.CopyExif(MakeJpeg(false, 1), outJpeg).Length == outJpeg.Length, "EXIF: gốc không có EXIF thì giữ nguyên ảnh xuất");
            Check(JpegMetadata.ExtractExif(new byte[] { 1, 2, 3 }) == null, "EXIF: dữ liệu không phải JPEG không gây lỗi");

            // Hủy giữa chừng + kế hoạch tự động chỉ phân tích một lần
            var cimg = new PixelImage(600, 400);
            for (int i = 0; i < cimg.Rgba.Length; i += 4) { cimg.Rgba[i] = 100; cimg.Rgba[i + 1] = 120; cimg.Rgba[i + 2] = 140; cimg.Rgba[i + 3] = 255; }
            using var cancelSrc = new CancellationTokenSource(); cancelSrc.Cancel();
            bool cancelled = false;
            try { Pipeline.Run(cimg, Looks.Auto, null, new AdvancedOptions { Denoise = 0.5, Sharpen = 0.5 }, null, null, cancelSrc.Token); } catch (OperationCanceledException) { cancelled = true; }
            Check(cancelled, "hủy xử lý: ném OperationCanceledException khi đã hủy");
            int plans = 0;
            var withPlan = Pipeline.Run(cimg, Looks.Auto, null, new AdvancedOptions { AutoEnhance = true }, null, null, default, _ => plans++);
            var noCb = Pipeline.Run(cimg, Looks.Auto, null, new AdvancedOptions { AutoEnhance = true });
            Check(plans == 1 && withPlan.Rgba.AsSpan().SequenceEqual(noCb.Rgba), "tự động: chỉ phân tích một lần, kết quả giống hệt khi không có callback");
        }

        Console.WriteLine("Cứu ảnh mờ, ảnh tối");
        {
            // ô bàn cờ lệch hàng: nhiều cạnh rõ, làm mờ được theo mức biết trước
            PixelImage Edges(int w, int h, int lo, int hi)
            {
                var e = new PixelImage(w, h);
                for (int y = 0; y < h; y++) for (int x = 0; x < w; x++)
                {
                    int i = (y * w + x) * 4; byte v = (byte)(((x + y / 5) / 37 + y / 41) % 2 == 0 ? lo : hi);
                    e.Rgba[i] = v; e.Rgba[i + 1] = v; e.Rgba[i + 2] = (byte)(v * 3 / 4); e.Rgba[i + 3] = 255;
                }
                return e;
            }
            var crisp = Edges(500, 380, 60, 190);
            var blur1 = new PixelImage(500, 380, BoxBlur.Apply(crisp.Rgba, 500, 380, 2, 3));   // sigma khoảng 2,4
            var blur2 = new PixelImage(500, 380, BoxBlur.Apply(crisp.Rgba, 500, 380, 4, 3)); // sigma khoảng 4,5
            double b0 = Restore.EstimateBlur(crisp), b1 = Restore.EstimateBlur(blur1), b2 = Restore.EstimateBlur(blur2);
            Check(b0 < 0.8 && b1 > 1.6 && b1 < 3.2 && b2 > 3.4 && b2 < 5.6, $"đo độ nhòe đúng mức ({b0:0.0} / {b1:0.0} / {b2:0.0})");

            // mạng giả: phóng to 4 lần bằng cách lặp điểm. Ghép ô phải trả lại đúng ảnh, không lệch, không lộ đường nối.
            int calls = 0;
            float[] Repeat(float[] rgb, int w, int h)
            {
                calls++;
                var o = new float[rgb.Length * 16];
                for (int c = 0; c < 3; c++) for (int y = 0; y < h * 4; y++) for (int x = 0; x < w * 4; x++)
                    o[(c * h * 4 + y) * w * 4 + x] = rgb[(c * h + y / 4) * w + x / 4];
                return o;
            }
            int MaxDiff(PixelImage p, PixelImage q) { int m = 0; for (int i = 0; i < p.Rgba.Length; i++) m = Math.Max(m, Math.Abs(p.Rgba[i] - q.Rgba[i])); return m; }
            crisp.Rgba[3] = 77;
            var same = Restore.Run(crisp, Repeat, 0);
            Check(calls == 6 && same.Rgba[3] == 77 && MaxDiff(same, crisp) <= 1, $"ghép ô: khớp từng điểm với ảnh gốc, giữ độ trong suốt (lệch {MaxDiff(same, crisp)})");
            var smooth = Restore.Run(blur2, Repeat, b2);
            Check(smooth.Width == 500 && smooth.Height == 380 && MaxDiff(smooth, blur2) < 40, "ảnh nhòe: xử lý ở cỡ nhỏ rồi trả về đúng kích thước, không lệch vị trí");
            var capped = Restore.Run(crisp, Repeat, 0, 30_000);
            Check(MaxDiff(capped, crisp) <= 45, $"ảnh nét nhưng bị giới hạn cỡ: chi tiết thật được trả lại (lệch {MaxDiff(capped, crisp)})");
            using (var stop = new CancellationTokenSource())
            {
                bool stopped = false; stop.Cancel();
                try { Restore.Run(crisp, Repeat, 0, ct: stop.Token); } catch (OperationCanceledException) { stopped = true; }
                Check(stopped, "làm nét: dừng được giữa chừng");
            }
            Check(MaxDiff(Restore.Blend(crisp, blur1, 0), crisp) == 0 && ReferenceEquals(Restore.Blend(crisp, blur1, 1), blur1), "mức làm nét 0% là ảnh gốc, 100% là bản AI");

            // phóng to
            Check(Restore.EnlargedSize(500, 380, 2, 1e9) == (1000, 760) && Restore.EnlargedSize(4000, 3000, 4, 48e6) == (8000, 6000)
                && Restore.EnlargedSize(9000, 8000, 2, 48e6) == (9000, 8000), "cỡ phóng to: đúng số lần, có giới hạn, không bao giờ nhỏ hơn gốc");
            var slope = new PixelImage(300, 280);   // dốc đều, không cạnh: lệch vị trí nửa điểm là thấy ngay
            for (int y = 0; y < 280; y++) for (int x = 0; x < 300; x++) { int i = (y * 300 + x) * 4; slope.Rgba[i] = (byte)(x * 0.8); slope.Rgba[i + 1] = (byte)(y * 0.8); slope.Rgba[i + 2] = 90; slope.Rgba[i + 3] = 255; }
            var x2 = Restore.Enlarge(slope, Repeat, 2, 1e9, 1e9);
            Check(x2.Width == 600 && x2.Height == 560 && MaxDiff(x2.Downscale(300), slope) <= 1 && x2.Rgba[3] == 255, "phóng to 2 lần: thu lại thì khớp ảnh gốc, không lệch vị trí");
            Check(ReferenceEquals(Restore.Enlarge(crisp, Repeat, 2, 100, 1e9), crisp), "phóng to: ảnh đã quá lớn thì giữ nguyên");

            // khử nhòe rung tay: mạng giả trả lại đúng ô nhận được
            bool square = true;
            float[] Echo(float[] rgb, int w, int h) { square &= w == Restore.MotionTile && h == Restore.MotionTile; return rgb; }
            var still = Restore.RemoveMotion(crisp, Echo, 1e9, out double shrink1);
            Check(square && shrink1 == 1 && MaxDiff(still, crisp) == 0, "khử rung tay: ô luôn đủ cỡ, ghép lại khớp từng điểm");
            Restore.RemoveMotion(crisp, Echo, 47_500, out double shrink2);
            Check(Math.Abs(shrink2 - 2) < 0.01, "khử rung tay: báo đúng số lần đã thu nhỏ");

            // phục hồi khuôn mặt: mặt nghiêng, nhỏ
            FaceBox Face(double scale, double angle, double cx, double cy)
            {
                (double X, double Y)[] std = { (192.98, 239.95), (318.90, 240.19), (256.63, 314.02), (201.26, 371.41), (313.09, 371.15) };
                var pts = std.Select(q => ((float)((cx + scale * ((q.X - 256) * Math.Cos(angle) - (q.Y - 256) * Math.Sin(angle))) / 500),
                    (float)((cy + scale * ((q.X - 256) * Math.Sin(angle) + (q.Y - 256) * Math.Cos(angle))) / 380))).ToArray();
                float fw = (float)(260 * scale / 500), fh = (float)(330 * scale / 380);
                return new FaceBox((float)(cx / 500) - fw / 2, (float)(cy / 380) - fh / 2, fw, fh, 0.9f, pts);
            }
            var leaning = Face(0.3, 0.4, 260, 190);
            var pose = FaceRestore.Align(leaning, 500, 380);
            var mid = pose.Map(256, 256); var undone = pose.Inverse(mid.X, mid.Y);
            Check(Math.Abs(pose.Scale - 0.3) < 0.002 && Math.Abs(mid.X - 260) < 0.2 && Math.Abs(mid.Y - 190) < 0.2 && Math.Abs(undone.X - 256) < 0.01, "căn khuôn mặt nghiêng về khung chuẩn đúng vị trí, đúng cỡ");
            var echoFace = FaceRestore.Apply(blur2, new[] { leaning }, t => t);
            Check(MaxDiff(echoFace, blur2) <= 6, $"dán khuôn mặt lại đúng chỗ (lệch {MaxDiff(echoFace, blur2)})");
            var white = FaceRestore.Apply(blur2, new[] { leaning }, t => Enumerable.Repeat(1f, t.Length).ToArray());
            int At(PixelImage p, int x, int y) => p.Rgba[(y * 500 + x) * 4];
            Check(At(white, 260, 190) == 255 && At(white, 20, 20) == At(blur2, 20, 20) && At(white, 470, 350) == At(blur2, 470, 350), "phục hồi mặt: chỉ đổi trong vùng mặt");
            Check(FaceRestore.Pick(new[] { Face(2.0, 0, 250, 190) }, 500, 380).Count == 0 && ReferenceEquals(FaceRestore.Apply(blur2, Array.Empty<FaceBox>(), t => t), blur2), "mặt đã lớn và rõ hoặc không có mặt: để nguyên");

            // làm gọn tóc: đầu vẽ tay, mạng giả trả đúng vùng đã vẽ (tóc phủ quanh mặt, nền trơn)
            {
                const int S = 400;
                bool InFace(double x, double y) => Math.Pow((x - 200) / 58, 2) + Math.Pow((y - 200) / 75, 2) < 1;
                bool InHair(double x, double y) => !InFace(x, y) && y < 230 && Math.Pow((x - 200) / 88, 2) + Math.Pow((y - 185) / 98, 2) < 1;
                var head = new PixelImage(S, S);
                for (int y = 0; y < S; y++) for (int x = 0; x < S; x++)
                {
                    int i = (y * S + x) * 4; var (r, g, b) = InFace(x, y) ? (215, 170, 150) : InHair(x, y) ? (45, 35, 30) : (150, 165, 175);
                    head.Rgba[i] = (byte)r; head.Rgba[i + 1] = (byte)g; head.Rgba[i + 2] = (byte)b; head.Rgba[i + 3] = 255;
                }
                var fly = head.Clone(); var onAir = new List<int>(); var onBrow = new List<int>();
                void Strand(int x, int y, List<int> to, bool count) { int i = (y * S + x) * 4; fly.Rgba[i] = 45; fly.Rgba[i + 1] = 35; fly.Rgba[i + 2] = 30; if (count) to.Add(i); }
                for (int t = 0; t < 34; t++) { Strand(262 + t, 118 - t, onAir, t > 4); Strand(263 + t, 118 - t, onAir, t > 4); }
                for (int t = 0; t < 26; t++) { Strand(196 + t / 3, 124 + t, onBrow, t > 14); Strand(197 + t / 3, 124 + t, onBrow, t > 14); }
                var box = new FaceBox(142f / S, 125f / S, 116f / S, 150f / S, 0.9f, new[] { (176f / S, 190f / S), (224f / S, 190f / S), (200f / S, 215f / S), (180f / S, 240f / S), (220f / S, 240f / S) });
                // khung cắt quanh đầu, tính như trong HairTidy
                double side = Math.Max(116, 150 * 0.8), cx0 = (int)(200 - side * 2), cx1 = (int)(200 + side * 2), cy0 = Math.Max(0, (int)(125 - side * 1.2)), cy1 = Math.Min(S, (int)(125 + side * 2.8));
                cx0 = Math.Max(0, cx0); cx1 = Math.Min(S, cx1);
                float[] Parse(float[] rgb)
                {
                    int N = HairTidy.ModelSize; var o = new float[N * N * 6];
                    for (int y = 0; y < N; y++) for (int x = 0; x < N; x++)
                    {
                        double px = cx0 + (x + 0.5) * (cx1 - cx0) / N, py = cy0 + (y + 0.5) * (cy1 - cy0) / N;
                        bool lock_ = InFace(px, py) && py < 152 && Math.Abs(px - 196 - (py - 124) / 3) < 2.5;
                        o[(y * N + x) * 6 + (lock_ || InHair(px, py) ? 1 : InFace(px, py) ? 3 : 0)] = 12;
                    }
                    return o;
                }
                var tidy = HairTidy.Apply(fly, new[] { box }, Parse, out int people);
                double Off(PixelImage p, List<int> at) => at.Average(i => Math.Abs(p.Rgba[i] - head.Rgba[i]));
                Check(people == 1 && Off(tidy, onAir) < 12, $"làm gọn tóc: sợi bay trên nền được xóa (lệch {Off(fly, onAir):0} còn {Off(tidy, onAir):0})");
                Check(Off(tidy, onBrow) < 30, $"làm gọn tóc: tóc con trên trán được xóa (lệch {Off(fly, onBrow):0} còn {Off(tidy, onBrow):0})");
                bool kept = true;
                for (int y = 0; y < S; y++) for (int x = 0; x < S; x++)
                    if (y > 180 && InFace(x, y) || Math.Pow((x - 200) / 80.0, 2) + Math.Pow((y - 185) / 90.0, 2) < 1 && InHair(x, y)) kept &= tidy.Rgba[(y * S + x) * 4] == fly.Rgba[(y * S + x) * 4];
                Check(kept, "làm gọn tóc: khối tóc chính, mắt, mũi, miệng giữ nguyên từng điểm");
                Check(ReferenceEquals(HairTidy.Apply(fly, Array.Empty<FaceBox>(), Parse, out int nobody), fly) && nobody == 0, "làm gọn tóc: không có mặt thì trả lại chính ảnh đó");
                Check(ReferenceEquals(HairTidy.Apply(fly, new[] { box }, r => new float[256 * 256 * 6], out _), fly), "làm gọn tóc: mô hình không thấy tóc thì để nguyên");
            }

            double AvgGreen(PixelImage p) { double m = 0; for (int i = 0; i < p.Rgba.Length; i += 4) m += p.Rgba[i + 1]; return m / (p.Rgba.Length / 4); }
            var night = Edges(400, 300, 10, 40); var day = Edges(400, 300, 120, 220);
            double lvNight = LowLight.Suggest(night), lvDay = LowLight.Suggest(day);
            Check(lvNight >= 0.6 && lvDay < 0.08, $"đo ảnh tối: đêm {lvNight:0.00}, ngày {lvDay:0.00}");
            var brightened = LowLight.Apply(night, lvNight);
            Check(AvgGreen(brightened) > AvgGreen(night) * 2, $"ảnh tối sáng lên rõ rệt ({AvgGreen(night):0} thành {AvgGreen(brightened):0})");
            var dayLit = LowLight.Apply(day, 0.8);
            bool noBurn = true; for (int i = 0; i < day.Rgba.Length; i += 4) if (dayLit.Rgba[i] > 252 || dayLit.Rgba[i] + 1 < day.Rgba[i]) noBurn = false;
            Check(noBurn, "vùng đã sáng: không cháy trắng, không bị tối đi");
            var viaPipe = Pipeline.Run(night, Looks.Auto, new ProcessOptions { Intensity = 0 }, new AdvancedOptions { LowLight = lvNight });
            Check(viaPipe.Rgba.AsSpan().SequenceEqual(brightened.Rgba) && !new AdvancedOptions { LowLight = 0.3 }.IsEmpty, "làm sáng ảnh tối có trong chuỗi xử lý");
        }

        Console.WriteLine("Hiệu năng (ảnh 12 MP)");
        var huge = Landscape(4000, 3000);
        var sw = Stopwatch.StartNew();
        PhotoProcessor.Apply(huge, Looks.Cinematic);
        long t1 = sw.ElapsedMilliseconds;
        sw.Restart();
        Pipeline.Run(huge, Looks.Landscape, null, new AdvancedOptions { Dehaze = 0.6, Sky = SkyMode.Replace, Style = prof });
        long t2 = sw.ElapsedMilliseconds;
        sw.Restart();
        Pipeline.Run(huge, Looks.Vivid, null, new AdvancedOptions { Denoise = 0.8, LocalTone = 0.6, SkinSmooth = 0.5, AutoEnhance = true },
            new ToolOptions { Straighten = true, CropAspect = 0.8, Frame = FrameStyle.WhiteThin });
        long t3 = sw.ElapsedMilliseconds;
        Console.WriteLine($"       cinematic: {t1} ms, đầy đủ nâng cao: {t2} ms, công cụ mới: {t3} ms (CPU {Environment.ProcessorCount} nhân)");
        Check(t1 < 30000 && t2 < 90000 && t3 < 120000, "thời gian chấp nhận được");

        Console.WriteLine($"\nKết quả: {passed} đạt, {failed} lỗi");
        return failed == 0 ? 0 : 1;
    }
}
