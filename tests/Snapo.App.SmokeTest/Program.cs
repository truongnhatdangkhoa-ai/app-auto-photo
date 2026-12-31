using Avalonia;
using Avalonia.Controls;
using Avalonia.Headless;
using Avalonia.Threading;
using Snapo.App;
using Snapo.Core;
using Snapo.Imaging;

// Kiểm tra giao diện không cần màn hình: dựng cửa sổ thật, nạp ảnh, chụp ảnh màn hình, thử đọc/ghi ảnh.
//   dotnet run --project tests/Snapo.App.SmokeTest -c Release -- shots
string outDir = args.Length > 0 ? args[0] : "shots";
Directory.CreateDirectory(outDir);
int failures = 0;

void Check(bool ok, string name)
{
    Console.WriteLine((ok ? "  OK   " : "  FAIL ") + name);
    if (!ok) failures++;
}

void Pump(int ms)
{
    var end = DateTime.UtcNow.AddMilliseconds(ms);
    while (DateTime.UtcNow < end) { Dispatcher.UIThread.RunJobs(); Thread.Sleep(15); }
}

void PumpUntil(Task t, int timeoutMs)
{
    var end = DateTime.UtcNow.AddMilliseconds(timeoutMs);
    while (!t.IsCompleted && DateTime.UtcNow < end) { Dispatcher.UIThread.RunJobs(); Thread.Sleep(15); }
    if (t.IsFaulted) throw t.Exception!;
}

PixelImage Scene(int w, int h)
{
    var img = new PixelImage(w, h);
    var rnd = new Random(7);
    for (int y = 0; y < h; y++)
        for (int x = 0; x < w; x++)
        {
            int i = (y * w + x) * 4;
            double fy = (double)y / h, hill = 0.58 + 0.07 * Math.Sin(x * 5.0 / w);
            double r, g, b;
            if (fy < hill) { r = 120 + 60 * fy; g = 170 + 50 * fy; b = 225 - 10 * fy; }
            else { r = 70 - 20 * fy + rnd.Next(-6, 6); g = 135 - 40 * fy + rnd.Next(-8, 8); b = 60 + rnd.Next(-5, 5); }
            // hơi mờ như ảnh chụp điện thoại
            r = r * 0.82 + 30; g = g * 0.82 + 30; b = b * 0.82 + 32;
            img.Rgba[i] = (byte)Math.Clamp(r, 0, 255); img.Rgba[i + 1] = (byte)Math.Clamp(g, 0, 255);
            img.Rgba[i + 2] = (byte)Math.Clamp(b, 0, 255); img.Rgba[i + 3] = 255;
        }
    return img;
}

Console.WriteLine("Đọc / ghi ảnh (SkiaSharp)");
var scene = Scene(640, 400);
foreach (var fmt in new[] { OutputFormat.Jpeg, OutputFormat.Png })
{
    var bytes = ImageCodec.Encode(scene, fmt);
    var back = ImageCodec.Load(new MemoryStream(bytes));
    Check(back.Width == scene.Width && back.Height == scene.Height, $"{fmt}: ghi rồi đọc lại đúng kích thước");
    double diff = 0;
    for (int i = 0; i < scene.Rgba.Length; i += 4) diff += Math.Abs(scene.Rgba[i] - back.Rgba[i]) + Math.Abs(scene.Rgba[i + 1] - back.Rgba[i + 1]);
    diff /= scene.Rgba.Length / 4 * 2.0;
    Check(fmt == OutputFormat.Png ? diff < 0.01 : diff < 6, $"{fmt}: màu sau khi đọc lại khớp (lệch {diff:F2})");
}
var stampImg = TextStamp.Render("Đà Lạt 2026 - Snapo");
int opaque = 0, whitish = 0;
for (int i = 0; i < stampImg.Rgba.Length; i += 4) { if (stampImg.Rgba[i + 3] > 200) { opaque++; if (stampImg.Rgba[i] > 200 && stampImg.Rgba[i + 1] > 200) whitish++; } }
Check(stampImg.Width > 100 && stampImg.Height > 40 && opaque > 500 && whitish > 200, $"vẽ chữ đóng dấu có dấu tiếng Việt ({stampImg.Width}x{stampImg.Height}, {opaque} điểm đặc)");
var stamped = Pipeline.Run(scene, Looks.Auto, null, null, new ToolOptions { Watermark = stampImg, Frame = FrameStyle.Polaroid, CropAspect = 1.0 });
Check(stamped.Width > 100 && stamped.Height > stamped.Width - 50, "chuỗi xử lý với chữ đóng dấu + khung + cắt");
Check(ImageCodec.IsSupported("IMG_0001.JPG") && !ImageCodec.IsSupported("note.txt"), "nhận đúng đuôi file ảnh");

