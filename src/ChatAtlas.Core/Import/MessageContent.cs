using System.Text.RegularExpressions;
using ChatAtlas.Core.Model;

namespace ChatAtlas.Core.Import;

internal static partial class MessageContent
{
    // iOS places the file inside angle brackets, sometimes after a newline.
    // Android usually emits "IMG-...jpg (file attached)" on a separate line.
    [GeneratedRegex(@"(?:<|&lt;)\s*(?:прикреплено|attached|attachment)\s*:\s*(?<file>[^<>\n]{1,512}?)(?:>|&gt;)", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant)]
    private static partial Regex InlineAttachment();

    [GeneratedRegex(@"^(?<file>[^\n]{1,512}?)\s*\((?:file attached|файл добавлен|файл прикрепл[её]н|прикрепл[её]нный файл|прикреплено)\)[ \t]*$", RegexOptions.IgnoreCase | RegexOptions.Multiline | RegexOptions.CultureInvariant)]
    private static partial Regex AndroidAttachment();

    [GeneratedRegex(@"^(?:ОПЦИЯ|ВАРИАНТ|OPTION)\s*:\s*(.+?)\s*\((\d+)\s+[^()]+\)\s*$", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant)]
    private static partial Regex PollLine();

    [GeneratedRegex("""\bhttps?://[^\s<>"«»\x60]+""", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant)]
    private static partial Regex Url();

    public static ChatMessage Parse(int id, DateTime time, string? author, string body)
    {
        var attachments = new List<Attachment>();
        string AddAttachment(Match match)
        {
            var name = match.Groups["file"].Value.Trim();
            if (name.Length == 0) return match.Value;
            attachments.Add(Attachment.FromName(name));
            return "";
        }

        string original = body.Trim();
        string text = original;
        if (text.Contains('<') || text.Contains("&lt;", StringComparison.OrdinalIgnoreCase))
            text = InlineAttachment().Replace(text, AddAttachment).Trim();
        if (text.Contains(')'))
            text = AndroidAttachment().Replace(text, AddAttachment).Trim();

        int newline = text.IndexOf('\n');
        var omitted = OmittedMedia(newline is >= 0 and <= 60 ? text[..newline] : text);
        if (omitted is not null)
        {
            attachments.Add(new(omitted.Value, null));
            text = newline < 0 ? "" : text[(newline + 1)..].TrimStart();
        }

        bool deleted = text.TrimEnd('.').ToLowerInvariant() is
            "данное сообщение удалено" or "это сообщение удалено" or "вы удалили данное сообщение"
            or "вы удалили это сообщение" or "this message was deleted" or "you deleted this message";
        return new(id, time, author, text, attachments.Count > 0 ? attachments.AsReadOnly() : [],
            FindLinks(text), ReadPoll(text), deleted)
        { OriginalText = original };
    }

    private static MediaKind? OmittedMedia(string text) => text.Length > 60 ? null :
        text.Trim('<', '>', '.', ' ').ToLowerInvariant() switch
        {
            "изображение отсутствует" or "фото отсутствует" or "стикер отсутствует" or
                "image omitted" or "sticker omitted" or "gif omitted" => MediaKind.Photo,
            "видео отсутствует" or "видеофайл отсутствует" or "video omitted" => MediaKind.Video,
            "аудиофайл отсутствует" or "аудио отсутствует" or "голосовое сообщение отсутствует"
                or "audio omitted" or "voice message omitted" => MediaKind.Audio,
            "документ отсутствует" or "файл отсутствует" or "медиафайл отсутствует" or
                "медиафайлы отсутствуют" or "без медиафайлов" or "media omitted" or
                "document omitted" or "file omitted" or "вложение отсутствует" => MediaKind.File,
            _ => null
        };

    private static IReadOnlyList<string> FindLinks(string text)
    {
        if (!text.Contains("http", StringComparison.OrdinalIgnoreCase)) return [];
        List<string> links = [];
        foreach (Match match in Url().Matches(text))
        {
            var value = match.Value.TrimEnd('.', ',', ';', ':', '!', '?', '…', ']', '}', '\'', '”');
            if (value.EndsWith(')') && value.Count(c => c == ')') > value.Count(c => c == '('))
                value = value[..^1];
            if (Uri.TryCreate(value, UriKind.Absolute, out var uri)
                && uri.Scheme is "http" or "https" && uri.Host.Length > 0)
                links.Add(value);
        }
        return links;
    }

    private static Poll? ReadPoll(string text)
    {
        if (!text.StartsWith("ОПРОС:", StringComparison.OrdinalIgnoreCase)
            && !text.StartsWith("POLL:", StringComparison.OrdinalIgnoreCase)) return null;

        var lines = text[(text.IndexOf(':') + 1)..].Split('\n', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);
        List<PollOption> options = [];
        List<string> question = [];
        foreach (var line in lines)
        {
            var match = PollLine().Match(line);
            if (match.Success && int.TryParse(match.Groups[2].Value, out var votes))
                options.Add(new(match.Groups[1].Value, votes));
            else if (options.Count == 0)
                question.Add(line);
            else
                return null; // Preserve unrecognised polls as plain text.
        }
        return options.Count > 0 && question.Count > 0 ? new(string.Join("\n", question), options) : null;
    }
}
