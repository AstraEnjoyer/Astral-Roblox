using Astral.Core;
using SkiaSharp;

namespace Astral.Desktop.Services;

// Roblox uses the centre of the 64 px canvas as the cursor hot spot.
public static class CursorArt
{
    public static byte[] Render(int shape, string start, string end)
    {
        static SKColor Parse(string s)
        {
            if (s.Length != 7 || s[0] != '#' || !SKColor.TryParse(s, out var color))
                throw new InvalidDataException("Enter a six-digit colour such as #8A74FF.");
            return color;
        }
        using var surface = SKSurface.Create(new SKImageInfo(64, 64, SKColorType.Rgba8888, SKAlphaType.Premul));
        var c = surface.Canvas;
        c.Clear(SKColors.Transparent);
        using var shader = SKShader.CreateLinearGradient(new SKPoint(29, 23), new SKPoint(40, 46),
            [Parse(start), Parse(end)], null, SKShaderTileMode.Clamp);
        using var fill = new SKPaint { IsAntialias = true, Shader = shader, StrokeCap = SKStrokeCap.Round };
        using var outline = new SKPaint { IsAntialias = true, Color = new SKColor(18, 18, 32, 225),
            StrokeJoin = SKStrokeJoin.Round, StrokeCap = SKStrokeCap.Round, Style = SKPaintStyle.Stroke };
        using var path = new SKPath();
        switch (shape)
        {
            case 0:
                path.MoveTo(32, 32);
                path.LineTo(47, 44); path.LineTo(40, 44); path.LineTo(44, 52);
                path.LineTo(40, 54); path.LineTo(36, 46); path.LineTo(32, 51); path.Close();
                break;
            case 1: path.AddCircle(32, 32, 4); break;
            case 2:
                path.MoveTo(32, 21); path.LineTo(32, 28); path.MoveTo(32, 36); path.LineTo(32, 43);
                path.MoveTo(21, 32); path.LineTo(28, 32); path.MoveTo(36, 32); path.LineTo(43, 32);
                break;
            case 3: path.AddCircle(32, 32, 9); break;
            case 4:
                path.MoveTo(27, 22); path.LineTo(37, 22); path.MoveTo(32, 22); path.LineTo(32, 42);
                path.MoveTo(27, 42); path.LineTo(37, 42);
                break;
            default: throw new InvalidDataException("Choose a cursor style.");
        }
        outline.StrokeWidth = shape < 2 ? 3 : 5;
        fill.StrokeWidth = 2.5f;
        fill.Style = shape < 2 ? SKPaintStyle.Fill : SKPaintStyle.Stroke;
        c.DrawPath(path, outline);
        c.DrawPath(path, fill);
        using var image = surface.Snapshot();
        using var data = image.Encode(SKEncodedImageFormat.Png, 100);
        return data.ToArray();
    }

    public static byte[] Tint(byte[] input, string start, string end)
    {
        if (start.Length != 7 || end.Length != 7 || !SKColor.TryParse(start, out var from) || !SKColor.TryParse(end, out var to))
            throw new InvalidDataException("Choose two six-digit colours.");
        using var codec = SKCodec.Create(new MemoryStream(input));
        if (codec == null || codec.Info.Width > 2048 || codec.Info.Height > 2048)
            throw new InvalidDataException("Unsupported emote wheel image.");
        using var bitmap = SKBitmap.Decode(codec) ?? throw new InvalidDataException("Invalid wheel image.");
        using var canvas = new SKCanvas(bitmap);
        using var shader = SKShader.CreateLinearGradient(new SKPoint(0, 0), new SKPoint(bitmap.Width, bitmap.Height),
            [from, to], null, SKShaderTileMode.Clamp);
        using var paint = new SKPaint { BlendMode = SKBlendMode.SrcIn, Shader = shader };
        canvas.DrawPaint(paint);
        using var image = bitmap.Encode(SKEncodedImageFormat.Png, 100);
        return image.ToArray();
    }

    public static Dictionary<string, byte[]> Set(int pointer, int shift, string start, string end) => new()
    {
        [AssetLibrary.Arrow] = Render(pointer, start, end),
        [AssetLibrary.Far] = Render(pointer, start, end),
        [AssetLibrary.Beam] = Render(4, start, end),
        [AssetLibrary.Lock] = Render(shift, start, end)
    };
}
