using System.Collections.Frozen;

namespace ChatAtlas.Core.Model;

public sealed record Participant(string Name, int MessageCount, DateTime FirstSeen, DateTime LastSeen);

/// <summary>Messages retain export order, including records with identical timestamps.</summary>
public sealed class Chat
{
    public string Title { get; }
    public IReadOnlyList<ChatMessage> Messages { get; }
    public IReadOnlyList<Participant> Participants { get; }
    public IReadOnlyList<DateOnly> Days { get; }
    public IReadOnlyDictionary<Section, int> Counts { get; }

    internal Chat(string title, List<ChatMessage> messages)
    {
        if (messages.Count == 0)
            throw new InvalidDataException("В файле нет сообщений WhatsApp. Проверьте формат дат и содержимое экспорта.");

        Title = title;
        Messages = messages.AsReadOnly();
        Participants = messages.Where(m => !m.IsSystem)
            .GroupBy(m => m.Author!, StringComparer.OrdinalIgnoreCase)
            .Select(g => new Participant(g.Key, g.Count(), g.Min(m => m.SentAt), g.Max(m => m.SentAt)))
            .OrderByDescending(p => p.MessageCount)
            .ThenBy(p => p.Name, StringComparer.OrdinalIgnoreCase)
            .ToArray();
        Days = messages.Select(m => m.Day).Distinct().Order().ToArray();
        Counts = Enum.GetValues<Section>()
            .ToFrozenDictionary(s => s, s => messages.Count(m => m.MatchesSection(s)));
    }
}
