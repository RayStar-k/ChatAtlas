using System.Globalization;
using System.Text;
using System.Text.RegularExpressions;
using ChatAtlas.Core.Model;

namespace ChatAtlas.Core.Import;

public enum DateOrder { Auto, DayFirst, MonthFirst }

public interface IChatParser
{
    Chat Parse(TextReader reader, string title, DateOrder dateOrder = DateOrder.Auto,
        CancellationToken cancellationToken = default);
}

/// <summary>Reads bracketed iOS and dash-separated Android WhatsApp exports.</summary>
public sealed partial class WhatsAppParser : IChatParser
{
    [GeneratedRegex(@"^\s*(\[)?([0-9]{1,2}|[0-9]{4})([./-])([0-9]{1,2})[./-]([0-9]{2}|[0-9]{4}),?\s+([0-9]{1,2}):([0-9]{2})(?::([0-9]{2}))?(?:\s*([ap])\.?m\.?)?\s*(\]|\s[-–—])\s*", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant)]
    private static partial Regex Header();

    [GeneratedRegex(@"[\u200e\u200f\u202a-\u202e\u2066-\u2069\ufeff]")]
    private static partial Regex DirectionMarks();

    [GeneratedRegex(@"^(?:группа создана|создана группа|group created|group subject|вы изменили|вы создали|пропущенный|you changed|you created|продолжительность|звонок завершен)\b", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant)]
    private static partial Regex ServicePrefix();

    public Chat Parse(TextReader reader, string title = "Чат WhatsApp", DateOrder dateOrder = DateOrder.Auto,
        CancellationToken cancellationToken = default)
    {
        List<ChatMessage> messages = [];
        var body = new StringBuilder();
        DateTime? timestamp = null;
        string? author = null;
        string? group = null;
        int lineNumber = 0;
        var dates = new ExportDates(dateOrder);

        void Finish()
        {
            if (timestamp is not null)
                messages.Add(MessageContent.Parse(messages.Count + 1, timestamp.Value, author, body.ToString()));
            body.Clear();
        }

        while (reader.ReadLine() is { } input)
        {
            cancellationToken.ThrowIfCancellationRequested();
            lineNumber++;
            var line = Clean(input);
            var match = Header().Match(line);
            if (!match.Success || (match.Groups[1].Success != (match.Groups[10].Value == "]")))
            {
                if (timestamp.HasValue) body.Append('\n').Append(line);
                continue;
            }

            Finish();
            timestamp = ParseTime(match, dates.Resolve(match, messages), lineNumber);
            var content = line[match.Length..];
            int colon = content.IndexOf(':');
            author = null;
            if (colon is > 0 and <= 160 && (colon + 1 == content.Length || char.IsWhiteSpace(content[colon + 1]))
                && !ServicePrefix().IsMatch(content))
            {
                var sender = content[..colon].Trim().Replace('\u2011', '-').Replace('\u2010', '-');
                var rest = content[(colon + 1)..].TrimStart();
                if (IsEncryptionNotice(rest))
                    group ??= sender;
                else
                    author = sender;
                content = rest;
            }
            body.Append(content);
        }

        Finish();
        return new Chat(string.IsNullOrWhiteSpace(group) ? title : group, messages);
    }

    internal static bool HasHeader(string text) => text.Split('\n').Any(line => Header().IsMatch(Clean(line)));

    private static string Clean(string line) =>
        DirectionMarks().Replace(line, "").Replace('\u00a0', ' ').Replace('\u202f', ' ');

    private static bool IsEncryptionNotice(string text) =>
        text.StartsWith("Сообщения и звонки защищены", StringComparison.OrdinalIgnoreCase)
        || text.StartsWith("Messages and calls are end-to-end encrypted", StringComparison.OrdinalIgnoreCase)
        || text.StartsWith("Messages to this chat and calls are now secured", StringComparison.OrdinalIgnoreCase);

    // The first unambiguous date may occur thousands of lines into the conversation.
    // Keep only indices of ambiguous dates and correct them once, without re-reading the file.
    private sealed class ExportDates(DateOrder order)
    {
        private readonly List<int> _ambiguous = [];
        private DateOrder _guess;

        public DateOrder Resolve(Match match, List<ChatMessage> parsed)
        {
            if (order != DateOrder.Auto || match.Groups[2].Length == 4) return order;
            if (Number(match, 2) > 12) order = DateOrder.DayFirst;
            else if (Number(match, 4) > 12) order = DateOrder.MonthFirst;
            else
            {
                if (_ambiguous.Count == 0)
                    _guess = match.Groups[3].Value == "/" && match.Groups[9].Success
                        ? DateOrder.MonthFirst : DateOrder.DayFirst;
                _ambiguous.Add(parsed.Count);
                return _guess;
            }

            if (order != _guess)
            {
                foreach (var index in _ambiguous)
                {
                    var time = parsed[index].SentAt;
                    parsed[index] = parsed[index] with
                    {
                        SentAt = new DateTime(time.Year, time.Day, time.Month) + time.TimeOfDay
                    };
                }
            }
            _ambiguous.Clear();
            return order;
        }
    }

    private static int Number(Match match, int index) => match.Groups[index].Success
        ? int.Parse(match.Groups[index].ValueSpan, CultureInfo.InvariantCulture) : 0;

    private static DateTime ParseTime(Match match, DateOrder order, int line)
    {
        int first = Number(match, 2), second = Number(match, 4), last = Number(match, 5);
        var (year, month, day) = match.Groups[2].Length == 4
            ? (first, second, last)
            : order == DateOrder.MonthFirst ? (last, first, second) : (last, second, first);
        if (year < 100) year += 2000;
        int hour = Number(match, 6);
        if (match.Groups[9].Success)
        {
            if (hour is < 1 or > 12) throw new InvalidDataException($"Некорректное время в строке {line}.");
            hour = hour % 12 + (match.Groups[9].Value is "p" or "P" ? 12 : 0);
        }

        try
        {
            return new DateTime(year, month, day, hour, Number(match, 7), Number(match, 8), DateTimeKind.Unspecified);
        }
        catch (ArgumentOutOfRangeException error)
        {
            throw new InvalidDataException($"Некорректная дата или время в строке {line}. Проверьте порядок дня и месяца.", error);
        }
    }
}