// Mô hình khuôn mặt đóng gói trong app, thử trên ảnh thật (chân dung của NASA, phạm vi công cộng)
{
    var nasa = ImageCodec.Load(File.OpenRead(Path.Combine(AppContext.BaseDirectory, "assets", "face_nasa.jpg")));
    var faces = FaceService.Find(nasa);
    Check(faces is { Count: 1 } && Math.Abs(faces[0].X + faces[0].W / 2 - 0.44) < 0.03 && Math.Abs(faces[0].Y + faces[0].H / 2 - 0.23) < 0.04, $"tìm khuôn mặt: đúng một mặt, đúng chỗ ({faces?.Count})");
    Check(FaceService.Find(Scene(320, 200)) is { Count: 0 }, "tìm khuôn mặt: ảnh phong cảnh không có mặt nào");
    var nice = Pipeline.Run(nasa, Looks.Auto, new ProcessOptions(), new AdvancedOptions { AutoEnhance = true, FaceFinder = FaceService.Find });
    File.WriteAllBytes(Path.Combine(outDir, "auto_face.jpg"), ImageCodec.Encode(nice));
    // hai mắt vẫn phải tối hơn hẳn da: bộ tự động cũ từng xóa mất mắt
    double Dark(PixelImage im, (float X, float Y) p) { double m = 255; for (int dy = -4; dy <= 4; dy++) for (int dx = -4; dx <= 4; dx++) { int i = (((int)(p.Y * im.Height) + dy) * im.Width + (int)(p.X * im.Width) + dx) * 4; m = Math.Min(m, im.Rgba[i + 1]); } return m; }
    if (faces is { Count: > 0 }) Check(Dark(nice, faces[0].Points[0]) < 80 && Dark(nice, faces[0].Points[1]) < 80, "tự động làm đẹp mặt vẫn giữ nguyên hai mắt");
}

// Mô phỏng đúng luồng của xử lý hàng loạt: đọc JPEG -> xử lý -> ghi JPEG, với mọi phong cách + tính năng nâng cao
var jpegBytes = ImageCodec.Encode(scene, OutputFormat.Jpeg);
var advanced = new AdvancedOptions { Dehaze = 0.4, Sky = SkyMode.Enhance, Style = StyleTransfer.Learn(scene) };
bool batchOk = true;
foreach (var look in Looks.All)
{
    var loaded = ImageCodec.Load(new MemoryStream(jpegBytes));
    var outBytes = ImageCodec.Encode(Pipeline.Run(loaded, look, new ProcessOptions(), advanced), OutputFormat.Jpeg);
    var check = ImageCodec.Load(new MemoryStream(outBytes));
    if (check.Width != scene.Width || check.Height != scene.Height) batchOk = false;
}
Check(batchOk, "luồng hàng loạt (đọc → xử lý → ghi) chạy với cả 10 phong cách");

Console.WriteLine("Giao diện (không màn hình)");
AppBuilder.Configure<Snapo.App.App>()
    .UseSkia()
    .UseHeadless(new AvaloniaHeadlessPlatformOptions { UseHeadlessDrawing = false })
    .WithInterFont()
    .SetupWithoutStarting();

void Shot(Window w, string name)
{
    Pump(200);
    AvaloniaHeadlessPlatform.ForceRenderTimerTick();
    var frame = w.CaptureRenderedFrame();
    Check(frame != null, $"chụp màn hình {name}");
    frame?.Save(Path.Combine(outDir, name + ".png"));
}

