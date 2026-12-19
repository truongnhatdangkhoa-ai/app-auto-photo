namespace Snapo.Core;

public enum FrameStyle { None, WhiteThin, WhiteThick, Black, Polaroid }

public static class Frames
{
    public static PixelImage Apply(PixelImage src, FrameStyle style)
    {
        ArgumentNullException.ThrowIfNull(src);
        if (style == FrameStyle.None) return src;
        int side = Math.Min(src.Width, src.Height);
        (int l, int t, int r, int b, byte cr, byte cg, byte cb) = style switch
        {
            FrameStyle.WhiteThin => (side / 50, side / 50, side / 50, side / 50, (byte)250, (byte)250, (byte)248),
            FrameStyle.WhiteThick => (side / 16, side / 16, side / 16, side / 16, (byte)250, (byte)250, (byte)248),
            FrameStyle.Black => (side / 30, side / 30, side / 30, side / 30, (byte)12, (byte)12, (byte)14),
            _ => (side / 24, side / 24, side / 24, side * 6 / 25, (byte)248, (byte)246, (byte)240), // Polaroid
        };
        l = Math.Max(l, 2); t = Math.Max(t, 2); r = Math.Max(r, 2); b = Math.Max(b, 2);
        int nw = src.Width + l + r, nh = src.Height + t + b;
        var dst = new PixelImage(nw, nh);
        for (int i = 0; i < dst.Rgba.Length; i += 4) { dst.Rgba[i] = cr; dst.Rgba[i + 1] = cg; dst.Rgba[i + 2] = cb; dst.Rgba[i + 3] = 255; }
        for (int y = 0; y < src.Height; y++)
            Buffer.BlockCopy(src.Rgba, y * src.Width * 4, dst.Rgba, ((y + t) * nw + l) * 4, src.Width * 4);
        return dst;
    }
}
