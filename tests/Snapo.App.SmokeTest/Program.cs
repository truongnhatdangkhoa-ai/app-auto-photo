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

try
{
    var view = new MainView();
    var win = new Window { Width = 1100, Height = 760, Content = view };
    win.Show();
    Pump(300);
    Shot(win, "01-desktop-trong");

    PumpUntil(view.LoadImageAsync(scene, "canh-mau.jpg"), 30000);
    Pump(2500); // chờ ảnh thu nhỏ của các phong cách
    view.SelectLook("cinematic");
    Pump(1500);
    Shot(win, "02-desktop-dien-anh");

    view.SelectLook("landscape");
    view.SetAdvancedOpen(true);
    Pump(1500);
    Shot(win, "03-desktop-nang-cao");
    win.Close();

    var phoneView = new MainView();
    var phone = new Window { Width = 400, Height = 840, Content = phoneView };
    phone.Show();
    PumpUntil(phoneView.LoadImageAsync(scene, "canh-mau.jpg"), 30000);
    Pump(2500);
    phoneView.SelectLook("sunset");
    Pump(1500);
    Shot(phone, "04-dien-thoai");
    phone.Close();
}
catch (Exception ex)
{
    Console.WriteLine("  FAIL giao diện ném lỗi: " + ex);
    failures++;
}

Console.WriteLine(failures == 0 ? "\nTất cả đạt" : $"\n{failures} lỗi");
return failures == 0 ? 0 : 1;