Snapo.App.AppData.Directory = Path.Combine(Path.GetTempPath(), "snapo-smoke-data-" + Guid.NewGuid().ToString("N"));
try
{
    var view = new MainView();
    var win = new Window { Width = 1100, Height = 760, Content = view };
    win.Show();
    Pump(300);
    Shot(win, "01-desktop-trong");

    PumpUntil(view.LoadImageAsync(scene, "canh-mau.jpg", jpegBytes), 30000);
    Pump(2500); // chờ ảnh thu nhỏ của các phong cách
    view.SelectLook("cinematic");
    Pump(1500);
    Shot(win, "02-desktop-dien-anh");

    view.SelectLook("landscape");
    view.SetAdvancedOpen(true);
    Pump(1500);
    Shot(win, "03-desktop-nang-cao");

    view.SetColorTabOpen(true);
    view.SetGradeForTest(exposure: 15, temperature: 35, clarity: 40, saturation: 20);
    Pump(1800);
    Shot(win, "07-desktop-mau-sac");
    view.SetGradeForTest(0, 0, 0, 0);

    view.SetAdvancedOpen(false);
    view.SetToolsOpen(true);
    view.SetToolsForTest(cropIndex: 1, frameIndex: 4, watermark: "Đà Lạt 2026", straighten: true, autoEnhance: true);
    Pump(2500);
    Shot(win, "05-desktop-cong-cu");

    view.SetToolsOpen(false);
    view.SetToolsForTest(cropIndex: 0, frameIndex: 0, watermark: "", straighten: false, autoEnhance: false);
    var oval = new byte[64 * 64];
    for (int y = 0; y < 64; y++) for (int x = 0; x < 64; x++) { double dx = (x - 32) / 14.0, dy = (y - 34) / 20.0; oval[y * 64 + x] = (byte)(dx * dx + dy * dy < 1 ? 255 : 0); }
    view.SetBackgroundTabOpen(true);
    view.SetBackgroundForTest(new AlphaMatte(64, 64, oval), 1);
    Pump(2500);
    Shot(win, "09-desktop-doi-nen");
    view.SetBackgroundForTest(new AlphaMatte(64, 64, oval), 0);
    view.SetBackgroundTabOpen(false);
    view.SetEraseOpen(true);
    Check(view.CurrentTab == 1, "mở bảng Xóa người / vật thì tự chuyển sang tab AI Studio");
    view.SetToolsForTest(cropIndex: 0, frameIndex: 0, watermark: "", straighten: false, autoEnhance: false);
    view.SetBrushForTest(false);
    view.SetZoomForTest(3.0, 0.4, 0.45);
    Pump(2500);
    Shot(win, "08-desktop-phong-to");
    view.SetZoomForTest(1.0);
    view.SetBrushForTest(true);
    view.AddStrokeForTest(0.30, 0.40, 0.55, 0.45, 0.02);
    Pump(2500);
    Shot(win, "06-desktop-xoa-vat-nho");

    // Xóa người: chọn một vùng hình bầu dục (giả làm người) rồi xóa, kiểm tra ảnh đổi và có thể hoàn tác.
    view.SetBrushForTest(false);
    var person = new byte[64 * 64];
    for (int y = 0; y < 64; y++) for (int x = 0; x < 64; x++) { double dx = (x - 32) / 9.0, dy = (y - 36) / 18.0; person[y * 64 + x] = (byte)(dx * dx + dy * dy < 1 ? 255 : 0); }
    view.SetEraseForTest();
    view.SetPeopleForTest(person, 64, 64, (0.5, 0.55));
    Pump(1500);
    Shot(win, "10-desktop-chon-nguoi");
    PumpUntil(view.RemoveSelectedForTest(), 60000);
    Pump(2500);
    Check(view.UndoDepthForTest == 1, "xóa người: đã xóa và lưu được bước hoàn tác");
    Shot(win, "11-desktop-da-xoa-nguoi");

    // --- 1.8: Hoàn tác / Làm lại theo thông số ---
    view.ShowTab(0);
    view.SetGradeForTest(0, 0, 0, 0);
    Pump(600);
    int histBefore = view.HistoryCountForTest;
    view.SetGradeForTest(exposure: 30, temperature: 0, clarity: 0, saturation: 0);
    Pump(700);
    Check(view.HistoryCountForTest > histBefore, "chỉnh thông số thì ghi thêm một bước lịch sử");
    Check(Math.Abs(view.ExposureForTest - 30) < 0.01, "phơi sáng đang là 30");
    view.UndoForTest();
    Pump(300);
    Check(Math.Abs(view.ExposureForTest - 30) > 0.5, "Hoàn tác đưa phơi sáng về giá trị trước");
    view.RedoForTest();
    Pump(300);
    Check(Math.Abs(view.ExposureForTest - 30) < 0.01, "Làm lại đưa phơi sáng về 30");
    view.SetGradeForTest(0, 0, 0, 0);
    Pump(1500);

    // --- Dự án .snapo và bản nháp ---
    view.SetGradeForTest(exposure: 20, temperature: 0, clarity: 0, saturation: 0);
    view.AddStrokeForTest(0.2, 0.3, 0.4, 0.35, 0.03);
    Pump(800);
    var projBytes = view.BuildProjectBytesForTest();
    Check(projBytes.Length > 100 && projBytes.Length < 20000, $"dự án: tạo được file nhỏ gọn ({projBytes.Length} byte)");
    view.ResetAllForTest();
    Pump(600);
    Check(Math.Abs(view.ExposureForTest) < 0.01, "đặt lại tất cả đưa phơi sáng về 0");
    view.ApplyProjectBytesForTest(projBytes);
    Pump(600);
    Check(Math.Abs(view.ExposureForTest - 20) < 0.01 && view.StrokeCountForTest == 1, "mở lại dự án khôi phục thông số và nét cọ");
    view.AutoSaveDraftForTest();
    Check(view.DraftExistsForTest, "tự lưu bản nháp theo ảnh gốc");
    view.ResetAllForTest();
    Pump(500);
    view.RestoreDraftForTest();
    Pump(600);
    Check(Math.Abs(view.ExposureForTest - 20) < 0.01, "khôi phục bản nháp đưa thông số về như cũ");
    view.SetGradeForTest(0, 0, 0, 0);
    Pump(800);

    // --- Trước / Sau ---
    view.SetSplitForTest(true, 0.45);
    Pump(600);
    Shot(win, "12-desktop-truoc-sau");
    view.SetSplitForTest(false);

    // --- Tab Xuất ảnh ---
    view.ShowTab(3);
    Pump(500);
    Check(view.SettingsForTest.ExportQuality == 93 && view.SettingsForTest.ExportFormat == "jpg", "cài đặt xuất ảnh mặc định: JPEG 93");
    Shot(win, "13-desktop-xuat-anh");
    view.ShowTab(2);
    Pump(800);
    Shot(win, "14-desktop-hieu-ung");
    view.ShowTab(0);

    // --- Nhiều ảnh ---
    Check(view.DocCountForTest == 1, "đang có 1 ảnh mở");
    PumpUntil(view.LoadImageAsync(Scene(480, 320), "anh-thu-hai.jpg"), 30000);
    Pump(800);
    Check(view.DocCountForTest == 2, "mở thêm ảnh thứ hai thì có 2 ảnh trong dải ảnh");
    PumpUntil(view.SwitchDocForTest(0), 30000);
    Pump(800);
    Shot(win, "15-desktop-nhieu-anh");
    view.CloseDocForTest();
    Pump(800);
    Check(view.DocCountForTest == 1, "đóng một ảnh thì còn 1");

    // --- Các trang ---
    int pageNo = 16;
    foreach (var pg in new[] { AppPage.Home, AppPage.Ai, AppPage.Batch, AppPage.Library, AppPage.Settings })
    {
        view.ShowPageForTest(pg);
        Pump(500);
        Check(view.CurrentPage == pg, $"chuyển sang trang {pg}");
        Shot(win, $"{pageNo++}-desktop-trang-{pg.ToString().ToLowerInvariant()}");
    }
    view.ShowPageForTest(AppPage.Edit);
    Pump(300);
    win.Close();

    var phoneView = new MainView();
    var phone = new Window { Width = 400, Height = 840, Content = phoneView };
    phone.Show();
    PumpUntil(phoneView.LoadImageAsync(scene, "canh-mau.jpg"), 30000);
    Pump(2500);
    phoneView.SelectLook("sunset");
    Pump(1500);
    Shot(phone, "04-dien-thoai");
    phoneView.ShowPageForTest(AppPage.Home);
    Pump(500);
    Shot(phone, "30-dien-thoai-trang-chu");
    phoneView.ShowPageForTest(AppPage.Edit);
    phoneView.ShowTab(3);
    Pump(500);
    Shot(phone, "31-dien-thoai-xuat-anh");
    phone.Close();
}
catch (Exception ex)
{
    Console.WriteLine("  FAIL giao diện ném lỗi: " + ex);
    failures++;
}

