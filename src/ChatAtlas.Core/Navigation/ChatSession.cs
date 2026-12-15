using ChatAtlas.Core.Storage;

namespace ChatAtlas.Core.Navigation;

public sealed class ChatSession : IDisposable
{
    public ChatArchive Archive { get; }
    public ChatNavigator Navigator { get; }
    public string? Self { get; set; }
    public Preferences Preferences { get; set; }
    public int? FirstVisibleId { get; }
    public double? FirstVisibleTop { get; }

    private ChatSession(ChatArchive archive, SessionState state)
    {
        Archive = archive;
        Navigator = new ChatNavigator(archive.Chat, state.Starred);
        Navigator.Apply(state.Filter, state.CurrentId);
        Self = state.Self ?? archive.Chat.Participants.FirstOrDefault(p => p.Name is "Вы" or "You")?.Name;
        Preferences = state.Preferences;
        FirstVisibleId = state.FirstVisibleId;
        FirstVisibleTop = state.FirstVisibleTop;
    }

    public static ChatSession Open(SessionState state, CancellationToken token = default)
    {
        state.Validate();
        var archive = new ChatLoader().Open(state.Source, state.DateOrder, token);
        try { return new ChatSession(archive, state); }
        catch
        {
            archive.Dispose();
            throw;
        }
    }

    public SessionState Snapshot(int? firstVisibleId = null, double? firstVisibleTop = null) => new()
    {
        Source = Archive.Source,
        DateOrder = Archive.DateOrder,
        CurrentId = Navigator.Current?.Id,
        FirstVisibleId = firstVisibleId,
        FirstVisibleTop = firstVisibleTop,
        Filter = Navigator.Filter,
        Starred = Navigator.Starred.Order().ToArray(),
        Self = Self,
        Preferences = Preferences
    };

    public void Dispose() => Archive.Dispose();
}
