using System.Security.Cryptography;
using ChipDocs.Core;

namespace ChipDocs.Api.Storage;

/// <summary>
/// Stores files on the API server's disk, named by SHA-256: <c>{root}/ab/abcdef….pdf</c>.
/// Identical uploads end up as one file. Replace with a blob-storage <see cref="IFileStore"/> later.
/// </summary>
public sealed class LocalFileStore : IFileStore
{
    private const int BufferSize = 81920;
    private readonly string _root;

    public LocalFileStore(string rootPath)
    {
        _root = Path.GetFullPath(rootPath);
        Directory.CreateDirectory(_root);
    }

    public async Task<StoredFile> SaveAsync(Stream content, string fileExtension, CancellationToken ct = default)
    {
        var tempPath = Path.Combine(_root, $".upload-{Guid.NewGuid():N}.tmp");
        try
        {
            string sha256;
            long size;

            await using (var file = new FileStream(
                             tempPath, FileMode.CreateNew, FileAccess.Write, FileShare.None, BufferSize, useAsync: true))
            using (var hash = IncrementalHash.CreateHash(HashAlgorithmName.SHA256))
            {
                var buffer = new byte[BufferSize];
                int read;
                while ((read = await content.ReadAsync(buffer, ct)) > 0)
                {
                    hash.AppendData(buffer, 0, read);
                    await file.WriteAsync(buffer.AsMemory(0, read), ct);
                }

                size = file.Length;
                sha256 = Convert.ToHexStringLower(hash.GetHashAndReset());
            }

            var storagePath = $"{sha256[..2]}/{sha256}{NormalizeExtension(fileExtension)}";
            var finalPath = Resolve(storagePath);
            Directory.CreateDirectory(Path.GetDirectoryName(finalPath)!);

            try
            {
                File.Move(tempPath, finalPath);
            }
            catch (IOException) when (File.Exists(finalPath))
            {
                // Same content is already stored (possibly by a concurrent upload).
            }

            return new StoredFile(storagePath, sha256, size);
        }
        finally
        {
            if (File.Exists(tempPath))
            {
                File.Delete(tempPath);
            }
        }
    }

    public Task<Stream> OpenReadAsync(string storagePath, CancellationToken ct = default)
    {
        Stream stream = new FileStream(
            Resolve(storagePath), FileMode.Open, FileAccess.Read, FileShare.Read, BufferSize, useAsync: true);
        return Task.FromResult(stream);
    }

    public Task DeleteAsync(string storagePath, CancellationToken ct = default)
    {
        File.Delete(Resolve(storagePath));
        return Task.CompletedTask;
    }

    /// <summary>Maps a stored path to disk, refusing anything that escapes the root folder.</summary>
    private string Resolve(string storagePath)
    {
        var fullPath = Path.GetFullPath(Path.Combine(_root, storagePath));
        var rootWithSeparator = _root.EndsWith(Path.DirectorySeparatorChar) ? _root : _root + Path.DirectorySeparatorChar;
        if (!fullPath.StartsWith(rootWithSeparator, StringComparison.OrdinalIgnoreCase))
        {
            throw new ArgumentException($"'{storagePath}' is outside the file store.", nameof(storagePath));
        }

        return fullPath;
    }

    private static string NormalizeExtension(string extension)
    {
        var ext = extension.Trim().TrimStart('.').ToLowerInvariant();
        return ext.Length is > 0 and <= 10 && ext.All(char.IsAsciiLetterOrDigit) ? "." + ext : ".bin";
    }
}
