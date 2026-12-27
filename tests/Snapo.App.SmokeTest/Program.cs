using Avalonia;
using Avalonia.Controls;
using Avalonia.Headless;
using Avalonia.Input;
using Avalonia.Input.Raw;
using Avalonia.Platform.Storage;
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

    // --- Kéo thả: gửi đúng sự kiện kéo thả của cửa sổ, với file thật trên đĩa ---
    {
        string dir = Path.Combine(Path.GetTempPath(), "snapo-drop-" + Guid.NewGuid().ToString("N"));
        string sub = Path.Combine(dir, "thu muc anh");
        Directory.CreateDirectory(sub);
        string File1(string path, byte[] data) { File.WriteAllBytes(path, data); return path; }
        string a = File1(Path.Combine(dir, "ảnh một.jpg"), ImageCodec.Encode(Scene(500, 300), OutputFormat.Jpeg)), b = File1(Path.Combine(dir, "hai.PNG"), ImageCodec.Encode(Scene(300, 200), OutputFormat.Png));
        string bad = File1(Path.Combine(dir, "hong.jpg"), new byte[] { 1, 2, 3 }), txt = File1(Path.Combine(dir, "ghi chu.txt"), new byte[] { 65 });
        for (int i = 0; i < 3; i++) File1(Path.Combine(sub, $"s{i}.jpg"), jpegBytes);
        File1(Path.Combine(sub, "khac.txt"), new byte[] { 65 });
        string proj = File1(Path.Combine(dir, "du an.snapo"), Array.Empty<byte>());

        DataObject Data(params string[] paths)
        {
            var items = new List<IStorageItem>();
            foreach (var p in paths)
            {
                Task<IStorageItem?> t = Directory.Exists(p) ? Folder(p) : OneFile(p);
                PumpUntil(t, 5000);
                items.Add(t.Result ?? throw new IOException("không tạo được mục kéo thả: " + p));
            }
            var d = new DataObject();
            d.Set(DataFormats.Files, items);
            return d;
            async Task<IStorageItem?> Folder(string p) => await win.StorageProvider.TryGetFolderFromPathAsync(p);
            async Task<IStorageItem?> OneFile(string p) => await win.StorageProvider.TryGetFileFromPathAsync(p);
        }
        var at = new Point(500, 400);
        void Send(RawDragEventType type, IDataObject d) { win.DragDrop(at, type, d, DragDropEffects.Copy | DragDropEffects.Move); Pump(100); }
        void Drop(params string[] paths)
        {
            var d = Data(paths);
            Send(RawDragEventType.DragEnter, d); Send(RawDragEventType.DragOver, d); Send(RawDragEventType.Drop, d);
            var end = DateTime.UtcNow.AddSeconds(40);
            while (view.DropBusyForTest && DateTime.UtcNow < end) Pump(50);
            Pump(300);
        }

        var one = Data(a);
        Send(RawDragEventType.DragEnter, one); Send(RawDragEventType.DragOver, one);
        Check(view.DropOverlayVisibleForTest, "kéo ảnh vào cửa sổ thì hiện khung thả ảnh");
        Shot(win, "22-desktop-keo-tha");
        Send(RawDragEventType.DragLeave, one);
        Check(!view.DropOverlayVisibleForTest, "kéo ảnh ra ngoài thì khung biến mất");
        var text = new DataObject(); text.Set(DataFormats.Text, "chữ");
        Send(RawDragEventType.DragEnter, text); Send(RawDragEventType.DragOver, text);
        Check(!view.DropOverlayVisibleForTest, "kéo chữ vào thì app không nhận");
        Send(RawDragEventType.DragLeave, text);

        int docs = view.DocCountForTest;
        Drop(a);
        Check(view.DocCountForTest == docs + 1 && view.StatusForTest.Contains("ảnh một.jpg") && !view.DropOverlayVisibleForTest, $"thả một ảnh thì ảnh được mở ({view.StatusForTest})");
        view.SetGradeForTest(exposure: 25, temperature: 0, clarity: 0, saturation: 0);
        Pump(700);
        File1(proj, view.BuildProjectBytesForTest());
        view.SetGradeForTest(0, 0, 0, 0);
        Pump(700);

        docs = view.DocCountForTest;
        Drop(a, bad, b, txt);
        Check(view.DocCountForTest == docs + 2 && view.StatusForTest.Contains("Đã mở 2 ảnh. 1 ảnh không đọc được"), "thả nhiều ảnh: mở ảnh tốt, báo ảnh hỏng, bỏ qua file khác");
        docs = view.DocCountForTest;
        Drop(txt);
        Check(view.DocCountForTest == docs && view.StatusForTest.Contains("Không có ảnh nào"), "thả file không phải ảnh thì báo rõ");
        view.ShowPageForTest(AppPage.Home);
        Drop(sub);
        Check(view.DocCountForTest == docs + 1 && view.BatchCountForTest == 3 && view.CurrentPage == AppPage.Edit, "thả thư mục: mở ảnh đầu, để sẵn 3 ảnh cho hàng loạt");
        view.ShowPageForTest(AppPage.Batch);
        docs = view.DocCountForTest;
        Drop(a, b, sub);
        Check(view.DocCountForTest == docs && view.BatchCountForTest == 5 && view.CurrentPage == AppPage.Batch, "thả ở trang Hàng loạt thì vào danh sách xử lý");
        Drop(proj);
        Pump(600);
        Check(view.CurrentPage == AppPage.Edit && Math.Abs(view.ExposureForTest - 25) < 0.01, "thả dự án .snapo thì mở lại đúng thông số");
        Directory.Delete(dir, true);
    }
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
