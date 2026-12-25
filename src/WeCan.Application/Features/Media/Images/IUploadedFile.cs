namespace WeCan.Application.Features.Media.Images;

/// <summary>A file that somebody sent. It is read into memory only once it is its turn to be worked on.</summary>
public interface IUploadedFile
{
    /// <summary>The whole content, or null when it is larger than the most.</summary>
    Task<ReadOnlyMemory<byte>?> ReadAsync(int mostBytes, CancellationToken cancellationToken);
}
