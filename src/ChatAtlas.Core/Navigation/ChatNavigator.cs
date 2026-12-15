using ChatAtlas.Core.Model;

namespace ChatAtlas.Core.Navigation;

public enum Change { Filter, Position, Bookmarks }

public sealed class NavigationEventArgs(Change change) : EventArgs
{
    public Change Change { get; } = change;
}

/// <summary>One-based message IDs always refer to the unfiltered transcript.</summary>
public sealed class ChatNavigator
{
    private readonly HashSet<int> _starred;

    public Chat Chat { get; }
    public IReadOnlySet<int> Starred => _starred;
    public ChatFilter Filter { get; private set; } = ChatFilter.Empty;
    public IReadOnlyList<ChatMessage> Results { get; private set; }
    public int Position { get; private set; }
    public ChatMessage? Current => Position >= 0 ? Results[Position] : null;
    public event EventHandler<NavigationEventArgs>? Changed;

    public ChatNavigator(Chat chat, IEnumerable<int>? starred = null)
    {
        Chat = chat;
        Results = chat.Messages;
        _starred = starred?.Where(id => id >= 1 && id <= chat.Messages.Count).ToHashSet() ?? [];
    }

    public void Apply(ChatFilter filter, int? messageId = null)
    {
        filter.Validate();
        Filter = filter with { Query = filter.Query.Trim() };
        Results = Filter == ChatFilter.Empty ? Chat.Messages :
            Chat.Messages.Where(m => Filter.Matches(m, Starred)).ToArray();
        int match = messageId is int id ? IndexOf(id) : -1;
        Position = match >= 0 ? match : Results.Count == 0 ? -1 : 0;
        Changed?.Invoke(this, new(Change.Filter));
    }

    public void Select(int position)
    {
        if (position < 0 || position >= Results.Count || position == Position) return;
        Position = position;
        Changed?.Invoke(this, new(Change.Position));
    }

    public void Move(int delta)
    {
        if (Results.Count == 0) return;
        int next = (int)(((long)Position + delta) % Results.Count);
        Select(next < 0 ? next + Results.Count : next);
    }

    public int IndexOf(int id)
    {
        int left = 0, right = Results.Count - 1;
        while (left <= right)
        {
            int mid = left + (right - left) / 2;
            if (Results[mid].Id == id) return mid;
            if (Results[mid].Id < id) left = mid + 1;
            else right = mid - 1;
        }
        return -1;
    }

    public void ToggleStar(int id)
    {
        if (id < 1 || id > Chat.Messages.Count) throw new ArgumentOutOfRangeException(nameof(id));
        if (!_starred.Add(id)) _starred.Remove(id);
        if (Filter.Section == Section.Starred)
        {
            int? selected = Current?.Id;
            if (selected == id && !_starred.Contains(id))
            {
                selected = Position + 1 < Results.Count ? Results[Position + 1].Id
                    : Position > 0 ? Results[Position - 1].Id : null;
            }
            Apply(Filter, selected);
        }
        else
            Changed?.Invoke(this, new(Change.Bookmarks));
    }
}
