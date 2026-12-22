using System.Security.Cryptography;
using Snapo.Core;
using Snapo.Services;

int failures = 0;
void Check(bool ok, string name, string? detail = null)
{
    Console.WriteLine((ok ? "  OK   " : "  FAIL ") + name + (detail != null && !ok ? "  [" + detail + "]" : ""));
    if (!ok) failures++;
}

Console.WriteLine("ModelManager");
var dir = Path.Combine(Path.GetTempPath(), "snapo-svc-" + Guid.NewGuid().ToString("N"));
try
{
    var data = new byte[300_000];
    new Random(5).NextBytes(data);
    var info = new ModelInfo("test", "Mô hình thử", "kiểm thử", "1", "mem://ok", data.Length,
        Convert.ToHexString(SHA256.HashData(data)).ToLowerInvariant(), "test");
    int opens = 0;
    var mgr = new ModelManager(dir, (url, ct) => { opens++; return Task.FromResult<Stream>(new MemoryStream(data)); });

    Check(mgr.GetState(info) == ModelState.NotInstalled, "chưa cài: trạng thái NotInstalled");
    double last = 0;
    await mgr.EnsureAsync(info, new Progress<double>(p => last = p));
    await Task.Delay(50);
    Check(mgr.GetState(info) == ModelState.Installed && opens == 1, "tải xong: trạng thái Installed");
    Check(last > 0.99, "báo tiến độ tới 100%");
    Check(await mgr.VerifyAsync(info), "kiểm tra SHA-256 toàn bộ file đạt");
    await mgr.EnsureAsync(info);
    Check(opens == 1, "đã cài thì không tải lại");
    Check(mgr.InstalledBytes() >= data.Length, "báo dung lượng đang chiếm");

    // file bị hỏng
    File.WriteAllBytes(mgr.PathOf(info), data[..1000]);
    Check(mgr.GetState(info) == ModelState.Corrupt, "file sai dung lượng: Corrupt");
    await mgr.EnsureAsync(info);
    Check(mgr.GetState(info) == ModelState.Installed && opens == 2, "file hỏng được tải lại");

    // cùng dung lượng nhưng khác nội dung: VerifyAsync phải bắt được
    var tampered = (byte[])data.Clone(); tampered[100] ^= 0xFF;
    File.WriteAllBytes(mgr.PathOf(info), tampered);
    Check(!await mgr.VerifyAsync(info), "nội dung bị sửa: kiểm tra SHA-256 phát hiện");

    // mô hình từ app bản cũ (có file, chưa có bản ghi xác minh): nhận ngay, không tải lại
    File.WriteAllBytes(mgr.PathOf(info), data);
    File.Delete(Path.Combine(dir, "test.json"));
    Check(mgr.GetState(info) == ModelState.Installed && File.Exists(Path.Combine(dir, "test.json")) && opens == 2, "mô hình có sẵn từ bản cũ được nhận, không tải lại");

    // xóa
    long freed = mgr.Delete(info);
    Check(freed > 0 && mgr.GetState(info) == ModelState.NotInstalled, "xóa mô hình giải phóng dung lượng");

    // tải sai nội dung -> lỗi, không để lại file
    var bad = (byte[])data.Clone(); bad[5] ^= 1;
    var mgrBad = new ModelManager(dir, (u, c) => Task.FromResult<Stream>(new MemoryStream(bad)));
    bool threw = false;
    try { await mgrBad.EnsureAsync(info); } catch (IOException) { threw = true; }
    Check(threw && mgrBad.GetState(info) == ModelState.NotInstalled && !File.Exists(mgrBad.PathOf(info) + ".part"), "tải sai SHA-256: báo lỗi và dọn file tạm");

    // tải thiếu
    var mgrShort = new ModelManager(dir, (u, c) => Task.FromResult<Stream>(new MemoryStream(data[..1234])));
    threw = false;
    try { await mgrShort.EnsureAsync(info); } catch (IOException) { threw = true; }
    Check(threw && mgrShort.GetState(info) == ModelState.NotInstalled, "tải thiếu byte: báo lỗi");

    // mất mạng
    var mgrNet = new ModelManager(dir, (u, c) => throw new HttpRequestException("không có mạng"));
    threw = false;
    try { await mgrNet.EnsureAsync(info); } catch (HttpRequestException) { threw = true; }
    Check(threw && mgrNet.GetState(info) == ModelState.NotInstalled, "mất mạng: báo lỗi, không để lại file");

    // hủy giữa chừng
    using var cts = new CancellationTokenSource();
    var mgrCancel = new ModelManager(dir, (u, c) => Task.FromResult<Stream>(new SlowStream(data, cts)));
    bool cancelled = false;
    try { await mgrCancel.EnsureAsync(info, null, cts.Token); } catch (OperationCanceledException) { cancelled = true; }
    Check(cancelled && mgrCancel.GetState(info) == ModelState.NotInstalled && !File.Exists(mgrCancel.PathOf(info) + ".part"), "hủy khi đang tải: dọn file tạm");

    Check(ModelCatalog.All.Count == 2 && ModelCatalog.All.All(m => m.Sha256.Length == 64 && m.Bytes > 1_000_000 && m.Url.StartsWith("https://")), "danh mục mô hình có đủ dung lượng, SHA-256, link https");
}
finally
{
    try { Directory.Delete(dir, true); } catch { /* bỏ qua */ }
}


