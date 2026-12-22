using System.IO.Compression;

namespace Snapo.Core;

/// <summary>Nén / giải nén không mất dữ liệu, có kiểm tra đúng độ dài mong đợi khi giải nén.</summary>
public static class Packed
{
    public static byte[] Compress(ReadOnlySpan<byte> data)
    {
        using var ms = new MemoryStream();
        using (var z = new ZLibStream(ms, CompressionLevel.Fastest, leaveOpen: true)) z.Write(data);
        return ms.ToArray();
    }

    /// <exception cref="InvalidDataException">Dữ liệu hỏng hoặc không đúng độ dài.</exception>
    public static byte[] Decompress(byte[] packed, int length)
    {
        using var z = new ZLibStream(new MemoryStream(packed), CompressionMode.Decompress);
        var data = new byte[length];
        if (z.ReadAtLeast(data, length, throwOnEndOfStream: false) != length || z.ReadByte() != -1)
            throw new InvalidDataException("Dữ liệu nén không đúng độ dài.");
        return data;
    }
}

/// <summary>
/// Phần khác nhau giữa ảnh gốc và ảnh sau khi xóa người / vật. Chỉ chứa các điểm ảnh đã đổi (không chứa phần còn lại của ảnh),
/// dán lại lên đúng ảnh gốc thì ra kết quả giống hệt từng điểm ảnh, không cần chạy lại thuật toán điền nền.
/// </summary>
public sealed class ImagePatch
{
    const int Channels = 4;

    /// <summary>Kích thước ảnh gốc mà miếng vá thuộc về.</summary>
    public int BaseWidth { get; set; }
    public int BaseHeight { get; set; }
    /// <summary>Khung chữ nhật chứa mọi điểm đã đổi.</summary>
    public int X { get; set; }
    public int Y { get; set; }
    public int Width { get; set; }
    public int Height { get; set; }
    /// <summary>
    /// Nén của: Width*Height byte đánh dấu (1 = điểm đã đổi), rồi bốn mặt phẳng R, G, B, A,
    /// mỗi mặt phẳng Width*Height byte là sai lệch so với giá trị dự đoán từ hàng xóm (điểm không đổi ghi 0).
    /// </summary>
    public byte[] Data { get; set; } = Array.Empty<byte>();

    /// <summary>Tạo miếng vá; trả về null nếu hai ảnh giống hệt nhau.</summary>
    public static ImagePatch? Create(PixelImage original, PixelImage edited)
    {
        int w = original.Width, h = original.Height;
        if (edited.Width != w || edited.Height != h) throw new ArgumentException("Hai ảnh khác kích thước", nameof(edited));
        byte[] a = original.Rgba, b = edited.Rgba;

        int x0 = w, y0 = h, x1 = -1, y1 = -1;
        for (int y = 0; y < h; y++)
        {
            var ra = a.AsSpan(y * w * Channels, w * Channels);
            var rb = b.AsSpan(y * w * Channels, w * Channels);
            int first = ra.CommonPrefixLength(rb);
            if (first == ra.Length) continue;
            int last = ra.Length - 1;
            while (ra[last] == rb[last]) last--;
            x0 = Math.Min(x0, first / Channels); x1 = Math.Max(x1, last / Channels);
            y0 = Math.Min(y0, y); y1 = y;
        }
        if (x1 < 0) return null;

        int pw = x1 - x0 + 1, ph = y1 - y0 + 1, n = pw * ph;
        var raw = new byte[checked(n * (1 + Channels))];
        Parallel.For(0, ph, y =>
        {
            for (int x = 0; x < pw; x++)
            {
                int i = ((y0 + y) * w + x0 + x) * Channels;
                if (!a.AsSpan(i, Channels).SequenceEqual(b.AsSpan(i, Channels))) raw[y * pw + x] = 1;
            }
        });
        Parallel.For(0, Channels, c =>
        {
            for (int y = 0; y < ph; y++)
                for (int x = 0; x < pw; x++)
                {
                    int p = y * pw + x;
                    if (raw[p] == 0) continue;
                    int i = ((y0 + y) * w + x0 + x) * Channels + c;
                    raw[n * (1 + c) + p] = (byte)(b[i] - Predict(b, raw, i, p, x, y, pw, w));
                }
        });
        return new ImagePatch { BaseWidth = w, BaseHeight = h, X = x0, Y = y0, Width = pw, Height = ph, Data = Packed.Compress(raw) };
    }

    public bool Fits(PixelImage original) => original.Width == BaseWidth && original.Height == BaseHeight;

    /// <summary>Dán lên ảnh gốc, trả về ảnh mới (ảnh gốc không bị sửa).</summary>
    /// <exception cref="InvalidDataException">Ảnh gốc khác kích thước hoặc miếng vá bị hỏng.</exception>
    public PixelImage ApplyTo(PixelImage original)
    {
        if (!Fits(original)) throw new InvalidDataException("Ảnh gốc khác kích thước với lúc lưu.");
        if (X < 0 || Y < 0 || Width <= 0 || Height <= 0 || X > BaseWidth - Width || Y > BaseHeight - Height)
            throw new InvalidDataException("Kết quả xóa người trong dự án bị hỏng.");
        int n = Width * Height, w = BaseWidth;
        var raw = Packed.Decompress(Data, checked(n * (1 + Channels)));
        var dst = original.Clone();
        var d = dst.Rgba;
        Parallel.For(0, Channels, c =>
        {
            for (int y = 0; y < Height; y++)
                for (int x = 0; x < Width; x++)
                {
                    int p = y * Width + x;
                    if (raw[p] == 0) continue;
                    int i = ((Y + y) * w + X + x) * Channels + c;
                    d[i] = (byte)(raw[n * (1 + c) + p] + Predict(d, raw, i, p, x, y, Width, w));
                }
        });
        return dst;
    }

    /// <summary>
    /// Đoán giá trị từ điểm bên trái và bên trên để nén tốt hơn. Chỉ dùng các điểm đã đổi (đã giải nén xong trước điểm này),
    /// nên kết quả không phụ thuộc vào ảnh gốc.
    /// </summary>
    static int Predict(byte[] img, byte[] changed, int i, int p, int x, int y, int pw, int w)
    {
        bool left = x > 0 && changed[p - 1] != 0, up = y > 0 && changed[p - pw] != 0;
        if (!left && !up) return 0;
        int l = left ? img[i - Channels] : 0, u = up ? img[i - w * Channels] : 0;
        if (!up) return l;
        if (!left) return u;
        if (changed[p - pw - 1] == 0) return (l + u) / 2;
        int corner = img[i - (w + 1) * Channels];
        return Math.Clamp(l + u - corner, Math.Min(l, u), Math.Max(l, u));
    }
}
