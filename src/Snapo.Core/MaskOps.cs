namespace Snapo.Core;

/// <summary>Phép toán trên mặt nạ 8-bit (w*h, giá trị &gt; 127 là vùng được chọn).</summary>
public static class MaskOps
{
    /// <summary>Đổi kích thước mặt nạ theo kiểu điểm gần nhất (dùng khi chuyển từ ảnh xem trước sang ảnh gốc).</summary>
    public static byte[] Resize(byte[] mask, int w, int h, int newW, int newH)
    {
        if (mask.Length != w * h) throw new ArgumentException("Mặt nạ không khớp kích thước");
        if (w == newW && h == newH) return (byte[])mask.Clone();
        var dst = new byte[newW * newH];
        Parallel.For(0, newH, y =>
        {
            int sy = Math.Min(h - 1, (int)((y + 0.5) * h / newH));
            for (int x = 0; x < newW; x++)
                dst[y * newW + x] = mask[sy * w + Math.Min(w - 1, (int)((x + 0.5) * w / newW))];
        });
        return dst;
    }

    /// <summary>Nở mặt nạ ra r điểm ảnh (hình vuông, tách hai chiều).</summary>
    public static byte[] Dilate(byte[] mask, int w, int h, int r)
    {
        if (r <= 0) return (byte[])mask.Clone();
        var tmp = new byte[mask.Length];
        var dst = new byte[mask.Length];
        Parallel.For(0, h, y =>
        {
            for (int x = 0; x < w; x++)
            {
                byte v = 0;
                for (int k = Math.Max(0, x - r); k <= Math.Min(w - 1, x + r); k++) if (mask[y * w + k] > 127) { v = 255; break; }
                tmp[y * w + x] = v;
            }
        });
        Parallel.For(0, h, y =>
        {
            for (int x = 0; x < w; x++)
            {
                byte v = 0;
                for (int k = Math.Max(0, y - r); k <= Math.Min(h - 1, y + r); k++) if (tmp[k * w + x] > 127) { v = 255; break; }
                dst[y * w + x] = v;
            }
        });
        return dst;
    }

    public static bool IsEmpty(byte[]? mask)
    {
        if (mask == null) return true;
        foreach (var b in mask) if (b > 127) return false;
        return true;
    }
}