Console.WriteLine("Cài đặt và ảnh gần đây");
var sdir = Path.Combine(Path.GetTempPath(), "snapo-set-" + Guid.NewGuid().ToString("N"));
try
{
    var store = new SettingsStore(Path.Combine(sdir, "settings.json"));
    var def = store.Load();
    Check(def.ExportQuality == 93 && def.ExportFormat == "jpg" && def.KeepMetadata, "cài đặt: chưa có file thì dùng mặc định");
    store.Save(new AppSettings { ExportFormat = "png", ExportQuality = 500, ExportMaxSide = 100, KeepMetadata = false, LastSaveFolder = "D:/Anh" });
    var back = store.Load();
    Check(back.ExportFormat == "png" && back.ExportQuality == 100 && back.ExportMaxSide == 256 && !back.KeepMetadata && back.LastSaveFolder == "D:/Anh", "cài đặt: lưu rồi đọc lại, giá trị vượt mức được kéo về giới hạn");
    File.WriteAllText(Path.Combine(sdir, "settings.json"), "{ không phải json");
    Check(store.Load().ExportQuality == 93, "cài đặt: file hỏng thì dùng mặc định, không ném lỗi");

    var rec = new RecentFiles(sdir, max: 3);
    var thumb = new byte[] { 1, 2, 3, 4 };
    rec.Add("file:///a.jpg", "a", thumb); rec.Add("file:///b.jpg", "b", null); rec.Add("file:///c.jpg", "c", thumb);
    rec.Add("file:///a.jpg", "a", thumb);
    Check(rec.Items.Count == 3 && rec.Items[0].Uri == "file:///a.jpg" && rec.Items[1].Uri == "file:///c.jpg", "ảnh gần đây: mở lại ảnh cũ thì đưa lên đầu, không trùng");
    rec.Add("file:///d.jpg", "d", null);
    Check(rec.Items.Count == 3 && rec.Items.All(i => i.Uri != "file:///b.jpg"), "ảnh gần đây: vượt giới hạn thì bỏ ảnh cũ nhất");
    string? thumbPath = rec.Items.First(i => i.Uri == "file:///a.jpg").ThumbPath;
    Check(thumbPath != null && File.Exists(thumbPath), "ảnh gần đây: ghi ảnh thu nhỏ");
    var reload = new RecentFiles(sdir, max: 3);
    Check(reload.Items.Count == 3 && reload.Items[0].Uri == "file:///d.jpg", "ảnh gần đây: tắt mở lại vẫn còn");
    rec.Remove("file:///a.jpg");
    Check(rec.Items.All(i => i.Uri != "file:///a.jpg") && !File.Exists(thumbPath!), "ảnh gần đây: xóa một mục kèm ảnh thu nhỏ");
    rec.Clear();
    Check(rec.Items.Count == 0 && new RecentFiles(sdir).Items.Count == 0, "ảnh gần đây: xóa hết");
}
finally { try { Directory.Delete(sdir, true); } catch { } }


