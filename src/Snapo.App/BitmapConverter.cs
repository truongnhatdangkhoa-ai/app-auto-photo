using System.Runtime.InteropServices;
using Avalonia;
using Avalonia.Media.Imaging;
using Avalonia.Platform;
using Snapo.Core;

namespace Snapo.App;

internal static class BitmapConverter
{
    /// <summary>Chuyển <see cref="PixelImage"/> (RGBA) sang bitmap của Avalonia (BGRA).</summary>
    public static WriteableBitmap ToBitmap(PixelImage img)
    {
        var wb = new WriteableBitmap(new PixelSize(img.Width, img.Height), new Vector(96, 96), PixelFormat.Bgra8888, AlphaFormat.Opaque);
        using var fb = wb.Lock();
        var row = new byte[img.Width * 4];
        byte[] s = img.Rgba;
        for (int y = 0; y < img.Height; y++)
        {
            int si = y * img.Width * 4;
            for (int x = 0; x < img.Width; x++)
            {
                int i = si + x * 4, o = x * 4;
                row[o] = s[i + 2]; row[o + 1] = s[i + 1]; row[o + 2] = s[i]; row[o + 3] = 255;
            }
            Marshal.Copy(row, 0, IntPtr.Add(fb.Address, y * fb.RowBytes), row.Length);
        }
        return wb;
    }
}
