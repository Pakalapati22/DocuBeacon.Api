using DocuBeacon.Api.Options;
using Microsoft.Extensions.Options;

namespace DocuBeacon.Api.Services;

/// <summary>Checks count, size and type of uploaded files before any of them is processed.</summary>
public class PdfUploadValidator(IOptions<UploadOptions> options)
{
    // Readers accept a PDF header anywhere in the first 1024 bytes, so look there too.
    private const int HeaderSearchLength = 1024;

    private readonly UploadOptions _options = options.Value;

    public async Task ValidateAsync(IReadOnlyList<IFormFile> files, CancellationToken cancellationToken)
    {
        if (files.Count == 0)
        {
            throw new RequestRejectedException(StatusCodes.Status400BadRequest, "Attach at least one PDF file.");
        }

        if (files.Count > _options.MaxFilesPerRequest)
        {
            throw new RequestRejectedException(StatusCodes.Status400BadRequest,
                $"Upload at most {_options.MaxFilesPerRequest} files at a time.");
        }

        foreach (var file in files)
        {
            var name = GetSafeFileName(file);

            if (file.Length == 0)
            {
                throw new RequestRejectedException(StatusCodes.Status400BadRequest, $"\"{name}\" is empty.");
            }

            if (file.Length > _options.MaxFileSizeBytes)
            {
                throw new RequestRejectedException(StatusCodes.Status413PayloadTooLarge,
                    $"\"{name}\" is larger than the {_options.MaxFileSizeMb} MB limit.");
            }

            if (!Path.GetExtension(name).Equals(".pdf", StringComparison.OrdinalIgnoreCase)
                || !await HasPdfHeaderAsync(file, cancellationToken))
            {
                throw new RequestRejectedException(StatusCodes.Status415UnsupportedMediaType,
                    $"\"{name}\" is not a PDF file.");
            }
        }
    }

    /// <summary>The file name without any folder part, whichever separator the client used.</summary>
    public static string GetSafeFileName(IFormFile file) => file.FileName.Split('/', '\\')[^1].Trim();

    private static async Task<bool> HasPdfHeaderAsync(IFormFile file, CancellationToken cancellationToken)
    {
        var buffer = new byte[HeaderSearchLength];
        await using var stream = file.OpenReadStream();
        var read = await stream.ReadAtLeastAsync(buffer, buffer.Length, throwOnEndOfStream: false, cancellationToken);
        return buffer.AsSpan(0, read).IndexOf("%PDF-"u8) >= 0;
    }
}