Console.WriteLine("Dự án .snapo và bản nháp");
{
    var pdir = Path.Combine(Path.GetTempPath(), "snapo-proj-" + Guid.NewGuid().ToString("N"));
    try
    {
        var srcBytes = new byte[5000]; new Random(3).NextBytes(srcBytes);
        var thumbBytes = new byte[] { 9, 8, 7, 6, 5 };
        var pd = new ProjectData
        {
            AppVersion = "1.9.0", SourceName = "anh.jpg", SourceUri = "file:///x/anh.jpg", SourceBytes = srcBytes.Length,
            SourceSha256 = ProjectStore.Sha256Of(srcBytes),
            Values = { ["ExposureSlider"] = "12.5", ["look"] = "3", ["WatermarkText"] = "Đà Lạt 2026" },
            Strokes = { new StrokeData { Radius = 0.02, Points = new[] { 0.1, 0.2, 0.3, 0.4 } } },
        };
        var path = Path.Combine(pdir, "a", "du-an" + ProjectStore.Extension);
        ProjectStore.Save(path, pd);
        var back = ProjectStore.Load(path);
        Check(back.SourceSha256 == pd.SourceSha256 && back.Values["ExposureSlider"] == "12.5" && back.Values["WatermarkText"] == "Đà Lạt 2026", "dự án: ghi rồi đọc lại đủ thông số (có tiếng Việt)");
        Check(back.Strokes.Count == 1 && back.Strokes[0].Points.Length == 4 && Math.Abs(back.Strokes[0].Radius - 0.02) < 1e-12, "dự án: nét cọ được giữ nguyên");
        Check(!File.Exists(path + ".tmp"), "dự án: không để lại file tạm");
        Check(!File.ReadAllText(path).Contains("Rgba"), "dự án: không chứa dữ liệu ảnh");

        bool bad = false; try { ProjectStore.Deserialize(System.Text.Encoding.UTF8.GetBytes("{ không phải json")); } catch (ProjectFormatException) { bad = true; }
        Check(bad, "dự án: file hỏng báo lỗi rõ ràng");
        bool newer = false; try { ProjectStore.Deserialize(System.Text.Encoding.UTF8.GetBytes("{\"FormatVersion\": 99}")); } catch (ProjectFormatException ex) { newer = ex.Message.Contains("mới hơn"); }
        Check(newer, "dự án: định dạng mới hơn thì yêu cầu cập nhật app");
        var odd = ProjectStore.Deserialize(System.Text.Encoding.UTF8.GetBytes("{\"FormatVersion\":1,\"Strokes\":[{\"Radius\":0.1,\"Points\":[1,2,3]},{\"Radius\":0.1,\"Points\":[]}]}"));
        Check(odd.Strokes.Count == 1 && odd.Strokes[0].Points.Length == 2, "dự án: nét cọ lỗi bị loại, số lẻ được cắt gọn");

        // kết quả xóa người và thay nền
        string Text(ProjectData d) => System.Text.Encoding.UTF8.GetString(ProjectStore.Serialize(d));
        Check(Text(pd).Contains("\"FormatVersion\": 1"), "dự án: không có kết quả xóa người / thay nền thì vẫn ghi định dạng 1 để bản cũ mở được");
        var old = ProjectStore.Deserialize(System.Text.Encoding.UTF8.GetBytes("{\"FormatVersion\":1,\"Values\":{\"look\":\"2\"},\"Strokes\":[]}"));
        Check(old.Values["look"] == "2" && old.Removal == null && old.Background == null, "dự án: file định dạng 1 của bản cũ vẫn mở được");
        var before = new PixelImage(40, 30); var after = before.Clone();
        for (int i = 0; i < 200; i++) after.Rgba[1000 + i] = (byte)(i * 7);
        var alpha = new byte[16 * 16]; for (int i = 0; i < alpha.Length; i++) alpha[i] = (byte)i;
        pd.Removal = ImagePatch.Create(before, after);
        pd.Background = BackgroundData.From(new AlphaMatte(16, 16, alpha), mode: 8, blur: 45, softness: 12.5, imageFile: thumbBytes, imageName: "biển.jpg");
        Check(Text(pd).Contains("\"FormatVersion\": 2"), "dự án: có kết quả xóa người / thay nền thì ghi định dạng 2, bản cũ sẽ báo cần cập nhật");
        ProjectStore.Save(path, pd);
        back = ProjectStore.Load(path);
        Check(back.Removal!.ApplyTo(before).Rgba.AsSpan().SequenceEqual(after.Rgba), "dự án: kết quả xóa người giữ đúng từng điểm ảnh");
        var bg = back.Background!;
        Check(bg.ToMatte().Alpha.AsSpan().SequenceEqual(alpha) && bg.Mode == 8 && bg.Blur == 45 && bg.Softness == 12.5, "dự án: thay nền giữ đúng mặt nạ, kiểu nền và hai thanh chỉnh");
        Check(bg.ImageFile!.AsSpan().SequenceEqual(thumbBytes) && bg.ImageName == "biển.jpg", "dự án: thay nền giữ nguyên file ảnh nền đã chọn");
        bg.MatteWidth = 1_000_000_000;
        bool badMatte = false; try { bg.ToMatte(); } catch (InvalidDataException) { badMatte = true; }
        Check(badMatte, "dự án: mặt nạ nền hỏng thì báo lỗi rõ ràng");

        var drafts = new DraftStore(Path.Combine(pdir, "drafts"));
        Check(!drafts.Exists(pd.SourceSha256), "bản nháp: chưa có thì báo chưa có");
        drafts.Write(pd);
        Check(drafts.Exists(pd.SourceSha256) && drafts.Read(pd.SourceSha256)!.Values["look"] == "3" && drafts.Read(pd.SourceSha256)!.Removal != null, "bản nháp: ghi và đọc lại theo ảnh gốc");
        Check(drafts.Purge(30) == 0 && drafts.Exists(pd.SourceSha256), "bản nháp: bản mới không bị dọn");
        Check(drafts.Purge(30, DateTime.UtcNow.AddDays(60)) == 1 && !drafts.Exists(pd.SourceSha256), "bản nháp: bản quá cũ bị dọn");
        drafts.Write(pd); drafts.Delete(pd.SourceSha256);
        Check(!drafts.Exists(pd.SourceSha256), "bản nháp: xóa sau khi đã lưu dự án");
    }
    finally { try { Directory.Delete(pdir, true); } catch { } }
}

