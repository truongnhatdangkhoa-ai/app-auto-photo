namespace Snapo.Core;

public enum OverlayPosition { TopLeft, TopRight, BottomLeft, BottomRight, Center }

/// <summary>Đóng dấu (logo hoặc chữ đã vẽ sẵn thành ảnh có nền trong suốt) lên ảnh.</summary>
public static class Overlay
{
    /// <param name="widthFraction">Bề rộng dấu so với bề rộng ảnh (0.05..1).</param>
    /// <param name="opacity">Độ đậm 0..1.</param>
    public static PixelImage Apply(PixelImage baseImage, PixelImage stamp, OverlayPosition position, double widthFraction = 0.22, double opacity = 0.85)
    {
        ArgumentNullException.ThrowIfNull(baseImage);
        ArgumentNullException.ThrowIfNull(stamp);
        widthFraction = Math.Clamp(widthFraction, 0.03, 1.0);
        opacity = Math.Clamp(opacity, 0, 1);
        if (opacity <= 0) return baseImage;

        int sw = Math.Max(1, (int)Math.Round(baseImage.Width * widthFraction));
        int sh = Math.Max(1, (int)Math.Round((double)stamp.Height * sw / stamp.Width));
        if (sh > baseImage.Height) { sh = baseImage.Height; sw = Math.Max(1, (int)Math.Round((double)stamp.Width * sh / stamp.Height)); }
        var scaled = stamp.Resized(sw, sh);

        int margin = (int)Math.Round(Math.Min(baseImage.Width, baseImage.Height) * 0.03);
        int x = position switch
        {
            OverlayPosition.TopLeft or OverlayPosition.BottomLeft => margin,
            OverlayPosition.Center => (baseImage.Width - sw) / 2,
            _ => baseImage.Width - sw - margin,
        };
        int y = position switch
        {
            OverlayPosition.TopLeft or OverlayPosition.TopRight => margin,
            OverlayPosition.Center => (baseImage.Height - sh) / 2,
            _ => baseImage.Height - sh - margin,
        };
        x = Math.Clamp(x, 0, Math.Max(0, baseImage.Width - sw));
        y = Math.Clamp(y, 0, Math.Max(0, baseImage.Height - sh));

        var dst = baseImage.Clone();
        byte[] d = dst.Rgba, s = scaled.Rgba;
        for (int row = 0; row < sh && y + row < dst.Height; row++)
            for (int col = 0; col < sw && x + col < dst.Width; col++)
            {
                int si = (row * sw + col) * 4, di = ((y + row) * dst.Width + x + col) * 4;
                double a = s[si + 3] / 255.0 * opacity;
                if (a <= 0) continue;
                d[di] = (byte)(d[di] + (s[si] - d[di]) * a + 0.5);
                d[di + 1] = (byte)(d[di + 1] + (s[si + 1] - d[di + 1]) * a + 0.5);
                d[di + 2] = (byte)(d[di + 2] + (s[si + 2] - d[di + 2]) * a + 0.5);
            }
        return dst;
    }
}
