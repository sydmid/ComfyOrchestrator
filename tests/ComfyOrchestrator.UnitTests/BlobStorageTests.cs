using System.Text;
using ComfyOrchestrator.Application.Abstractions.Storage;
using ComfyOrchestrator.Application.Options;
using ComfyOrchestrator.Infrastructure.Storage;
using Microsoft.Extensions.Options;
using Shouldly;
using Xunit;

namespace ComfyOrchestrator.UnitTests;

[Trait("Category", "Unit")]
public sealed class BlobStorageTests : IDisposable
{
    private readonly string _tempRoot = Path.Combine(Path.GetTempPath(), $"comfy_blob_test_{Guid.NewGuid():N}");

    [Theory]
    [InlineData(@"assets\ab\file.png", "assets/ab/file.png")]
    [InlineData(@"/clips//2026\12/id/clip.mp4", "clips/2026/12/id/clip.mp4")]
    [InlineData("  reels/abc/silent_reel.mp4  ", "reels/abc/silent_reel.mp4")]
    public void BlobKeys_Normalize_Produces_Canonical_ForwardSlash_Keys(string input, string expected)
    {
        BlobKeys.Normalize(input).ShouldBe(expected);
    }

    [Theory]
    [InlineData("")]
    [InlineData("   ")]
    [InlineData("../escape.txt")]
    [InlineData("clips/../secret.db")]
    [InlineData("/")]
    public void BlobKeys_Normalize_Rejects_Invalid_Or_Traversal_Keys(string input)
    {
        Should.Throw<ArgumentException>(() => BlobKeys.Normalize(input));
    }

    [Fact]
    public async Task LocalBlobStorage_Supports_Put_RangeReads_List_And_DeletePrefix()
    {
        var ct = TestContext.Current.CancellationToken;
        var opts = Options.Create(new StorageOptions { Provider = "Local", MediaRoot = _tempRoot });
        var storage = new LocalBlobStorage(opts);

        var payload = Encoding.UTF8.GetBytes("0123456789ABCDEF");
        await using (var ms = new MemoryStream(payload))
            await storage.PutAsync(@"clips\2026\12\t1\data.bin", ms, "application/octet-stream", ct);

        (await storage.ExistsAsync("clips/2026/12/t1/data.bin", ct)).ShouldBeTrue();

        var meta = await storage.GetMetadataAsync("clips/2026/12/t1/data.bin", ct);
        meta.ShouldNotBeNull();
        meta.ContentLength.ShouldBe(16);

        // Explicit range 4..7 => "4567"
        var r1 = await storage.GetRangeAsync("clips/2026/12/t1/data.bin", 4, 7, ct);
        await using (r1.Stream)
        {
            r1.IsPartial.ShouldBeTrue();
            r1.RangeStart.ShouldBe(4);
            r1.RangeEnd.ShouldBe(7);
            r1.ContentLength.ShouldBe(4);
            r1.TotalLength.ShouldBe(16);
            using var sr = new StreamReader(r1.Stream);
            (await sr.ReadToEndAsync(ct)).ShouldBe("4567");
        }

        // Open-ended range 12.. => "CDEF"
        var r2 = await storage.GetRangeAsync("clips/2026/12/t1/data.bin", 12, null, ct);
        await using (r2.Stream)
        {
            r2.RangeStart.ShouldBe(12);
            r2.RangeEnd.ShouldBe(15);
            using var sr = new StreamReader(r2.Stream);
            (await sr.ReadToEndAsync(ct)).ShouldBe("CDEF");
        }

        // Suffix range last 3 bytes => "DEF"
        var r3 = await storage.GetRangeAsync("clips/2026/12/t1/data.bin", null, 3, ct);
        await using (r3.Stream)
        {
            r3.RangeStart.ShouldBe(13);
            r3.RangeEnd.ShouldBe(15);
            using var sr = new StreamReader(r3.Stream);
            (await sr.ReadToEndAsync(ct)).ShouldBe("DEF");
        }

        // Zero-copy materialize
        await using (var lease = await storage.MaterializeToTempFileAsync("clips/2026/12/t1/data.bin", ct))
        {
            File.Exists(lease.FilePath).ShouldBeTrue();
        }
        // Still exists after dispose on LocalBlobStorage
        (await storage.ExistsAsync("clips/2026/12/t1/data.bin", ct)).ShouldBeTrue();

        var listed = await storage.ListAsync("clips/2026/", ct);
        listed.Count.ShouldBe(1);
        listed[0].Key.ShouldBe("clips/2026/12/t1/data.bin");

        await storage.DeletePrefixAsync("clips/2026/12/t1/", ct);
        (await storage.ExistsAsync("clips/2026/12/t1/data.bin", ct)).ShouldBeFalse();
    }

    public void Dispose()
    {
        try { if (Directory.Exists(_tempRoot)) Directory.Delete(_tempRoot, recursive: true); } catch { /* ignore */ }
    }
}
