using System.Text;
using ChatAtlas.Core.Import;
using ChatAtlas.Core.Model;

namespace ChatAtlas.Core.Storage;

public sealed class ChatLoader(IChatParser? parser = null)
{
    private const int MaxTextSize = 128 * 1024 * 1024;
    private readonly IChatParser _parser = parser ?? new WhatsAppParser();

    public ChatArchive Open(string path, DateOrder order = DateOrder.Auto, CancellationToken token = default)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(path);
        token.ThrowIfCancellationRequested();
        string source = Path.GetFullPath(path);
        if (Directory.Exists(source))
        {
            var files = new DirectoryInfo(source).EnumerateFiles("*", Options(1))
                .Where(f => IsText(f.Name)).ToList();
            source = SelectTranscript(files, f => Path.GetRelativePath(source, f.FullName),
                f => f.OpenRead(), token).FullName;
        }

        if (!File.Exists(source)) throw new FileNotFoundException($"Не найден файл чата «{source}».");
        if (source.EndsWith(".zip", StringComparison.OrdinalIgnoreCase))
            return OpenZip(source, order, token);
        if (!IsText(source))
            throw new InvalidDataException("Выберите TXT, папку экспорта или ZIP-архив WhatsApp.");

        var transcript = new FileInfo(source);
        using var content = transcript.OpenRead();
        var chat = Read(content, transcript.Length, Title(transcript.Name, transcript.Directory!.Name), order, token);
        var names = ReferencedFiles(chat);
        if (names.Count == 0) return new(chat, source, order, new Dictionary<string, AttachmentFile>());

        // Only index names actually referenced in the chat. Skip symlinks, including folders.
        var candidates = new List<(string, AttachmentFile)>();
        foreach (var file in transcript.Directory.EnumerateFiles("*", Options(3)))
        {
            token.ThrowIfCancellationRequested();
            if (!names.Contains(file.Name) || file.FullName == source) continue;
            var relative = Path.GetRelativePath(transcript.DirectoryName!, file.FullName).Replace('\\', '/');
            candidates.Add((relative, new(file.Name, file.Length, () => file.FullName)));
        }
        return new(chat, source, order, MatchFiles(chat, candidates));
    }

    private ChatArchive OpenZip(string source, DateOrder order, CancellationToken token)
    {
        var storage = new ZipStorage(source);
        try
        {
            var entries = storage.Entries.Where(e => e.Name.Length != 0 && IsRelativeName(e.FullName)
                && !e.FullName.StartsWith("__MACOSX/", StringComparison.OrdinalIgnoreCase)
                && !e.Name.StartsWith("._", StringComparison.Ordinal)).ToList();
            var transcript = SelectTranscript(entries.Where(e => IsText(e.Name)).ToList(),
                e => e.FullName, e => e.Open(), token);
            string prefix = transcript.FullName[..^transcript.Name.Length];
            using var content = transcript.Open();
            var chat = Read(content, transcript.Length, Title(transcript.Name, Path.GetFileNameWithoutExtension(source)), order, token);
            var names = ReferencedFiles(chat);
            var files = entries.Where(e => e != transcript && names.Contains(e.Name)
                    && e.FullName.StartsWith(prefix, StringComparison.Ordinal))
                .Select(e => (e.FullName[prefix.Length..], new AttachmentFile(e.Name, e.Length, () => storage.Extract(e))));
            return new(chat, source, order, MatchFiles(chat, files), storage);
        }
        catch
        {
            storage.Dispose();
            throw;
        }
    }

    private Chat Read(Stream stream, long length, string title, DateOrder order, CancellationToken token)
    {
        if (length > MaxTextSize) throw new InvalidDataException("Размер текста чата превышает 128 МБ.");
        using var reader = new StreamReader(stream, new UTF8Encoding(false, true), true, 16384, leaveOpen: true);
        try { return _parser.Parse(reader, title, order, token); }
        catch (DecoderFallbackException error)
        {
            throw new InvalidDataException("Не удалось прочитать текст. Сохраните экспорт в UTF-8.", error);
        }
    }

    private static EnumerationOptions Options(int depth) => new()
    {
        RecurseSubdirectories = true,
        MaxRecursionDepth = depth,
        IgnoreInaccessible = true,
        AttributesToSkip = FileAttributes.ReparsePoint | FileAttributes.Hidden | FileAttributes.System
    };

    private static bool IsText(string name) => name.EndsWith(".txt", StringComparison.OrdinalIgnoreCase);
    private static string Title(string file, string container) =>
        file.ToLowerInvariant() is "_chat.txt" or "chat.txt" ? container : Path.GetFileNameWithoutExtension(file);

    private static T SelectTranscript<T>(List<T> candidates, Func<T, string> path, Func<T, Stream> open,
        CancellationToken token)
    {
        if (candidates.Count == 0) throw new InvalidDataException("В папке или архиве нет текстового экспорта WhatsApp.");
        if (candidates.Count == 1) return candidates[0];

        var preferred = candidates.Where(c => Path.GetFileName(path(c)).ToLowerInvariant() is
            "_chat.txt" or "chat.txt").ToList();
        if (preferred.Count == 1) return preferred[0];

        List<T> chats = [];
        foreach (var candidate in candidates)
        {
            token.ThrowIfCancellationRequested();
            using var stream = open(candidate);
            using var reader = new StreamReader(stream);
            Span<char> start = new char[1024];
            var count = reader.ReadBlock(start);
            if (WhatsAppParser.HasHeader(start[..count].ToString())) chats.Add(candidate);
            if (chats.Count > 1) break;
        }
        return chats.Count switch
        {
            1 => chats[0],
            0 => throw new InvalidDataException("В текстовых файлах не найдены сообщения WhatsApp."),
            _ => throw new InvalidDataException("Найдено несколько чатов. Откройте нужный TXT отдельно.")
        };
    }

    private static bool IsRelativeName(string name) =>
        !string.IsNullOrWhiteSpace(name) && name.IndexOfAny([':', '\0']) < 0
        && !name.Split('/', '\\').Any(s => s is "" or "." or "..");

    private static HashSet<string> ReferencedFiles(Chat chat) => chat.Messages
        .SelectMany(m => m.Attachments).Select(a => a.Name).OfType<string>()
        .Where(IsRelativeName).Select(n => Path.GetFileName(n.Replace('\\', '/')))
        .ToHashSet(StringComparer.OrdinalIgnoreCase);

    private static Dictionary<string, AttachmentFile> MatchFiles(Chat chat, IEnumerable<(string Path, AttachmentFile File)> files)
    {
        var byPath = new Dictionary<string, AttachmentFile>(StringComparer.OrdinalIgnoreCase);
        var byName = new Dictionary<string, AttachmentFile?>(StringComparer.OrdinalIgnoreCase);
        foreach (var (path, file) in files)
        {
            byPath.TryAdd(path.Replace('\\', '/'), file);
            if (!byName.TryAdd(file.Name, file)) byName[file.Name] = null;
        }
        var result = new Dictionary<string, AttachmentFile>(StringComparer.OrdinalIgnoreCase);
        foreach (var a in chat.Messages.SelectMany(m => m.Attachments))
        {
            if (a.Name is not { } name || !IsRelativeName(name)) continue;
            var normalized = name.Replace('\\', '/');
            var file = byPath.GetValueOrDefault(normalized) ?? byName.GetValueOrDefault(normalized);
            if (file is not null) result[name] = file;
        }
        return result;
    }
}
