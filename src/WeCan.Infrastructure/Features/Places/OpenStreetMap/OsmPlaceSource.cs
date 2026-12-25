using WeCan.Application.Features.Places.RefreshPlaces;

namespace WeCan.Infrastructure.Features.Places.OpenStreetMap;

/// <summary>Where the extract of OpenStreetMap is downloaded.</summary>
/// <param name="Address">The address of a file in the PBF format.</param>
internal sealed record OsmPlaceSourceOptions(Uri Address);

/// <summary>Downloads the extract of OpenStreetMap for Nepal and finds the places in it (decision 0008).</summary>
/// <remarks>
/// The file is written to a temporary one, which disappears when it is closed, because it has to be read more than once. A
/// download that ends early is noticed: the length must be the announced one.
/// </remarks>
internal sealed class OsmPlaceSource(HttpClient client, OsmPlaceSourceOptions options) : IPlaceSource
{
    /// <summary>The largest accepted file. The extract of Nepal is far below it.</summary>
    internal const long LongestDownload = 1024L * 1024 * 1024;

    public async Task<IReadOnlyList<SourcePlace>> ReadAsync(CancellationToken cancellationToken)
    {
        using var response = await client.GetAsync(options.Address, HttpCompletionOption.ResponseHeadersRead,
            cancellationToken);
        response.EnsureSuccessStatusCode();
        if (response.Content.Headers.ContentLength > LongestDownload)
        {
            throw new InvalidDataException("The extract is too large.");
        }

        var file = new FileStream(Path.Combine(Path.GetTempPath(), Path.GetRandomFileName()), new FileStreamOptions
        {
            Mode = FileMode.CreateNew,
            Access = FileAccess.ReadWrite,
            Options = FileOptions.Asynchronous | FileOptions.DeleteOnClose | FileOptions.SequentialScan
        });
        await using (file)
        {
            await using (var download = await response.Content.ReadAsStreamAsync(cancellationToken))
            {
                await CopyAsync(download, file, cancellationToken);
            }

            if (response.Content.Headers.ContentLength is { } announced && announced != file.Length)
            {
                throw new InvalidDataException("The download ended early.");
            }

            return await OsmPlaceFinder.FindAsync(file, cancellationToken);
        }
    }

    private static async Task CopyAsync(Stream download, FileStream file, CancellationToken cancellationToken)
    {
        var buffer = new byte[128 * 1024];
        int read;
        while ((read = await download.ReadAsync(buffer, cancellationToken)) > 0)
        {
            if (file.Length + read > LongestDownload)
            {
                throw new InvalidDataException("The extract is too large.");
            }

            await file.WriteAsync(buffer.AsMemory(0, read), cancellationToken);
        }

        await file.FlushAsync(cancellationToken);
    }
}
