using System.Security.Cryptography;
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
