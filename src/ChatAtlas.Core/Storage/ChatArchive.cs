using ChatAtlas.Core.Import;
using ChatAtlas.Core.Model;

namespace ChatAtlas.Core.Storage;

/// <summary>A transcript and the files that could be matched to its attachments.</summary>
public sealed class ChatArchive : IDisposable
{
    private readonly IDisposable? _storage;
    private readonly IReadOnlyDictionary<string, AttachmentFile> _files;

    public Chat Chat { get; }
    public string Source { get; }
    public DateOrder DateOrder { get; }

    internal ChatArchive(Chat chat, string source, DateOrder dateOrder,
        IReadOnlyDictionary<string, AttachmentFile> files, IDisposable? storage = null)
    {
        Chat = chat;
        Source = source;
        DateOrder = dateOrder;
        _files = files;
        _storage = storage;
    }

    public AttachmentFile? Find(Attachment attachment) =>
        attachment.Name is { } name ? _files.GetValueOrDefault(name) : null;

    public void Dispose() => _storage?.Dispose();
}

/// <summary>ZIP files are extracted on first access, and only while the archive is open.</summary>
public sealed class AttachmentFile
{
    private readonly Func<string> _getPath;
    public string Name { get; }
    public long Size { get; }

    internal AttachmentFile(string name, long size, Func<string> getPath)
    {
        Name = name;
        Size = size;
        _getPath = getPath;
    }

    public string GetPath() => _getPath();
    public FileStream OpenRead() => File.OpenRead(GetPath());
}
