using ChatAtlas.Core.Model;

namespace ChatAtlas.Core.Navigation;

public sealed record ChatFilter
{
    public static ChatFilter Empty { get; } = new();
    public string Query { get; init; } = "";
    public string? Author { get; init; }
    public Section Section { get; init; }
    public DateOnly? From { get; init; }
    public DateOnly? To { get; init; }

    public ChatFilter Day(DateOnly date) => this with { From = date, To = date };

    public ChatFilter Month(DateOnly date) => this with
    {
        From = new DateOnly(date.Year, date.Month, 1),
        To = new DateOnly(date.Year, date.Month, DateTime.DaysInMonth(date.Year, date.Month))
    };

    public void Validate()
    {
        if (From > To) throw new ArgumentException("Дата начала позже даты окончания.");
        if (Query is null || !Enum.IsDefined(Section)) throw new ArgumentException("Некорректный фильтр.");
    }

    public bool Matches(ChatMessage message, IReadOnlySet<int> starred)
    {
        const StringComparison comparison = StringComparison.OrdinalIgnoreCase;
        if (message.Day < From || message.Day > To
            || Author is not null && !string.Equals(Author, message.Author, comparison)
            || !message.MatchesSection(Section, starred))
            return false;

        return Query.Length == 0 || message.OriginalText.Contains(Query, comparison)
            || message.Author?.Contains(Query, comparison) == true;
    }
}
