using System.Security.Cryptography;
using ChipDocs.Api.Storage;

namespace ChipDocs.Tests;

/// <summary>Plain file-system tests; these don't need Docker.</summary>
public sealed class LocalFileStoreTests : IDisposable
{
    private readonly string _root =
        Path.Combine(Path.GetTempPath(), "chipdocs-store-" + Guid.NewGuid().ToString("N"));

    [Fact]
    public async Task Identical_content_is_stored_once_under_its_hash()
    {
        var store = new LocalFileStore(_root);
        var bytes = "%PDF-1.7 pretend datasheet"u8.ToArray();

        var first = await store.SaveAsync(new MemoryStream(bytes), ".PDF");
        var second = await store.SaveAsync(new MemoryStream(bytes), "pdf");

        Assert.Equal(first, second);
        Assert.Equal(Convert.ToHexStringLower(SHA256.HashData(bytes)), first.Sha256);
        Assert.Equal(bytes.Length, first.SizeBytes);
        Assert.Equal($"{first.Sha256[..2]}/{first.Sha256}.pdf", first.StoragePath);
        Assert.Single(Directory.GetFiles(_root, "*", SearchOption.AllDirectories));

        await using var read = await store.OpenReadAsync(first.StoragePath);
        using var copy = new MemoryStream();
        await read.CopyToAsync(copy);
        Assert.Equal(bytes, copy.ToArray());
    }

    [Fact]
    public async Task Odd_extensions_fall_back_to_bin()
    {
        var store = new LocalFileStore(_root);

        var stored = await store.SaveAsync(new MemoryStream([1, 2, 3]), "../../evil");

        Assert.EndsWith(".bin", stored.StoragePath);
    }

    [Fact]
    public async Task Paths_outside_the_store_are_refused()
    {
        var store = new LocalFileStore(_root);

        await Assert.ThrowsAsync<ArgumentException>(() => store.OpenReadAsync("../outside.txt"));
    }

    public void Dispose()
    {
        if (Directory.Exists(_root))
        {
            Directory.Delete(_root, recursive: true);
        }
    }
}
