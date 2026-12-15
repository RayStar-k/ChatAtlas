using System.Text.Encodings.Web;
using System.Text.Json;
using System.Text.Json.Serialization;
using System.Text.Unicode;
using ChatAtlas.Core.Import;
using ChatAtlas.Core.Navigation;

namespace ChatAtlas.Core.Storage;

public enum ColorTheme { Light, Dark, System }

public sealed record Preferences(ColorTheme Theme = ColorTheme.Light, int FontSize = 15, bool Wallpaper = true)
{
    internal void Validate()
    {
        if (!Enum.IsDefined(Theme) || FontSize is < 12 or > 22)
            throw new InvalidDataException("Некорректная тема или размер шрифта.");
    }
}

public sealed record SessionState
{
    public int Version { get; init; } = 1;
    public required string Source { get; init; }
    public DateOrder DateOrder { get; init; }
    public ChatFilter Filter { get; init; } = ChatFilter.Empty;
    public int? CurrentId { get; init; }
    public int? FirstVisibleId { get; init; }
    public double? FirstVisibleTop { get; init; }
    public int[] Starred { get; init; } = [];
    public string? Self { get; init; }
    public Preferences Preferences { get; init; } = new();

    internal void Validate()
    {
        if (Version != 1) throw new InvalidDataException("Неизвестная версия сохранённого состояния.");
        if (string.IsNullOrWhiteSpace(Source) || Filter is null || Starred is null || Preferences is null
            || FirstVisibleTop is { } y && (FirstVisibleId is null || !double.IsFinite(y))
            || !Enum.IsDefined(DateOrder) || CurrentId < 1 || FirstVisibleId < 1 || Starred.Any(n => n < 1))
            throw new InvalidDataException("Некорректный файл состояния.");
        Filter.Validate();
        Preferences.Validate();
    }
}

public static class SessionStore
{
    private static readonly JsonSerializerOptions Options = new(JsonSerializerDefaults.Web)
    {
        WriteIndented = true,
        Encoder = JavaScriptEncoder.Create(UnicodeRanges.All),
        Converters = { new JsonStringEnumConverter(allowIntegerValues: false) }
    };

    public static SessionState Load(string path)
    {
        var state = Read<SessionState>(path);
        state.Validate();
        var directory = Path.GetDirectoryName(Path.GetFullPath(path))!;
        return state with { Source = Path.GetFullPath(state.Source, directory) };
    }

    public static void Save(string path, SessionState state)
    {
        state.Validate();
        var directory = Path.GetDirectoryName(Path.GetFullPath(path))!;
        Write(path, state with { Source = Path.GetRelativePath(directory, state.Source) });
    }

    public static Preferences LoadPreferences(string path)
    {
        if (!File.Exists(path)) return new Preferences();
        var settings = Read<Preferences>(path);
        settings.Validate();
        return settings;
    }

    public static void SavePreferences(string path, Preferences preferences)
    {
        preferences.Validate();
        Write(path, preferences);
    }

    private static T Read<T>(string path)
    {
        using var file = File.OpenRead(path);
        if (file.Length > 8 * 1024 * 1024) throw new InvalidDataException("Слишком большой файл настроек.");
        try
        {
            return JsonSerializer.Deserialize<T>(file, Options) ?? throw new InvalidDataException("Пустой файл настроек.");
        }
        catch (JsonException error)
        {
            throw new InvalidDataException("Не удалось прочитать JSON. Проверьте формат настроек или состояния.", error);
        }
    }

    private static void Write<T>(string path, T data)
    {
        if (!path.EndsWith(".json", StringComparison.OrdinalIgnoreCase))
            throw new ArgumentException("Для состояния и настроек выберите файл с расширением .json.");
        path = Path.GetFullPath(path);
        Directory.CreateDirectory(Path.GetDirectoryName(path)!);
        string temporary = path + "." + Guid.NewGuid().ToString("N") + ".tmp";
        try
        {
            using (var stream = new FileStream(temporary, FileMode.CreateNew, FileAccess.Write))
                JsonSerializer.Serialize(stream, data, Options);
            File.Move(temporary, path, overwrite: true);
        }
        finally { File.Delete(temporary); }
    }
}
