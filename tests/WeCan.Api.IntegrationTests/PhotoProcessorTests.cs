using System.Buffers.Binary;
using System.Text;
using SkiaSharp;
using WeCan.Application.Features.Media.Images;
using WeCan.Infrastructure.Features.Media.Images;
using Xunit;
using static WeCan.Api.IntegrationTests.PhotosApi;

namespace WeCan.Api.IntegrationTests;

/// <summary>What the image library makes of the files that phones send.</summary>
public sealed class PhotoProcessorTests
{
    private static async Task<PhotoProcessing> ProcessAsync(byte[] file)
    {
        using var processor = new SkiaPhotoProcessor();
        return await processor.ProcessAsync(new Upload(file), CancellationToken.None);
    }

    private sealed class Upload(byte[] content) : IUploadedFile
    {
        public Task<ReadOnlyMemory<byte>?> ReadAsync(int mostBytes, CancellationToken cancellationToken) =>
            Task.FromResult(content.Length <= mostBytes ? new ReadOnlyMemory<byte>(content) : (ReadOnlyMemory<byte>?)null);
    }

    private static async Task<SKBitmap> LargeAsync(byte[] file) =>
        SKBitmap.Decode(Assert.IsType<PhotoProcessing.Ready>(await ProcessAsync(file)).Photo.Large.Span);

    [Theory]
    [InlineData(SKEncodedImageFormat.Jpeg)]
    [InlineData(SKEncodedImageFormat.Png)]
    [InlineData(SKEncodedImageFormat.Webp)]
    public async Task ThePictureIsWrittenAnewInTwoSizesAsync(SKEncodedImageFormat format)
    {
        var ready = Assert.IsType<PhotoProcessing.Ready>(await ProcessAsync(Picture(3000, 2000, format: format)));
        using var small = SKCodec.Create(new MemoryStream(ready.Photo.Small.ToArray()));
        using var large = SKCodec.Create(new MemoryStream(ready.Photo.Large.ToArray()));
        Assert.Equal((480, 320), (small.Info.Width, small.Info.Height));
        Assert.Equal((1440, 960), (large.Info.Width, large.Info.Height));
        Assert.Equal((SKEncodedImageFormat.Jpeg, SKEncodedImageFormat.Jpeg), (small.EncodedFormat, large.EncodedFormat));
    }

    [Fact]
    public async Task ASmallPictureIsNotBlownUpAsync()
    {
        using var large = await LargeAsync(Picture(400, 500));
        Assert.Equal((400, 500), (large.Width, large.Height));
    }

    [Fact]
    public async Task TransparencyBecomesWhiteAsync()
    {
        using var large = await LargeAsync(Picture(500, 500, SKColors.Transparent, SKEncodedImageFormat.Png));
        Assert.True(large.GetPixel(250, 250) is { Red: > 250, Green: > 250, Blue: > 250 });
    }

    // The mark is in the upper left corner of the stored picture. Each note says where that corner belongs.
    [Theory]
    [InlineData(1, false, "left top")]
    [InlineData(2, false, "right top")]
    [InlineData(3, false, "right bottom")]
    [InlineData(4, false, "left bottom")]
    [InlineData(5, true, "left top")]
    [InlineData(6, true, "right top")]
    [InlineData(7, true, "right bottom")]
    [InlineData(8, true, "left bottom")]
    public async Task ThePictureStandsUprightAndLosesItsNotesAsync(ushort orientation, bool turned, string corner)
    {
        var file = WithNotes(Marked(), orientation);
        Assert.Contains("GPS 28.2096", Encoding.Latin1.GetString(file), StringComparison.Ordinal);
        var ready = Assert.IsType<PhotoProcessing.Ready>(await ProcessAsync(file));
        foreach (var content in new[] { ready.Photo.Small, ready.Photo.Large })
        {
            var text = Encoding.Latin1.GetString(content.ToArray());
            Assert.DoesNotContain("GPS", text, StringComparison.Ordinal);
            Assert.DoesNotContain("Exif", text, StringComparison.Ordinal);
        }

        using var large = SKBitmap.Decode(ready.Photo.Large.Span);
        Assert.Equal(turned ? (600, 800) : (800, 600), (large.Width, large.Height));
        var (x, y) = (corner.StartsWith("left", StringComparison.Ordinal) ? 50 : large.Width - 50,
            corner.EndsWith("top", StringComparison.Ordinal) ? 50 : large.Height - 50);
        Assert.True(large.GetPixel(x, y) is { Red: > 200, Blue: < 60 }, $"No mark at the {corner}.");
        Assert.True(large.GetPixel(large.Width - x, large.Height - y) is { Red: < 60, Blue: > 200 });
    }

