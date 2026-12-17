using SkiaSharp;

namespace HackerNews.Api.Thumbnails;

/// <summary>Turns an image of any size and format into a small WebP that fills a fixed frame.</summary>
public static class ThumbnailRenderer
{
    // A decoded image costs four bytes a pixel, so this caps one decode at about 64 MB.
    public const int MaxSourcePixels = 16_000_000;

    private const int WebpQuality = 80;

    /// <summary>The thumbnail, or <c>null</c> when <paramref name="encoded"/> is not an image this can safely decode.</summary>
    public static byte[]? Render(byte[] encoded, int width, int height)
    {
        using var data = SKData.CreateCopy(encoded);
        using var codec = SKCodec.Create(data);

        if (codec is null || (long)codec.Info.Width * codec.Info.Height > MaxSourcePixels)
        {
            return null;
        }

        var decodedSize = codec.GetScaledDimensions(DecodeScale(codec.Info.Width, codec.Info.Height, width, height));
        var decodedInfo = new SKImageInfo(decodedSize.Width, decodedSize.Height, SKColorType.Rgba8888, SKAlphaType.Premul);

        using var source = new SKBitmap(decodedInfo);

        if (codec.GetPixels(decodedInfo, source.GetPixels()) is not (SKCodecResult.Success or SKCodecResult.IncompleteInput))
        {
            return null;
        }

        using var image = SKImage.FromBitmap(source);
        using var surface = SKSurface.Create(new SKImageInfo(width, height, SKColorType.Rgba8888, SKAlphaType.Premul));

        // White behind transparent logos, so they read the same in the light and dark themes.
        surface.Canvas.Clear(SKColors.White);
        surface.Canvas.DrawImage(
            image,
            CentredCrop(source.Width, source.Height, (float)width / height),
            new SKRect(0, 0, width, height),
            new SKSamplingOptions(SKFilterMode.Linear, SKMipmapMode.Linear));

        using var thumbnail = surface.Snapshot();
        using var webp = thumbnail.Encode(SKEncodedImageFormat.Webp, WebpQuality);

        return webp?.ToArray();
    }

    /// <summary>
    /// The smallest fraction of the source that still covers the frame. JPEG can decode straight
    /// to a fraction of its size, which saves most of the memory a large photo would need.
    /// </summary>
    public static float DecodeScale(int sourceWidth, int sourceHeight, int width, int height) =>
        Math.Min(1f, Math.Max((float)width / sourceWidth, (float)height / sourceHeight));

    private static SKRect CentredCrop(int width, int height, float aspect)
    {
        var cropWidth = Math.Min(width, height * aspect);
        var cropHeight = cropWidth / aspect;
        var left = (width - cropWidth) / 2;
        var top = (height - cropHeight) / 2;

        return new SKRect(left, top, left + cropWidth, top + cropHeight);
    }
}