// Mô hình tách nền thật: tải về (cần mạng) rồi chạy thử trên ảnh nhân tạo.
{
    MattingService.ModelPath = Path.Combine(Path.GetTempPath(), "snapo-test-models", "silueta.onnx");
    bool downloaded = false;
    try
    {
        var t = MattingService.EnsureModelAsync(null, CancellationToken.None);
        PumpUntil(t, 300000);
        downloaded = t.IsCompletedSuccessfully && MattingService.IsModelReady;
        if (!downloaded) Console.WriteLine("  CẢNH BÁO không tải được mô hình (bỏ qua kiểm tra mô hình thật): " + t.Exception?.GetBaseException().Message);
    }
    catch (Exception ex) { Console.WriteLine("  CẢNH BÁO không tải được mô hình: " + ex.Message); }
    if (downloaded)
    {
        try
        {
            var person = new PixelImage(320, 320);
            for (int y = 0; y < 320; y++) for (int x = 0; x < 320; x++)
            {
                double dx = (x - 160) / 70.0, dy = (y - 170) / 130.0; bool inside = dx * dx + dy * dy < 1; int i = (y * 320 + x) * 4;
                person.Rgba[i] = (byte)(inside ? 220 : 40); person.Rgba[i + 1] = (byte)(inside ? 170 : 90); person.Rgba[i + 2] = (byte)(inside ? 140 : 40); person.Rgba[i + 3] = 255;
            }
            var m = MattingService.Segment(person);
            Check(m.Width == 320 && m.Alpha[160 * 320 + 160] > 200 && m.Alpha[5 * 320 + 5] < 60, "mô hình tách nền thật: giữa là chủ thể, góc là nền");
            var composite = Background.Apply(person, new BackgroundOptions { Matte = m, Mode = BackgroundMode.Color, Color = new Rgb(255, 255, 255) });
            Check(composite.Rgba[(5 * 320 + 5) * 4] > 240, "mô hình tách nền thật: ghép nền trắng");
        }
        catch (Exception ex)
        {
            Console.WriteLine("  FAIL chạy mô hình lỗi: " + ex);
            failures++;
        }
    }
}

