using System.Globalization;
using ChatAtlas.Core.Import;
using ChatAtlas.Core.Model;
using ChatAtlas.Core.Storage;

namespace ChatAtlas.Core.Navigation;

/// <summary>Shared command line for the desktop viewer and the console client.</summary>
public static class LaunchArguments
{
    public const string Help = """
        <путь>              TXT, папка экспорта, ZIP или состояние JSON
        --demo <пример>     karelia, csharp или studio
        --state <JSON>      Восстановить сеанс из файла
        --query <текст>     Искать в переписке, именах и вложениях
        --author <имя>      Оставить сообщения одного автора
        --type <раздел>     all, photos, videos, audio, files, links,
                            polls, events, deleted, starred
        --date ГГГГ-ММ-ДД   Выбрать день
        --month ГГГГ-ММ     Выбрать месяц
        --from / --to       Границы периода в формате ГГГГ-ММ-ДД
        --go <номер>        Перейти к номеру сообщения в экспорте
        --self <имя>        Отображать автора справа
        --order dmy|mdy     Порядок дня и месяца (обычно автоматически)
        """;

    public static string Sample(string name) => Path.Combine(AppContext.BaseDirectory, "samples", name switch
    {
        "karelia" => Path.Combine("Karelia", "_chat.txt"),
        "csharp" => "demo_chat1.txt",
        "studio" => Path.Combine("Studio", "Студия Маяк.txt"),
        _ => throw new ArgumentException("Доступные примеры — karelia, csharp и studio.")
    });

    public static SessionState Parse(IReadOnlyList<string> args, Preferences? preferences = null)
    {
        string? source = null;
        var options = new Dictionary<string, string>(StringComparer.Ordinal);
        void SetSource(string value)
        {
            if (source is not null) throw new ArgumentException("Укажите один файл, папку или пример чата.");
            source = value;
        }

        for (int i = 0; i < args.Count; i++)
        {
            string key = args[i];
            if (!key.StartsWith('-')) { SetSource(key); continue; }
            if (key is not ("--demo" or "--state" or "--query" or "--author" or "--type" or "--month"
                or "--date" or "--from" or "--to" or "--go" or "--self" or "--order"))
                throw new ArgumentException($"Неизвестный параметр {key}.");
            if (++i == args.Count || args[i].StartsWith("--", StringComparison.Ordinal))
                throw new ArgumentException($"После {key} укажите значение.");
            var value = args[i];
            if (key == "--demo") SetSource(Sample(value));
            else if (key == "--state")
            {
                if (!value.EndsWith(".json", StringComparison.OrdinalIgnoreCase))
                    throw new ArgumentException("Для --state требуется файл JSON.");
                SetSource(value);
            }
            else if (!options.TryAdd(key, value))
                throw new ArgumentException($"Параметр {key} указан дважды.");
        }

        source ??= Sample("karelia");
        var state = source.EndsWith(".json", StringComparison.OrdinalIgnoreCase)
            ? SessionStore.Load(source)
            : new SessionState { Source = source, Preferences = preferences ?? new() };
        var filter = state.Filter;
        bool range = options.ContainsKey("--from") || options.ContainsKey("--to");
        if ((range ? 1 : 0) + (options.ContainsKey("--date") ? 1 : 0) + (options.ContainsKey("--month") ? 1 : 0) > 1)
            throw new ArgumentException("Выберите либо день, либо месяц, либо диапазон дат.");

        if (range) filter = filter with { From = null, To = null };
        foreach (var (key, value) in options)
        {
            switch (key)
            {
                case "--query": filter = filter with { Query = value }; break;
                case "--author": filter = filter with { Author = value }; break;
                case "--type":
                    if (!Enum.TryParse<Section>(value, true, out var section) || !Enum.IsDefined(section)
                        || !string.Equals(section.ToString(), value, StringComparison.OrdinalIgnoreCase))
                        throw new ArgumentException($"Неизвестный раздел «{value}».");
                    filter = filter with { Section = section };
                    break;
                case "--date": filter = filter.Day(ParseDate(value)); break;
                case "--month": filter = filter.Month(ParseDate(value + "-01")); break;
                case "--from": filter = filter with { From = ParseDate(value) }; break;
                case "--to": filter = filter with { To = ParseDate(value) }; break;
                case "--go":
                    if (!int.TryParse(value, out var id) || id < 1)
                        throw new ArgumentException("Номер сообщения должен быть положительным целым числом.");
                    state = state with { CurrentId = id, FirstVisibleId = null, FirstVisibleTop = null };
                    break;
                case "--self": state = state with { Self = value }; break;
                case "--order":
                    state = state with
                    {
                        DateOrder = value switch
                        {
                            "dmy" => DateOrder.DayFirst,
                            "mdy" => DateOrder.MonthFirst,
                            _ => throw new ArgumentException("Допустимый порядок даты — dmy или mdy.")
                        }
                    };
                    break;
            }
        }
        filter.Validate();
        return filter == state.Filter ? state : state with { Filter = filter, FirstVisibleId = null, FirstVisibleTop = null };
    }

    private static DateOnly ParseDate(string text) =>
        DateOnly.TryParseExact(text, "yyyy-MM-dd", CultureInfo.InvariantCulture, DateTimeStyles.None, out var date)
            ? date : throw new ArgumentException($"Проверьте дату «{text}». Ожидается ГГГГ-ММ-ДД или ГГГГ-ММ для месяца.");
}
