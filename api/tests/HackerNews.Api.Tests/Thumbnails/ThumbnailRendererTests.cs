using System.Text;
using HackerNews.Api.Thumbnails;
using SkiaSharp;

namespace HackerNews.Api.Tests.Thumbnails;

public sealed class ThumbnailRendererTests
{
    private const int Width = 192;
    private const int Height = 108;

    private static SKBitmap Render(byte[] encoded)
    {
        var webp = ThumbnailRenderer.Render(encoded, Width, Height);

        Assert.NotNull(webp);
        Assert.True(TestImages.IsWebp(webp));

        return TestImages.Decode(webp);
    }

    private static void AssertNear(SKColor expected, SKColor actual)
    {
        Assert.InRange(actual.Red, expected.Red - 12, expected.Red + 12);
        Assert.InRange(actual.Green, expected.Green - 12, expected.Green + 12);
        Assert.InRange(actual.Blue, expected.Blue - 12, expected.Blue + 12);
        Assert.Equal(255, actual.Alpha);
    }

    private static byte[] Striped(int width, int height, SKRect blue) =>
        TestImages.Encode(width, height, SKEncodedImageFormat.Png, canvas =>
        {
            canvas.Clear(SKColors.Red);
            using var paint = new SKPaint { Color = SKColors.Blue };
            canvas.DrawRect(blue, paint);
        });

    [Theory]
    [InlineData(1200, 630)]
    [InlineData(192, 108)]
    [InlineData(64, 64)]
    [InlineData(10, 400)]
    [InlineData(1, 1)]
    public void Fills_the_frame_whatever_the_source_size(int sourceWidth, int sourceHeight)
    {
        using var thumbnail = Render(TestImages.Png(sourceWidth, sourceHeight));

        Assert.Equal((Width, Height), (thumbnail.Width, thumbnail.Height));
        AssertNear(SKColors.Teal, thumbnail.GetPixel(0, 0));
        AssertNear(SKColors.Teal, thumbnail.GetPixel(Width - 1, Height - 1));
    }

    [Fact]
    public void Crops_a_wide_image_to_its_centre()
    {
        using var thumbnail = Render(Striped(600, 108, new SKRect(204, 0, 396, 108)));

        AssertNear(SKColors.Blue, thumbnail.GetPixel(2, 54));
        AssertNear(SKColors.Blue, thumbnail.GetPixel(96, 54));
        AssertNear(SKColors.Blue, thumbnail.GetPixel(Width - 3, 54));
    }

    [Fact]
    public void Crops_a_tall_image_to_its_centre()
    {
        using var thumbnail = Render(Striped(192, 600, new SKRect(0, 246, 192, 354)));

        AssertNear(SKColors.Blue, thumbnail.GetPixel(96, 2));
        AssertNear(SKColors.Blue, thumbnail.GetPixel(96, Height - 3));
    }

    [Fact]
    public void Keeps_the_whole_picture_when_the_shape_already_matches()
    {
        using var thumbnail = Render(Striped(960, 540, new SKRect(480, 0, 960, 540)));

        AssertNear(SKColors.Red, thumbnail.GetPixel(4, 54));
        AssertNear(SKColors.Red, thumbnail.GetPixel(90, 54));
        AssertNear(SKColors.Blue, thumbnail.GetPixel(102, 54));
        AssertNear(SKColors.Blue, thumbnail.GetPixel(Width - 5, 54));
    }

    [Fact]
    public void Keeps_the_full_width_of_the_centre_of_a_wide_image()
    {
        var edged = TestImages.Encode(600, 108, SKEncodedImageFormat.Png, canvas =>
        {
            canvas.Clear(SKColors.Red);
            using var blue = new SKPaint { Color = SKColors.Blue };
            using var green = new SKPaint { Color = SKColors.Green };
            canvas.DrawRect(new SKRect(204, 0, 396, 108), blue);
            canvas.DrawRect(new SKRect(204, 0, 224, 108), green);
        });

        using var thumbnail = Render(edged);

        AssertNear(SKColors.Green, thumbnail.GetPixel(8, 54));
        AssertNear(SKColors.Blue, thumbnail.GetPixel(40, 54));
    }

    [Theory]
    [InlineData(1920, 1080, 0.1f)]
    [InlineData(1000, 2000, 0.192f)]
    [InlineData(3840, 540, 0.2f)]
    [InlineData(192, 108, 1f)]
    [InlineData(100, 50, 1f)]
    public void Decodes_a_large_source_at_the_smallest_size_that_covers_the_frame(int sourceWidth, int sourceHeight, float scale) =>
        Assert.Equal(scale, ThumbnailRenderer.DecodeScale(sourceWidth, sourceHeight, Width, Height), 4);

    [Fact]
    public void Refuses_an_image_whose_pixels_are_corrupt()
    {
        var jpeg = TestImages.Encode(64, 64, SKEncodedImageFormat.Jpeg, canvas => canvas.Clear(SKColors.Teal));
        jpeg.AsSpan(jpeg.Length / 2).Clear();

        Assert.Null(ThumbnailRenderer.Render(jpeg, Width, Height));
    }

    [Fact]
    public void Puts_white_behind_a_transparent_image()
    {
        using var thumbnail = Render(TestImages.Png(300, 300, SKColors.Transparent));

        AssertNear(SKColors.White, thumbnail.GetPixel(96, 54));
    }

    [Theory]
    [InlineData(SKEncodedImageFormat.Jpeg)]
    [InlineData(SKEncodedImageFormat.Webp)]
    public void Reads_other_common_formats(SKEncodedImageFormat format)
    {
        using var thumbnail = Render(TestImages.Encode(1600, 900, format, canvas => canvas.Clear(SKColors.Teal)));

        Assert.Equal((Width, Height), (thumbnail.Width, thumbnail.Height));
        AssertNear(SKColors.Teal, thumbnail.GetPixel(96, 54));
    }

    [Fact]
    public void Is_much_smaller_than_a_large_source()
    {
        var photo = TestImages.Encode(1600, 900, SKEncodedImageFormat.Png, canvas =>
        {
            using var paint = new SKPaint();
            paint.Shader = SKShader.CreateLinearGradient(
                new SKPoint(0, 0), new SKPoint(1600, 900), [SKColors.Orange, SKColors.Navy], SKShaderTileMode.Clamp);
            canvas.DrawPaint(paint);
        });

        var webp = ThumbnailRenderer.Render(photo, Width, Height);

        Assert.NotNull(webp);
        Assert.InRange(webp.Length, 1, 20_000);
    }

    [Theory]
    [InlineData("")]
    [InlineData("not an image")]
    [InlineData("<svg xmlns='http://www.w3.org/2000/svg'/>")]
    public void Refuses_bytes_that_are_not_an_image(string content) =>
        Assert.Null(ThumbnailRenderer.Render(Encoding.UTF8.GetBytes(content), Width, Height));

    [Fact]
    public void Refuses_a_truncated_header() =>
        Assert.Null(ThumbnailRenderer.Render(TestImages.Png(64, 64)[..20], Width, Height));

    [Fact]
    public void Accepts_an_image_at_the_pixel_limit_and_refuses_one_past_it()
    {
        Assert.Equal(16_000_000, ThumbnailRenderer.MaxSourcePixels);
        Assert.NotNull(ThumbnailRenderer.Render(TestImages.Png(4000, 4000), Width, Height));
        Assert.Null(ThumbnailRenderer.Render(TestImages.Png(4001, 4000), Width, Height));
    }
}
