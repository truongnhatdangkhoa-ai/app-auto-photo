using System.Diagnostics;
using Snapo.Core;

// Công cụ kiểm tra tự động cho Snapo.Core (không cần gói NuGet nào).
//   dotnet run --project tests/Snapo.Core.SelfTest                       -> chạy toàn bộ kiểm tra
//   dotnet run --project tests/Snapo.Core.SelfTest -- process in.rgba W H look intensity out.rgba [dehaze] [sky:none|enhance|replace] [ref.rgba RW RH]
if (args.Length > 0 && args[0] == "process") return RawTool.Run(args);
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

        Console.WriteLine("Hiệu năng (ảnh 12 MP)");
        var huge = Landscape(4000, 3000);
        var sw = Stopwatch.StartNew();
        PhotoProcessor.Apply(huge, Looks.Cinematic);
        long t1 = sw.ElapsedMilliseconds;
        sw.Restart();
        Pipeline.Run(huge, Looks.Landscape, null, new AdvancedOptions { Dehaze = 0.6, Sky = SkyMode.Replace, Style = prof });
        long t2 = sw.ElapsedMilliseconds;
        Console.WriteLine($"       cinematic: {t1} ms, đầy đủ nâng cao: {t2} ms (CPU {Environment.ProcessorCount} nhân)");
        Check(t1 < 30000 && t2 < 90000, "thời gian chấp nhận được");

        Console.WriteLine($"\nKết quả: {passed} đạt, {failed} lỗi");
        return failed == 0 ? 0 : 1;
    }
}
