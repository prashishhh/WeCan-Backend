using SkiaSharp;
using WeCan.Application.Features.Media.Images;
using WeCan.Domain.Features.Media;

namespace WeCan.Infrastructure.Features.Media.Images;

/// <summary>Reads and redraws pictures with Skia, the graphics library of Chrome and Android (decision 0007).</summary>
/// <remarks>
/// The size of a picture is read before any of its pixels, so a small file that claims a huge picture is refused without
/// asking for its memory. Only a few pictures are worked on at once, because each needs memory for its pixels.
/// </remarks>
internal sealed class SkiaPhotoProcessor : IPhotoProcessor, IDisposable
{
    private const int Quality = 82;

    // 100 MB of memory. Only a PNG can reach it, because it has to be read at its full size.
    private const long MaxDecodedPixels = 25_000_000;

    // Fewer than the processors, so uploads never take all of them from other requests.
    private readonly SemaphoreSlim places = new(Math.Clamp(Environment.ProcessorCount / 2, 1, 4));

    public async Task<PhotoProcessing> ProcessAsync(IUploadedFile file, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(file);
        await places.WaitAsync(cancellationToken);
        try
        {
            if (await file.ReadAsync(PhotoRules.MaxFileBytes, cancellationToken) is not { } content)
            {
                return new PhotoProcessing.TooLarge();
            }

            return await Task.Run(() => Process(content), cancellationToken);
        }
        finally
        {
            places.Release();
        }
    }

    public void Dispose() => places.Dispose();

    private static PhotoProcessing Process(ReadOnlyMemory<byte> content)
    {
        using var data = SKData.CreateCopy(content.Span);
        using var codec = SKCodec.Create(data);
        if (codec is null
            || codec.EncodedFormat is not (SKEncodedImageFormat.Jpeg or SKEncodedImageFormat.Png
                or SKEncodedImageFormat.Webp)
            || codec.Info.Width <= 0 || codec.Info.Height <= 0)
        {
            return new PhotoProcessing.NotReadable();
        }

        var (width, height) = (codec.Info.Width, codec.Info.Height);
        if ((long)width * height > PhotoRules.MaxPixels)
        {
            return new PhotoProcessing.TooLarge();
        }

        if (Math.Min(width, height) < PhotoRules.MinSide)
        {
            return new PhotoProcessing.TooSmall();
        }

        var decoded = Decoded(codec);
        if ((long)decoded.Width * decoded.Height > MaxDecodedPixels)
        {
            return new PhotoProcessing.TooLarge();
        }

        using var bitmap = new SKBitmap(decoded);
        // A file that ends early is refused too: half a picture is not what the person chose.
        if (codec.GetPixels(bitmap.Info, bitmap.GetPixels()) != SKCodecResult.Success)
        {
            return new PhotoProcessing.NotReadable();
        }

        return new PhotoProcessing.Ready(new ProcessedPhoto(
            Draw(bitmap, codec.EncodedOrigin, PhotoRules.SmallSide),
            Draw(bitmap, codec.EncodedOrigin, PhotoRules.LargeSide)));
    }

    // JPEG can be read at a fraction of its size, which saves most of the memory of a large photo.
    private static SKImageInfo Decoded(SKCodec codec)
    {
        var size = codec.Info.Size;
        var longest = Math.Max(size.Width, size.Height);
        if (longest > PhotoRules.LargeSide)
        {
            var scaled = codec.GetScaledDimensions((float)PhotoRules.LargeSide / longest);
            size = Math.Max(scaled.Width, scaled.Height) >= PhotoRules.LargeSide ? scaled : size;
        }

        return new SKImageInfo(size.Width, size.Height, SKImageInfo.PlatformColorType, SKAlphaType.Premul,
            SKColorSpace.CreateSrgb());
    }

    // Draws upright on white, because JPEG has no transparency, and never larger than the original.
    private static byte[] Draw(SKBitmap bitmap, SKEncodedOrigin origin, int longestSide)
    {
        var (width, height) = IsSideways(origin) ? (bitmap.Height, bitmap.Width) : (bitmap.Width, bitmap.Height);
        var scale = Math.Min(1f, (float)longestSide / Math.Max(width, height));
        var info = new SKImageInfo(Math.Max(1, (int)MathF.Round(width * scale)),
            Math.Max(1, (int)MathF.Round(height * scale)), SKImageInfo.PlatformColorType, SKAlphaType.Opaque,
            SKColorSpace.CreateSrgb());
        using var target = new SKBitmap(info);
        using (var canvas = new SKCanvas(target))
        {
            canvas.Clear(SKColors.White);
            canvas.Scale((float)info.Width / width, (float)info.Height / height);
            canvas.Concat(Upright(origin, bitmap.Width, bitmap.Height));
            canvas.DrawBitmap(bitmap, 0, 0, new SKSamplingOptions(SKFilterMode.Linear, SKMipmapMode.Linear), null);
        }

        using var encoded = target.Encode(SKEncodedImageFormat.Jpeg, Quality);
        return encoded?.ToArray() ?? throw new InvalidOperationException("The picture could not be written.");
    }

    private static bool IsSideways(SKEncodedOrigin origin) => origin is SKEncodedOrigin.LeftTop
        or SKEncodedOrigin.RightTop or SKEncodedOrigin.RightBottom or SKEncodedOrigin.LeftBottom;

    // Phones store the picture as the sensor saw it and note how it was held. The note is lost with the redrawing, so
    // the turn is applied here. The rows are x' = ax + by + c and y' = dx + ey + f.
    private static SKMatrix Upright(SKEncodedOrigin origin, int width, int height) => origin switch
    {
        SKEncodedOrigin.TopRight => new SKMatrix(-1, 0, width, 0, 1, 0, 0, 0, 1),
        SKEncodedOrigin.BottomRight => new SKMatrix(-1, 0, width, 0, -1, height, 0, 0, 1),
        SKEncodedOrigin.BottomLeft => new SKMatrix(1, 0, 0, 0, -1, height, 0, 0, 1),
        SKEncodedOrigin.LeftTop => new SKMatrix(0, 1, 0, 1, 0, 0, 0, 0, 1),
        SKEncodedOrigin.RightTop => new SKMatrix(0, -1, height, 1, 0, 0, 0, 0, 1),
        SKEncodedOrigin.RightBottom => new SKMatrix(0, -1, height, -1, 0, width, 0, 0, 1),
        SKEncodedOrigin.LeftBottom => new SKMatrix(0, 1, 0, -1, 0, width, 0, 0, 1),
        _ => SKMatrix.Identity
    };
}
