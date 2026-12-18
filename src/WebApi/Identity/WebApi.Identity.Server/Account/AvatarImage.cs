using SkiaSharp;

namespace soft.square.net.WebApi.Identity.Server.Account;

/// <summary>
/// Turns an uploaded picture into the one the service keeps: the middle square, at most <see cref="Size"/> pixels wide,
/// written again as WebP. Nothing of the upload's file survives (no metadata such as the place a photo was taken).
/// </summary>
public static class AvatarImage
{
    public const int Size = 256;
    public const int MaxUploadBytes = 2 * 1024 * 1024;
    /// <summary>A picture with more pixels than this is refused before it is decoded.</summary>
    public const long MaxPixels = 40_000_000;
    public const string ContentType = "image/webp";

    /// <summary>null: not a JPEG, PNG or WebP picture this service takes.</summary>
    public static byte[]? Normalize(byte[] upload)
    {
        if (upload.Length is 0 or > MaxUploadBytes) return null;
        using var data = SKData.CreateCopy(upload);
        using var codec = SKCodec.Create(data);
        if (codec is null
            || codec.EncodedFormat is not (SKEncodedImageFormat.Jpeg or SKEncodedImageFormat.Png or SKEncodedImageFormat.Webp)
            || (long)codec.Info.Width * codec.Info.Height is <= 0 or > MaxPixels)
            return null;
        using var source = SKBitmap.Decode(codec);
        if (source is null) return null;

        var side = Math.Min(source.Width, source.Height);
        var size = Math.Min(side, Size);
        var middle = SKRect.Create((source.Width - side) / 2f, (source.Height - side) / 2f, side, side);
        using var surface = SKSurface.Create(new SKImageInfo(size, size));
        var canvas = surface.Canvas;
        canvas.Clear(SKColors.Transparent);
        // A phone stores a photo as the sensor saw it and says how to turn it; the turn is done here, once.
        Orient(canvas, codec.EncodedOrigin, size);
        using var image = SKImage.FromBitmap(source);
        canvas.DrawImage(image, middle, SKRect.Create(0, 0, size, size), new SKSamplingOptions(SKFilterMode.Linear, SKMipmapMode.Linear));
        using var result = surface.Snapshot();
        using var encoded = result.Encode(SKEncodedImageFormat.Webp, 85);
        return encoded.ToArray();
    }

    /// <summary>The square is the same square however it is turned, so turning the drawing is enough.</summary>
    private static void Orient(SKCanvas canvas, SKEncodedOrigin origin, int size)
    {
        // Where a stored point goes: x' = a*x + b*y, y' = c*x + d*y, about the middle of the square.
        var (a, b, c, d) = origin switch
        {
            SKEncodedOrigin.TopRight => (-1, 0, 0, 1),
            SKEncodedOrigin.BottomRight => (-1, 0, 0, -1),
            SKEncodedOrigin.BottomLeft => (1, 0, 0, -1),
            SKEncodedOrigin.LeftTop => (0, 1, 1, 0),
            SKEncodedOrigin.RightTop => (0, -1, 1, 0),
            SKEncodedOrigin.RightBottom => (0, -1, -1, 0),
            SKEncodedOrigin.LeftBottom => (0, 1, -1, 0),
            _ => (1, 0, 0, 1),
        };
        canvas.Translate(size / 2f, size / 2f);
        var turn = new SKMatrix(a, b, 0, c, d, 0, 0, 0, 1);
        canvas.Concat(in turn);
        canvas.Translate(-size / 2f, -size / 2f);
    }
}
