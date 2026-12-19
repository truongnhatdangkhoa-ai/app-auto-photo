namespace Snapo.Core;

/// <summary>Ảnh RGBA 8-bit (không premultiplied), không phụ thuộc thư viện đồ họa nào.</summary>
public sealed class PixelImage
{
    public int Width { get; }
    public int Height { get; }
    /// <summary>Dữ liệu RGBA, dài Width*Height*4, hàng đầu tiên ở trên cùng.</summary>
    public byte[] Rgba { get; }

    public PixelImage(int width, int height)
    {
        if (width <= 0 || height <= 0) throw new ArgumentOutOfRangeException(nameof(width), "Kích thước ảnh phải > 0");
        Width = width;
        Height = height;
        Rgba = new byte[checked(width * height * 4)];
    }

    public PixelImage(int width, int height, byte[] rgba)
    {
        if (width <= 0 || height <= 0) throw new ArgumentOutOfRangeException(nameof(width), "Kích thước ảnh phải > 0");
        ArgumentNullException.ThrowIfNull(rgba);
        if (rgba.Length != checked(width * height * 4)) throw new ArgumentException("Độ dài dữ liệu không khớp kích thước", nameof(rgba));
        Width = width;
        Height = height;
        Rgba = rgba;
    }

    public PixelImage Clone() => new(Width, Height, (byte[])Rgba.Clone());

    /// <summary>Thu nhỏ bằng trung bình vùng (box) sao cho cạnh dài nhất ≤ maxSide. Ảnh nhỏ hơn thì trả về chính nó.</summary>
    public PixelImage Downscale(int maxSide)
    {
        if (maxSide <= 0) throw new ArgumentOutOfRangeException(nameof(maxSide));
        int longest = Math.Max(Width, Height);
        if (longest <= maxSide) return this;

        double scale = (double)longest / maxSide;
        int dw = Math.Max(1, (int)Math.Round(Width / scale));
        int dh = Math.Max(1, (int)Math.Round(Height / scale));
        var dst = new PixelImage(dw, dh);
        double sx = (double)Width / dw, sy = (double)Height / dh;
        int sw = Width;
        byte[] s = Rgba, d = dst.Rgba;

        Parallel.For(0, dh, y =>
        {
            int y0 = (int)(y * sy);
            int y1 = Math.Min(Height, Math.Max(y0 + 1, (int)((y + 1) * sy)));
            for (int x = 0; x < dw; x++)
            {
                int x0 = (int)(x * sx);
                int x1 = Math.Min(sw, Math.Max(x0 + 1, (int)((x + 1) * sx)));
                long r = 0, g = 0, b = 0, a = 0;
                int n = 0;
                for (int yy = y0; yy < y1; yy++)
                {
                    int i = (yy * sw + x0) * 4;
                    for (int xx = x0; xx < x1; xx++, i += 4)
                    {
                        r += s[i]; g += s[i + 1]; b += s[i + 2]; a += s[i + 3];
                        n++;
                    }
                }
                int o = (y * dw + x) * 4;
                d[o] = (byte)((r + n / 2) / n);
                d[o + 1] = (byte)((g + n / 2) / n);
                d[o + 2] = (byte)((b + n / 2) / n);
                d[o + 3] = (byte)((a + n / 2) / n);
            }
        });
        return dst;
    }

    /// <summary>
    /// Xoay / lật ảnh theo giá trị hướng EXIF (1..8) để ảnh chụp bằng điện thoại hiển thị đúng chiều.
    /// 1 = giữ nguyên. Trả về chính ảnh này nếu không cần đổi.
    /// </summary>
    public PixelImage ApplyExifOrientation(int exif)
    {
        if (exif < 2 || exif > 8) return this;
        bool swap = exif >= 5;
        int dw = swap ? Height : Width, dh = swap ? Width : Height;
        var dst = new PixelImage(dw, dh);
        byte[] s = Rgba, d = dst.Rgba;
        int w = Width, h = Height;
        Parallel.For(0, h, y =>
        {
            for (int x = 0; x < w; x++)
            {
                int dx, dy;
                switch (exif)
                {
                    case 2: dx = w - 1 - x; dy = y; break;               // lật ngang
                    case 3: dx = w - 1 - x; dy = h - 1 - y; break;       // xoay 180
                    case 4: dx = x; dy = h - 1 - y; break;               // lật dọc
                    case 5: dx = y; dy = x; break;                       // chuyển vị
                    case 6: dx = h - 1 - y; dy = x; break;               // xoay 90 thuận
                    case 7: dx = h - 1 - y; dy = w - 1 - x; break;       // chuyển vị ngược
                    default: dx = y; dy = w - 1 - x; break;              // 8: xoay 270 thuận
                }
                int si = (y * w + x) * 4, di = (dy * dw + dx) * 4;
                d[di] = s[si]; d[di + 1] = s[si + 1]; d[di + 2] = s[si + 2]; d[di + 3] = s[si + 3];
            }
        });
        return dst;
    }

