using SkiaSharp;
using Snapo.Core;

namespace Snapo.Imaging;

/// <summary>Vẽ một dòng chữ (chữ trắng, viền tối) thành ảnh nền trong suốt để đóng dấu lên ảnh.</summary>
public static class TextStamp
{
    public static PixelImage Render(string text, int fontSize = 120)
    {
        text = (text ?? "").Trim();
        if (text.Length == 0) throw new ArgumentException("Chưa có chữ để đóng dấu.", nameof(text));
        if (text.Length > 80) text = text[..80];

        using var typeface = PickTypeface(text);
        using var font = new SKFont(typeface, fontSize) { Edging = SKFontEdging.SubpixelAntialias };
        float textWidth = font.MeasureText(typeface.GetGlyphs(text));
        var metrics = font.Metrics;
        int pad = fontSize / 6;
        int w = (int)Math.Ceiling(textWidth) + pad * 2;
        int h = (int)Math.Ceiling(metrics.Descent - metrics.Ascent) + pad * 2;
        float baseline = pad - metrics.Ascent;

        var info = new SKImageInfo(w, h, SKColorType.Rgba8888, SKAlphaType.Premul);
        using var bmp = new SKBitmap(info);
        using (var canvas = new SKCanvas(bmp))
        {
            canvas.Clear(SKColors.Transparent);
            using var outline = new SKPaint { IsAntialias = true, Color = new SKColor(0, 0, 0, 200), Style = SKPaintStyle.StrokeAndFill, StrokeWidth = fontSize / 14f, StrokeJoin = SKStrokeJoin.Round };
            using var fill = new SKPaint { IsAntialias = true, Color = SKColors.White, Style = SKPaintStyle.Fill };
            canvas.DrawText(text, pad, baseline, font, outline);
            canvas.DrawText(text, pad, baseline, font, fill);
        }

        // Skia vẽ theo alpha nhân sẵn; PixelImage cần alpha thẳng.
        byte[] px = bmp.Bytes;
        for (int i = 0; i < px.Length; i += 4)
        {
            int a = px[i + 3];
            if (a == 0 || a == 255) continue;
            px[i] = (byte)Math.Min(255, px[i] * 255 / a);
            px[i + 1] = (byte)Math.Min(255, px[i + 1] * 255 / a);
            px[i + 2] = (byte)Math.Min(255, px[i + 2] * 255 / a);
        }
        return new PixelImage(w, h, px);
    }

    // Font mặc định có thể thiếu chữ có dấu tiếng Việt: thử tìm font khác có đủ ký tự.
    static SKTypeface PickTypeface(string text)
    {
        var def = SKTypeface.Default;
        try
        {
            var glyphs = def.GetGlyphs(text);
            for (int i = 0; i < glyphs.Length; i++)
            {
                if (glyphs[i] != 0) continue;
                int codepoint = char.ConvertToUtf32(text, Math.Min(i, text.Length - 1));
                var alt = SKFontManager.Default.MatchCharacter(codepoint);
                if (alt != null) return alt;
                break;
            }
        }
        catch { /* dùng font mặc định */ }
        return def;
    }
}