// Cứu ảnh mờ, ảnh tối: bấm nút thật, chạy mô hình thật đóng gói trong app.
{
    Console.WriteLine("Cứu ảnh mờ, ảnh tối");
    var sharpScene = new PixelImage(360, 260);
    for (int y = 0; y < 260; y++) for (int x = 0; x < 360; x++)
    {
        int i = (y * 360 + x) * 4; byte v = (byte)(((x + y / 4) / 29 + y / 31) % 2 == 0 ? 8 : 60);
        sharpScene.Rgba[i] = v; sharpScene.Rgba[i + 1] = v; sharpScene.Rgba[i + 2] = v; sharpScene.Rgba[i + 3] = 255;
    }
    var blurred = new PixelImage(360, 260, BoxBlur.Apply(sharpScene.Rgba, 360, 260, 2, 3));
    double Steep(PixelImage p) { double s = 0; for (int y = 20; y < 240; y++) for (int x = 20; x < 340; x++) { double g = Math.Abs(p.Rgba[(y * 360 + x + 1) * 4] - p.Rgba[(y * 360 + x) * 4]); s += g * g; } return s; }
    var view = new MainView();
    var win = new Window { Width = 1100, Height = 900, Content = view };
    win.Show();
    PumpUntil(view.LoadImageAsync(blurred, "mo-toi.jpg"), 20000);
    view.SetRestoreOpen(); Pump(300);
    int undoBefore = view.UndoDepthForTest;
    PumpUntil(view.RescueForTest(), 60000); Pump(1500);
    var fixedImg = view.FullForTest!;
    Check(fixedImg.Width == 360 && Steep(fixedImg) > Steep(blurred) * 1.5, $"làm nét AI: cạnh dốc hơn hẳn ({Steep(fixedImg) / Steep(blurred):0.0} lần)");
    Check(view.LowLightForTest > 30, $"tự đo và làm sáng ảnh tối (mức {view.LowLightForTest:0}%)");
    Check(view.UndoDepthForTest == undoBefore + 1, "làm nét AI: hoàn tác được");
    Shot(win, "restore");
    PumpUntil(view.SharpenAiForTest(), 60000);
    Check(ReferenceEquals(view.FullForTest, fixedImg), "bấm làm nét lần nữa: không chồng lên bản đã nét");
    view.SetAiSharpForTest(0); Pump(800);
    Check(view.FullForTest!.Rgba.AsSpan().SequenceEqual(blurred.Rgba), "kéo mức làm nét về 0%: trả lại đúng ảnh cũ");
    view.SetAiSharpForTest(90);
    Check(view.EnlargeNoteForTest(4).Contains("1440×1040"), "phóng to khi lưu: báo đúng kích thước (" + view.EnlargeNoteForTest(4) + ")");
    var big = MainView.BatchAiForTest(blurred, true, false, false, 2);
    Check(big.Width == 720 && big.Height == 520, "hàng loạt: làm nét rồi phóng to 2 lần");

    // làm gọn tóc: vẽ thêm vài sợi tóc bay vào ảnh chân dung thật rồi bấm nút, mô hình đóng gói sẵn phải tìm và xóa được
    {
        var neat = ImageCodec.Load(File.OpenRead(Path.Combine(AppContext.BaseDirectory, "assets", "face_nasa.jpg")));
        var messy = neat.Clone();
        var drawn = new List<int>();
        for (int k = 0; k < 4; k++) for (int q = 0; q < 220; q++)
        {
            double t = q / 220.0; int x = (int)(166 - k * 5 - 40 * t), y = (int)(62 + k * 9 - 22 * t * t);
            int i = (y * messy.Width + x) * 4; messy.Rgba[i] = 70; messy.Rgba[i + 1] = 55; messy.Rgba[i + 2] = 40;
            if (t > 0.6) drawn.Add(i);
        }
        double Off(PixelImage p) => drawn.Average(i => Math.Abs(p.Rgba[i] - neat.Rgba[i]));
        PumpUntil(view.LoadImageAsync(messy, "toc-roi.jpg"), 20000);
        PumpUntil(view.TidyHairForTest(), 60000); Pump(400);
        var tidy = view.FullForTest!;
        Check(view.RestoreStatusForTest.StartsWith("Đã làm gọn tóc cho 1") && Off(tidy) < Off(messy) * 0.2, $"làm gọn tóc bằng mô hình thật: sợi bay biến mất (lệch {Off(messy):0} còn {Off(tidy):0})");
        bool same = true;
        for (int y = 95; y < 170; y++) for (int x = 200; x < 250; x++) same &= tidy.Rgba[(y * neat.Width + x) * 4] == neat.Rgba[(y * neat.Width + x) * 4];
        Check(same, "làm gọn tóc: giữa mặt giữ nguyên từng điểm");
        Shot(win, "hair");
        PumpUntil(view.LoadImageAsync(Scene(400, 300), "khong-nguoi.jpg"), 20000);
        PumpUntil(view.TidyHairForTest(), 60000); Pump(200);
        Check(view.RestoreStatusForTest.StartsWith("Không có gì"), "làm gọn tóc: ảnh không có người thì để nguyên và nói rõ");
    }

    // hai mô hình tải thêm: khuôn mặt và rung tay, chạy đúng đường người dùng bấm (gồm cả tải về và kiểm SHA-256)
    RestoreService.UseDirectory(Path.Combine(Path.GetTempPath(), "snapo-test-models"));
    var reachable = false;
    try { var dl = Task.WhenAll(RestoreService.Manager.EnsureAsync(Snapo.Services.ModelCatalog.FaceRestore), RestoreService.Manager.EnsureAsync(Snapo.Services.ModelCatalog.MotionDeblur)); PumpUntil(dl, 420000); reachable = dl.IsCompletedSuccessfully; }
    catch (Exception ex) { Console.WriteLine("  CẢNH BÁO không tải được mô hình cứu ảnh (bỏ qua): " + ex.GetBaseException().Message); }
    if (reachable)
    {
        var portrait = ImageCodec.Load(File.OpenRead(Path.Combine(AppContext.BaseDirectory, "assets", "face_nasa.jpg"))).Downscale(300);
        portrait = new PixelImage(portrait.Width, portrait.Height, BoxBlur.Apply(portrait.Rgba, portrait.Width, portrait.Height, 1, 3));
        PumpUntil(view.LoadImageAsync(portrait, "mat-mo.jpg"), 20000);
        PumpUntil(view.RestoreFacesForTest(), 120000); Pump(300);
        Check(view.RestoreStatusForTest.StartsWith("Đã phục hồi 1") && !ReferenceEquals(view.FullForTest, portrait), "phục hồi khuôn mặt bằng mô hình thật: " + view.RestoreStatusForTest);
        var afterFace = view.FullForTest;
        PumpUntil(view.RemoveMotionForTest(), 120000); Pump(300);
        Check(view.RestoreStatusForTest.StartsWith("Đã khử") && !ReferenceEquals(view.FullForTest, afterFace) && view.FullForTest!.Width == portrait.Width, "khử nhòe rung tay bằng mô hình thật, chạy tiếp trên ảnh đã phục hồi mặt");
        Shot(win, "restore-face");
        view.ShowPageForTest(AppPage.Batch); Pump(200); Shot(win, "batch-ai");
    }
    win.Close();
}