    /// <summary>Đổi kích thước (thu nhỏ bằng trung bình vùng, phóng to bằng nội suy), có trọng số alpha để không viền đen.</summary>
    public PixelImage Resized(int newWidth, int newHeight)
    {
        if (newWidth <= 0 || newHeight <= 0) throw new ArgumentOutOfRangeException(nameof(newWidth));
        if (newWidth == Width && newHeight == Height) return this;
        var dst = new PixelImage(newWidth, newHeight);
        double sx = (double)Width / newWidth, sy = (double)Height / newHeight;
        int w = Width, h = Height;
        byte[] s = Rgba, d = dst.Rgba;
        bool box = sx > 1.5 || sy > 1.5;

        Parallel.For(0, newHeight, y =>
        {
            for (int x = 0; x < newWidth; x++)
            {
                double r = 0, g = 0, b = 0, a = 0, wsum = 0;
                if (box)
                {
                    int x0 = (int)(x * sx), x1 = Math.Min(w, Math.Max(x0 + 1, (int)((x + 1) * sx)));
                    int y0 = (int)(y * sy), y1 = Math.Min(h, Math.Max(y0 + 1, (int)((y + 1) * sy)));
                    for (int yy = y0; yy < y1; yy++)
                        for (int xx = x0; xx < x1; xx++)
                        {
                            int i = (yy * w + xx) * 4;
                            double al = s[i + 3];
                            r += s[i] * al; g += s[i + 1] * al; b += s[i + 2] * al; a += al; wsum += 1;
                        }
                }
                else
                {
                    double fx = (x + 0.5) * sx - 0.5, fy = (y + 0.5) * sy - 0.5;
                    int x0 = (int)Math.Floor(fx), y0 = (int)Math.Floor(fy);
                    double tx = fx - x0, ty = fy - y0;
                    for (int j = 0; j < 4; j++)
                    {
                        int xx = Math.Clamp(x0 + (j & 1), 0, w - 1), yy = Math.Clamp(y0 + (j >> 1), 0, h - 1);
                        double wt = ((j & 1) == 0 ? 1 - tx : tx) * ((j >> 1) == 0 ? 1 - ty : ty);
                        int i = (yy * w + xx) * 4;
                        double al = s[i + 3] * wt;
                        r += s[i] * al; g += s[i + 1] * al; b += s[i + 2] * al; a += al; wsum += wt;
                    }
                }
                int o = (y * newWidth + x) * 4;
                if (a > 0)
                {
                    d[o] = (byte)Math.Clamp(r / a + 0.5, 0, 255);
                    d[o + 1] = (byte)Math.Clamp(g / a + 0.5, 0, 255);
                    d[o + 2] = (byte)Math.Clamp(b / a + 0.5, 0, 255);
                }
                d[o + 3] = (byte)Math.Clamp(a / Math.Max(wsum, 1e-9) + 0.5, 0, 255);
            }
        });
        return dst;
    }

    /// <summary>Cắt một vùng chữ nhật (toạ độ được kẹp vào trong ảnh).</summary>
    public PixelImage Crop(int x, int y, int cropWidth, int cropHeight)
    {
        x = Math.Clamp(x, 0, Width - 1); y = Math.Clamp(y, 0, Height - 1);
        cropWidth = Math.Clamp(cropWidth, 1, Width - x); cropHeight = Math.Clamp(cropHeight, 1, Height - y);
        var dst = new PixelImage(cropWidth, cropHeight);
        for (int row = 0; row < cropHeight; row++)
            Buffer.BlockCopy(Rgba, ((y + row) * Width + x) * 4, dst.Rgba, row * cropWidth * 4, cropWidth * 4);
        return dst;
    }
}
