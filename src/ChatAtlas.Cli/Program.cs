using System.Text;
using System.Text.Encodings.Web;
using System.Text.Json;
using System.Text.Json.Serialization;
using System.Text.Unicode;
using ChatAtlas.Core.Model;
using ChatAtlas.Core.Navigation;
using ChatAtlas.Core.Storage;

Console.OutputEncoding = new UTF8Encoding(false);
if (args.Length == 0 || args.Any(a => a is "--help" or "-h"))
{
    Console.WriteLine("""
        ChatAtlas | Просмотр экспорта WhatsApp
        ChatAtlas.Cli [команда] <путь> [параметры]

        summary         Сводка по чату
        messages        Сообщения, по умолчанию
        participants    Авторы и число их сообщений
        attachments     Вложения и их доступность

        --json                 Вывести результат в JSON
        --limit <число>        Ограничить число строк результата
        --save-state <JSON>    Сохранить сеанс для графического интерфейса
        """);
    Console.WriteLine(LaunchArguments.Help);
    Console.WriteLine("""

        ChatAtlas.Cli summary --demo csharp
        ChatAtlas.Cli messages --demo csharp --query await --date 2026-03-03
        ChatAtlas.Cli attachments --demo karelia --type photos --json
        """);
    return 0;
}

try
{
    var cli = ConsoleOptions.Parse(args);
    var state = LaunchArguments.Parse(cli.Shared);
    using var session = ChatSession.Open(state);
    if (cli.Shared.Contains("--go") && session.Navigator.Current?.Id != state.CurrentId)
        throw new ArgumentException("Указанного сообщения нет среди результатов.");
    if (cli.SavePath is not null)
        SessionStore.Save(cli.SavePath, session.Snapshot(state.FirstVisibleId, state.FirstVisibleTop));

    var view = new ConsoleView(session, cli);
    view.Print();
    return 0;
}
catch (Exception error) when (error is IOException or InvalidDataException or UnauthorizedAccessException
    or ArgumentException or NotSupportedException)
{
    Console.Error.WriteLine($"Ошибка. {error.Message}");
    return error is ArgumentException ? 2 : 1;
}

internal sealed record ConsoleOptions(string Command, bool Json, int Limit, string? SavePath, List<string> Shared)
{
    public static ConsoleOptions Parse(string[] args)
    {
        bool hasCommand = args[0] is "summary" or "messages" or "participants" or "attachments";
        string command = hasCommand ? args[0] : "messages";
        bool json = false;
        int limit = int.MaxValue;
        string? savePath = null;
        List<string> shared = [];
        for (int i = hasCommand ? 1 : 0; i < args.Length; i++)
        {
            switch (args[i])
            {
                case "--json": json = true; break;
                case "--limit":
                    if (++i == args.Length || !int.TryParse(args[i], out limit) || limit < 1)
                        throw new ArgumentException("После --limit укажите положительное целое число.");
                    break;
                case "--save-state":
                    if (++i == args.Length || args[i].StartsWith("--", StringComparison.Ordinal))
                        throw new ArgumentException("После --save-state укажите путь к JSON.");
                    savePath = args[i];
                    break;
                default: shared.Add(args[i]); break;
            }
        }
        if (shared.Count == 0) throw new ArgumentException("Укажите чат или --demo. Справка открывается с --help.");
        return new(command, json, limit, savePath, shared);
    }
}

internal sealed class ConsoleView(ChatSession session, ConsoleOptions options)
{
    private static readonly JsonSerializerOptions JsonOptions = new(JsonSerializerDefaults.Web)
    {
        WriteIndented = true,
        Encoder = JavaScriptEncoder.Create(UnicodeRanges.All),
        Converters = { new JsonStringEnumConverter() }
    };

    private readonly ChatNavigator _nav = session.Navigator;
    private readonly ChatArchive _archive = session.Archive;

