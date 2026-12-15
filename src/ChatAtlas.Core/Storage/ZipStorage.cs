using System.IO.Compression;

namespace ChatAtlas.Core.Storage;

/// <summary>Never use an archive member's name as a destination path.</summary>
internal sealed class ZipStorage(string path) : IDisposable
{
    private readonly Lock _gate = new();
    private readonly ZipArchive _zip = ZipFile.OpenRead(path);
    private readonly Dictionary<ZipArchiveEntry, string> _cache = [];
    private DirectoryInfo? _temp;
    private bool _disposed;

    public IReadOnlyList<ZipArchiveEntry> Entries => _zip.Entries;

    public string Extract(ZipArchiveEntry entry)
    {
        lock (_gate)
        {
            ObjectDisposedException.ThrowIf(_disposed, this);
            if (_cache.TryGetValue(entry, out var cached)) return cached;
            if (entry.Length > 512L * 1024 * 1024)
                throw new InvalidDataException("Вложение больше 512 МБ. Распакуйте ZIP и откройте папку чата.");

            _temp ??= Directory.CreateTempSubdirectory("ChatAtlas-");
            string ext = Path.GetExtension(entry.Name);
            if (ext.Length > 12 || !ext.Skip(1).All(char.IsAsciiLetterOrDigit)) ext = ".bin";
            var target = Path.Combine(_temp.FullName, Guid.NewGuid().ToString("N") + ext);
            try
            {
                using var input = entry.Open();
                using var output = new FileStream(target, FileMode.CreateNew, FileAccess.Write);
                byte[] buffer = new byte[81920];
                while (input.Read(buffer) is > 0 and var read)
                {
                    if (output.Length + read > entry.Length)
                        throw new InvalidDataException("Некорректный размер вложения в ZIP.");
                    output.Write(buffer, 0, read);
                }
                if (output.Length != entry.Length)
                    throw new InvalidDataException("Неполное вложение в ZIP.");
                _cache.Add(entry, target);
                return target;
            }
            catch
            {
                File.Delete(target);
                throw;
            }
        }
    }

    public void Dispose()
    {
        lock (_gate)
        {
            if (_disposed) return;
            _disposed = true;
            _zip.Dispose();
            try { _temp?.Delete(recursive: true); }
            catch (IOException) { /* Another application may still hold the preview open. */ }
            catch (UnauthorizedAccessException) { }
        }
    }
}