    [Fact]
    public async Task OtherFilesAreRefusedAsync()
    {
        var picture = Picture();
        foreach (var file in new[]
        {
            [], "<html><script>alert(1)</script></html>"u8.ToArray(), "GIF89a"u8.ToArray(),
            picture[..(picture.Length / 2)], picture[..10], Gif(), Encoding.ASCII.GetBytes("<svg width='900' height='900'/>")
        })
        {
            Assert.IsType<PhotoProcessing.NotReadable>(await ProcessAsync(file));
        }
    }

    [Fact]
    public async Task SizesAreLimitedAsync()
    {
        Assert.IsType<PhotoProcessing.TooSmall>(await ProcessAsync(Picture(399, 2000)));
        Assert.IsType<PhotoProcessing.TooLarge>(await ProcessAsync(new byte[(10 * 1024 * 1024) + 1]));
        // A few hundred bytes that claim 100 000 pixels a side ask for no memory.
        var bomb = Picture(500, 500, format: SKEncodedImageFormat.Png);
        BinaryPrimitives.WriteInt32BigEndian(bomb.AsSpan(16), 100_000);
        BinaryPrimitives.WriteInt32BigEndian(bomb.AsSpan(20), 100_000);
        BinaryPrimitives.WriteUInt32BigEndian(bomb.AsSpan(29), Crc(bomb.AsSpan(12, 17)));
        Assert.IsNotType<PhotoProcessing.Ready>(await ProcessAsync(bomb));
        // A PNG has to be read whole, so its limit is lower than that of a JPEG.
        Assert.IsType<PhotoProcessing.TooLarge>(
            await ProcessAsync(Picture(6000, 4500, format: SKEncodedImageFormat.Png)));
        Assert.IsType<PhotoProcessing.Ready>(await ProcessAsync(Picture(6000, 4500)));
    }

    // Blue with a red corner.
    private static byte[] Marked()
    {
        using var bitmap = new SKBitmap(800, 600);
        bitmap.Erase(SKColors.Blue);
        using (var canvas = new SKCanvas(bitmap))
        using (var red = new SKPaint { Color = SKColors.Red })
        {
            canvas.DrawRect(0, 0, 200, 200, red);
        }

        using var encoded = bitmap.Encode(SKEncodedImageFormat.Jpeg, 95);
        return encoded.ToArray();
    }

    // Adds an EXIF block with the orientation and a text that stands for a position, right after the first marker.
    private static byte[] WithNotes(byte[] jpeg, ushort orientation)
    {
        var text = "GPS 28.2096, 83.9856\0"u8;
        var block = new List<byte>();
        block.AddRange("Exif\0\0MM\0*\0\0\0\b\0\u0002"u8);
        block.AddRange([0x01, 0x0E, 0, 2, 0, 0, 0, (byte)text.Length, 0, 0, 0, 38]);
        block.AddRange([0x01, 0x12, 0, 3, 0, 0, 0, 1, 0, (byte)orientation, 0, 0]);
        block.AddRange([0, 0, 0, 0]);
        block.AddRange(text);
        return [.. jpeg[..2], 0xFF, 0xE1, 0, (byte)(block.Count + 2), .. block, .. jpeg[2..]];
    }

    // One pixel, which is a valid picture of a kind that is not accepted.
    private static byte[] Gif() => Convert.FromBase64String("R0lGODlhAQABAIAAAAAAAP///yH5BAEAAAAALAAAAAABAAEAAAIBRAA7");

    private static uint Crc(ReadOnlySpan<byte> data)
    {
        var crc = uint.MaxValue;
        foreach (var value in data)
        {
            crc ^= value;
            for (var bit = 0; bit < 8; bit++)
            {
                crc = (crc & 1) == 0 ? crc >> 1 : (crc >> 1) ^ 0xEDB88320;
            }
        }

        return ~crc;
    }
}