    public void Print()
    {
        var items = _nav.Results;
        switch (options.Command)
        {
            case "summary":
                PrintSummary();
                break;
            case "participants":
                var authors = items.Where(m => m.Author is not null)
                    .GroupBy(m => m.Author!, StringComparer.OrdinalIgnoreCase)
                    .Select(g => new Participant(g.Key, g.Count(), g.Min(m => m.SentAt), g.Max(m => m.SentAt)))
                    .OrderByDescending(p => p.MessageCount).ThenBy(p => p.Name, StringComparer.OrdinalIgnoreCase);
                PrintRows(authors, p => $"{p.MessageCount,6}  {p.Name}  ({p.FirstSeen:dd.MM.yyyy} – {p.LastSeen:dd.MM.yyyy})");
                break;
            case "attachments":
                var files = items.SelectMany(m => m.Attachments.Select(a => new
                {
                    m.Id,
                    m.SentAt,
                    m.Author,
                    a.Kind,
                    a.Name,
                    Size = _archive.Find(a)?.Size
                }));
                PrintRows(files, f => $"#{f.Id}  {f.Kind}  {f.Name ?? "без имени"}  " +
                    (f.Size is long size ? $"{size} Б" : "нет файла"));
                break;
            default:
                int skip = options.Shared.Contains("--go") ? Math.Max(0, _nav.Position) : 0;
                PrintRows(items.Skip(skip), FormatMessage);
                break;
        }
    }

    private void PrintSummary()
    {
        var chat = _nav.Chat;
        var media = _nav.Results.SelectMany(m => m.Attachments).ToList();
        var summary = new
        {
            chat.Title,
            Total = chat.Messages.Count,
            Matched = _nav.Results.Count,
            Participants = chat.Participants.Count,
            From = chat.Days[0],
            To = chat.Days[^1],
            Days = chat.Days.Count,
            CurrentId = _nav.Current?.Id,
            Attachments = media.Count,
            Available = media.Count(a => _archive.Find(a) != null),
            Links = _nav.Results.Sum(m => m.Links.Count),
            Polls = _nav.Results.Count(m => m.Poll is not null),
            Events = _nav.Results.Count(m => m.IsSystem),
            Starred = _nav.Starred.Count
        };
        if (options.Json) WriteJson(summary);
        else Console.WriteLine($"""
            {summary.Title}
            {summary.From:dd.MM.yyyy} – {summary.To:dd.MM.yyyy}  ·  Дней с сообщениями — {summary.Days}
            Записей — {summary.Total}  ·  Участников — {summary.Participants}  ·  Закладок — {summary.Starred}
            Найдено — {summary.Matched}  ·  Служебных событий — {summary.Events}
            Вложений — {summary.Attachments}  ·  Доступно — {summary.Available}
            Ссылок — {summary.Links}  ·  Опросов — {summary.Polls}
            """);
    }

    private string FormatMessage(ChatMessage message)
    {
        var lines = message.Attachments.Select(a =>
            $"[{a.Kind} · {a.Name ?? "без имени"}{(_archive.Find(a) == null ? " · нет файла" : "")}]");
        var text = string.Join('\n', lines.Append(message.Text)).Trim();
        return $"#{message.Id} [{message.SentAt:dd.MM.yyyy HH:mm:ss}] {message.Author ?? "Событие"}\n{text}\n";
    }

    private void PrintRows<T>(IEnumerable<T> rows, Func<T, string> format)
    {
        var output = rows.Take(options.Limit);
        if (options.Json) WriteJson(output);
        else
        {
            bool any = false;
            foreach (var row in output)
            {
                Console.WriteLine(format(row));
                any = true;
            }
            if (!any) Console.WriteLine("Ничего не найдено.");
        }
    }

    private static void WriteJson<T>(T value)
    {
        JsonSerializer.Serialize(Console.OpenStandardOutput(), value, JsonOptions);
        Console.WriteLine();
    }
}