Console.WriteLine(failures == 0 ? "\nTất cả đạt" : $"\n{failures} lỗi");
return failures == 0 ? 0 : 1;

sealed class SlowStream : Stream
{
    readonly byte[] _d; readonly CancellationTokenSource _c; int _p;
    public SlowStream(byte[] d, CancellationTokenSource c) { _d = d; _c = c; }
    public override bool CanRead => true; public override bool CanSeek => false; public override bool CanWrite => false;
    public override long Length => _d.Length; public override long Position { get => _p; set => throw new NotSupportedException(); }
    public override void Flush() { }
    public override int Read(byte[] b, int o, int c) => throw new NotSupportedException();
    public override ValueTask<int> ReadAsync(Memory<byte> b, CancellationToken ct = default)
    {
        ct.ThrowIfCancellationRequested();
        int n = Math.Min(Math.Min(b.Length, 40_000), _d.Length - _p);
        _d.AsMemory(_p, n).CopyTo(b); _p += n;
        if (_p > 100_000) _c.Cancel();
        return ValueTask.FromResult(n);
    }
    public override long Seek(long o, SeekOrigin so) => throw new NotSupportedException();
    public override void SetLength(long v) => throw new NotSupportedException();
    public override void Write(byte[] b, int o, int c) => throw new NotSupportedException();
}
