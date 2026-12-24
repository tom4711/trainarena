namespace TrainArena.Images;

/// <summary>
/// Stores optional question images under wwwroot/uploads.
/// </summary>
public sealed class QuestionImageStore
{
    public const long DefaultMaxBytes = 2 * 1024 * 1024;
    public const string NotAnImageMessage = "Nur Bilder (JPEG, PNG, WebP, GIF) erlaubt.";

    private readonly string _contentRoot;
    private readonly long _maxBytes;

    public QuestionImageStore(string contentRoot, long maxBytes = DefaultMaxBytes)
    {
        _contentRoot = contentRoot;
        _maxBytes = maxBytes;
    }

    public string UploadsPhysicalPath => Path.Combine(_contentRoot, "wwwroot", "uploads");

    /// <summary>Stores the image and returns its public path; the file extension follows from the content.</summary>
    public async Task<string> SaveAsync(Stream content, CancellationToken ct = default)
    {
        var bytes = await ReadLimitedAsync(content, ct);
        var format = ImageFormat.Detect(bytes)
            ?? throw new ImageRejectedException(NotAnImageMessage);

        Directory.CreateDirectory(UploadsPhysicalPath);
        var storedName = $"{Guid.NewGuid():N}{format.Extension}";
        // Not cancelled, or half a file would stay behind.
        await File.WriteAllBytesAsync(Path.Combine(UploadsPhysicalPath, storedName), bytes, CancellationToken.None);
        return "/uploads/" + storedName;
    }

    private async Task<byte[]> ReadLimitedAsync(Stream content, CancellationToken ct)
    {
        using var result = new MemoryStream();
        var buffer = new byte[81920];
        int read;
        while ((read = await content.ReadAsync(buffer, ct)) > 0)
        {
            if (result.Length + read > _maxBytes)
            {
                throw new ImageRejectedException($"Bild zu groß (max. {_maxBytes / (1024 * 1024)} MB).");
            }

            result.Write(buffer, 0, read);
        }

        return result.ToArray();
    }

    /// <summary>
    /// Read a stored image back (export, duplicate). Null when the file is gone or not an image.
    /// Older versions kept the uploaded extension (e.g. .jfif), so the content decides here too.
    /// </summary>
    public StoredImage? TryRead(string? publicPath)
    {
        var physical = PhysicalPathFor(publicPath);
        if (physical is null || !File.Exists(physical))
        {
            return null;
        }

        var bytes = File.ReadAllBytes(physical);
        var format = ImageFormat.Detect(bytes);
        return format is null
            ? null
            : new StoredImage(Path.GetFileNameWithoutExtension(physical) + format.Extension, format.ContentType, bytes);
    }

    private string? PhysicalPathFor(string? publicPath)
    {
        if (string.IsNullOrWhiteSpace(publicPath) || !publicPath.StartsWith("/uploads/", StringComparison.OrdinalIgnoreCase))
        {
            return null;
        }

        var name = Path.GetFileName(publicPath);
        return string.IsNullOrWhiteSpace(name) ? null : Path.Combine(UploadsPhysicalPath, name);
    }

    public void TryDelete(string? publicPath)
    {
        if (string.IsNullOrWhiteSpace(publicPath) || !publicPath.StartsWith("/uploads/", StringComparison.OrdinalIgnoreCase))
        {
            return;
        }

        var name = Path.GetFileName(publicPath);
        if (string.IsNullOrWhiteSpace(name))
        {
            return;
        }

        var physical = Path.Combine(UploadsPhysicalPath, name);
        try
        {
            if (File.Exists(physical))
            {
                File.Delete(physical);
            }
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            // Best effort: a leftover file is harmless, failing the (already saved) request is not.
        }
    }
}

/// <summary>An image read back from the store.</summary>
public sealed record StoredImage(string FileName, string ContentType, byte[] Bytes);

/// <summary>The uploaded file is not an allowed image or too large; the message is shown to the host.</summary>
public sealed class ImageRejectedException(string message) : Exception(message);