// Mô hình nhận diện người thật (u2net_human_seg): chỉ kiểm tra chạy được và trả mặt nạ đúng cỡ.
{
    PersonService.ModelPath = Path.Combine(Path.GetTempPath(), "snapo-test-models", "u2net_human_seg.onnx");
    bool downloaded = false;
    try
    {
        var t = PersonService.EnsureModelAsync(null, CancellationToken.None);
        PumpUntil(t, 420000);
        downloaded = t.IsCompletedSuccessfully && PersonService.IsModelReady;
        if (!downloaded) Console.WriteLine("  CẢNH BÁO không tải được mô hình nhận diện người (bỏ qua): " + t.Exception?.GetBaseException().Message);
    }
    catch (Exception ex) { Console.WriteLine("  CẢNH BÁO không tải được mô hình nhận diện người: " + ex.Message); }
    if (downloaded)
    {
        try
        {
            var img = new PixelImage(400, 300);
            for (int i = 0; i < img.Rgba.Length; i += 4) { img.Rgba[i] = 90; img.Rgba[i + 1] = 140; img.Rgba[i + 2] = 80; img.Rgba[i + 3] = 255; }
            var pm = PersonService.FindPeople(img);
            Check(pm.Length == 400 * 300, "mô hình nhận diện người thật: chạy được, mặt nạ đúng cỡ ảnh");
        }
        catch (Exception ex)
        {
            Console.WriteLine("  FAIL chạy mô hình nhận diện người lỗi: " + ex);
            failures++;
        }
    }
}

Console.WriteLine(failures == 0 ? "\nTất cả đạt" : $"\n{failures} lỗi");
return failures == 0 ? 0 : 1;
