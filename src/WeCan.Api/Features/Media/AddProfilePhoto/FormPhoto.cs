using WeCan.Application.Features.Media.Images;

namespace WeCan.Api.Features.Media.AddProfilePhoto;

/// <summary>The file of a form. The web server counted its bytes, so the length is not the sender's word.</summary>
internal sealed class FormPhoto(IFormFile file) : IUploadedFile
{
    public async Task<ReadOnlyMemory<byte>?> ReadAsync(int mostBytes, CancellationToken cancellationToken)
    {
        if (file.Length > mostBytes)
        {
            return null;
        }

        var content = new byte[file.Length];
        await using var stream = file.OpenReadStream();
        await stream.ReadExactlyAsync(content, cancellationToken);
        return content;
    }
}
