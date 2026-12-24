using TrainArena.Data;
using TrainArena.Images;

namespace TrainArena.Tests;

public class QuestionImageStoreTests
{
    [Fact]
    public async Task SaveAsync_WritesUnderUploadsAndReturnsPublicPath()
    {
        var root = Path.Combine(Path.GetTempPath(), $"ta-img-{Guid.NewGuid():N}");
        Directory.CreateDirectory(root);
        try
        {
            var store = new QuestionImageStore(root, maxBytes: 1024 * 1024);
            await using var stream = new MemoryStream(Png1x1());

            var path = await store.SaveAsync(stream);

            Assert.StartsWith("/uploads/", path);
            Assert.EndsWith(".png", path);
            Assert.True(File.Exists(Path.Combine(root, "wwwroot", path.TrimStart('/').Replace('/', Path.DirectorySeparatorChar))));
        }
        finally
        {
            Directory.Delete(root, recursive: true);
        }
    }

    [Fact]
    public async Task SaveAsync_RejectsOversizedFile()
    {
        var root = Path.Combine(Path.GetTempPath(), $"ta-img-{Guid.NewGuid():N}");
        Directory.CreateDirectory(root);
        try
        {
            var store = new QuestionImageStore(root, maxBytes: 16);
            await using var stream = new MemoryStream(new byte[32]);

            await Assert.ThrowsAsync<ImageRejectedException>(() =>
                store.SaveAsync(stream));
        }
        finally
        {
            Directory.Delete(root, recursive: true);
        }
    }

    [Fact]
    public async Task SaveAsync_RejectsFileThatIsNoImage()
    {
        var root = Path.Combine(Path.GetTempPath(), $"ta-img-{Guid.NewGuid():N}");
        Directory.CreateDirectory(root);
        try
        {
            var store = new QuestionImageStore(root, maxBytes: 1024);
            await using var stream = new MemoryStream("<html></html>"u8.ToArray());

            await Assert.ThrowsAsync<ImageRejectedException>(() =>
                store.SaveAsync(stream));
        }
        finally
        {
            Directory.Delete(root, recursive: true);
        }
    }

    [Theory]
    [InlineData(new byte[] { 0xFF, 0xD8, 0xFF, 0xE0 }, ".jpg")]
    [InlineData(new byte[] { 0x47, 0x49, 0x46, 0x38, 0x39, 0x61 }, ".gif")]
    [InlineData(new byte[] { 0x52, 0x49, 0x46, 0x46, 1, 0, 0, 0, 0x57, 0x45, 0x42, 0x50 }, ".webp")]
    [InlineData(new byte[] { 0x52, 0x49, 0x46, 0x46, 1, 0, 0, 0, 0x57, 0x41, 0x56, 0x45 }, null)] // WAV
    [InlineData(new byte[] { 0xFF, 0xD8 }, null)]
    [InlineData(new byte[0], null)]
    public void Detect_ReadsFormatFromFirstBytes(byte[] bytes, string? extension) =>
        Assert.Equal(extension, ImageFormat.Detect(bytes)?.Extension);

    [Fact]
    public void TryRead_OldFileWithOtherExtension_IsReadByContent()
    {
        var root = Path.Combine(Path.GetTempPath(), $"ta-img-{Guid.NewGuid():N}");
        var store = new QuestionImageStore(root);
        Directory.CreateDirectory(store.UploadsPhysicalPath);
        try
        {
            File.WriteAllBytes(Path.Combine(store.UploadsPhysicalPath, "alt.jfif"), [0xFF, 0xD8, 0xFF, 0xE0]);
            File.WriteAllText(Path.Combine(store.UploadsPhysicalPath, "alt.html"), "<html></html>");

            var image = store.TryRead("/uploads/alt.jfif");
            Assert.Equal("alt.jpg", image?.FileName);
            Assert.Equal("image/jpeg", image?.ContentType);
            Assert.Null(store.TryRead("/uploads/alt.html"));
        }
        finally
        {
            Directory.Delete(root, recursive: true);
        }
    }

    [Fact]
    public async Task Uploads_AreServedWithoutScriptRights()
    {
        await using var factory = new TrainArenaWebAppFactory();
        var store = (QuestionImageStore)factory.Services.GetService(typeof(QuestionImageStore))!;
        await using var stream = new MemoryStream(Png1x1());
        var path = await store.SaveAsync(stream);
        try
        {
            var res = await factory.CreateClient().GetAsync(path);
            Assert.Equal("image/png", res.Content.Headers.ContentType?.MediaType);
            Assert.Equal("nosniff", Assert.Single(res.Headers.GetValues("X-Content-Type-Options")));
            Assert.Contains("sandbox", Assert.Single(res.Headers.GetValues("Content-Security-Policy")), StringComparison.Ordinal);
        }
        finally
        {
            store.TryDelete(path);
        }
    }

    private static byte[] Png1x1() =>
    [
        0x89, 0x50, 0x4E, 0x47, 0x0D, 0x0A, 0x1A, 0x0A,
        0x00, 0x00, 0x00, 0x0D, 0x49, 0x48, 0x44, 0x52,
        0x00, 0x00, 0x00, 0x01, 0x00, 0x00, 0x00, 0x01,
        0x08, 0x02, 0x00, 0x00, 0x00, 0x90, 0x77, 0x53,
        0xDE, 0x00, 0x00, 0x00, 0x0C, 0x49, 0x44, 0x41,
        0x54, 0x08, 0xD7, 0x63, 0xF8, 0xCF, 0xC0, 0x00,
        0x00, 0x00, 0x03, 0x00, 0x01, 0x00, 0x05, 0xFE,
        0xD4, 0xEF, 0x00, 0x00, 0x00, 0x00, 0x49, 0x45,
        0x4E, 0x44, 0xAE, 0x42, 0x60, 0x82
    ];
}
