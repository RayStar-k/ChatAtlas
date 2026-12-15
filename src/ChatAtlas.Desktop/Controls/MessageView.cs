using Avalonia;
using Avalonia.Controls;
using Avalonia.Interactivity;
using Avalonia.Layout;
using Avalonia.Media;
using Avalonia.VisualTree;
using ChatAtlas.Core.Model;
using ChatAtlas.Core.Navigation;
using Icon = Lucide.Avalonia.LucideIconKind;

namespace ChatAtlas.Desktop.Controls;

internal sealed record MessageContext(
    ChatSession Session, Func<string, int> ColorIndex, Action<string> FilterAuthor,
    Action<int> ShowInChat, Action<Attachment> Preview, Action<string> OpenLink, Action<string> Copy);

internal sealed class MessageView : StackPanel
{
    private readonly MessageContext _context;
    private readonly ChatNavigator _nav;
    private readonly Border _bubble = new();
    private readonly Button _bookmark;
    private readonly MenuItem _starAction;
    private readonly StackPanel _tools = new() { Spacing = 2, VerticalAlignment = VerticalAlignment.Center };
    private readonly MessageText _text;
    private readonly bool _sent;
    private readonly bool _filtered;
    public ChatMessage Message { get; }

    public MessageView(MessageContext context, ChatMessage message)
    {
        _context = context;
        _nav = context.Session.Navigator;
        Message = message;
        _text = new(context, message);
        _sent = message.Author != null && message.Author.Equals(context.Session.Self, StringComparison.OrdinalIgnoreCase);
        _filtered = _nav.Filter != ChatFilter.Empty;
        Margin = new(25, 4, 25, 4);
        MaxWidth = 1110;

        int index = _nav.IndexOf(message.Id);
        if (index == 0 || index > 0 && _nav.Results[index - 1].Day != message.Day)
            Children.Add(DateBadge(index == 0));

        _bookmark = Ui.IconButton(Icon.BookmarkCheck, ToggleBookmark, "Убрать закладку (Ctrl+D)");
        _bookmark.Foreground = Ui.Brush("Star");
        _bookmark.Width = _bookmark.Height = 32;
        var menu = Ui.IconButton(Icon.Ellipsis, ShowMenu, "Действия с сообщением");
        menu.Width = menu.Height = 32;
        _tools.Children.Add(_bookmark);
        _tools.Children.Add(menu);
        if (_filtered)
        {
            var show = Ui.IconButton(Icon.MessageSquareShare, () => context.ShowInChat(message.Id), "Показать в переписке");
            show.Width = show.Height = 32;
            _tools.Children.Add(show);
        }

        _bubble.BorderThickness = new(1.5);
        _bubble.BoxShadow = BoxShadows.Parse("0 1 2 0 #170B3732");
        _starAction = Ui.Item("Добавить закладку", Icon.Bookmark, ToggleBookmark, "Ctrl+D");
        _bubble.ContextMenu = CreateMenu();
        ToolTip.SetTip(_bubble, $"№ {message.Id}  ·  {message.SentAt:dd.MM.yyyy HH:mm:ss}");
        ToolTip.SetShowDelay(_bubble, 1200);

        if (Message.IsSystem)
            AddEvent();
        else
            AddBubble();
        // Text selection and buttons handle the press before the ListBox sees it.
        AddHandler(PointerPressedEvent, (_, _) => _nav.Select(_nav.IndexOf(Message.Id)), RoutingStrategies.Tunnel);
        PointerEntered += (_, _) => UpdateSelection();
        PointerExited += (_, _) => UpdateSelection();
        GotFocus += (_, _) => UpdateSelection();
        LostFocus += (_, _) => UpdateSelection();
        UpdateSelection();
    }

    private Border DateBadge(bool first)
    {
        var title = Ui.Label(Message.SentAt.ToString("d MMMM yyyy"), 12.5, Ui.Brush("Muted"), FontWeight.SemiBold);
        return new Border
        {
            Child = title,
            HorizontalAlignment = HorizontalAlignment.Center,
            Margin = new(0, first ? 12 : 16, 0, 13),
            Padding = new(15, 6),
            CornerRadius = new(16),
            Background = Ui.Brush("Surface"),
            BoxShadow = BoxShadows.Parse("0 1 2 0 #18000000")
        };
    }

    private void AddEvent()
    {
        bool encryption = Message.Text.Contains("шифрован", StringComparison.OrdinalIgnoreCase)
            || Message.Text.Contains("encrypted", StringComparison.OrdinalIgnoreCase);
        var ink = Ui.Brush(encryption ? "NoteInk" : "Muted");
        var text = new TextBlock { TextWrapping = TextWrapping.Wrap, FontSize = 12.5, LineHeight = 18, Foreground = ink };
        _text.AddRuns(text.Inlines!, Message.Text);
        _bubble.Background = Ui.Brush(encryption ? "Note" : "Surface");
        _bubble.CornerRadius = new(10);
        _bubble.Padding = new(11, 5);
        _bubble.Child = new Grid
        {
            ColumnDefinitions = new("Auto,*"),
            ColumnSpacing = 7,
            Children = { Ui.Symbol(encryption ? Icon.LockKeyhole : Icon.Info, 14, ink), text.At(1) }
        };
        Children.Add(new Grid
        {
            HorizontalAlignment = HorizontalAlignment.Center,
            ColumnSpacing = 4,
            MaxWidth = 645,
            ColumnDefinitions = new("32,*,Auto"),
            Children = { _bubble.At(1), _tools.At(2) }
        });
    }

    private void AddBubble()
    {
        var name = Message.Author!;
        var index = _context.ColorIndex(name);
        var stack = new StackPanel { Spacing = 4 };
        if (Message.Attachments.Any(a => a.Kind == MediaKind.Photo && _context.Session.Archive.Find(a) != null))
            stack.MaxWidth = 374;
        if (!_sent)
        {
            var sender = Ui.Label(name, 13.5, Ui.AuthorColor(index), FontWeight.SemiBold);
            sender.TextTrimming = TextTrimming.CharacterEllipsis;
            var filter = Ui.ActionButton(sender, () => _context.FilterAuthor(name), $"Сообщения автора «{name}»");
            filter.Padding = new(0);
            filter.MinHeight = 0;
            filter.HorizontalAlignment = HorizontalAlignment.Left;
            stack.Children.Add(filter);
        }
        foreach (var attachment in Message.Attachments) stack.Children.Add(AttachmentControl(attachment));

        if (Message.Poll != null)
            AddPoll(stack, Message.Poll);
        else if (Message.Text.Length > 0)
            _text.AddTo(stack);
        else
            stack.Children.Add(new Border { Height = 14 });

        var time = Ui.Label(Message.SentAt.ToString("HH:mm"), 11.5, Ui.Brush("Muted"));
        time.VerticalAlignment = VerticalAlignment.Bottom;
        time.HorizontalAlignment = HorizontalAlignment.Right;
        time.Margin = new(1, 0, 0, 1);
        _bubble.Child = new Grid { Children = { stack, time } };
        _bubble.Background = Ui.Brush(_sent ? "Sent" : "Received");
        _bubble.CornerRadius = _sent ? new(14, 4, 14, 14) : new(4, 14, 14, 14);
        _bubble.Padding = new(12, 8, 12, 7);
        _bubble.HorizontalAlignment = _sent ? HorizontalAlignment.Right : HorizontalAlignment.Left;
        var line = new Grid
        {
            ColumnDefinitions = new("Auto,*,Auto"),
            MaxWidth = 710,
            ColumnSpacing = 8,
            HorizontalAlignment = _sent ? HorizontalAlignment.Right : HorizontalAlignment.Left,
            Children = { _bubble.At(1), _tools.At(_sent ? 0 : 2) }
        };
        if (!_sent)
        {
            var avatar = Ui.Avatar(name, index);
            avatar.VerticalAlignment = VerticalAlignment.Top;
            avatar.Margin = new(0, 2, 1, 0);
            line.Children.Add(avatar);
        }
        Children.Add(line);
    }

    private void AddPoll(StackPanel stack, Poll poll)
    {
        stack.Children.Add(Ui.Row(6, Ui.Symbol(Icon.ChartNoAxesColumn, 16, Ui.Brush("AccentInk")),
            Ui.Label("Опрос", 12, Ui.Brush("AccentInk"), FontWeight.SemiBold)));
        var question = _text.Paragraph(poll.Question);
        question.FontWeight = FontWeight.SemiBold;
        question.Margin = new(0, 1, 0, 6);
        stack.Children.Add(question);
        long total = poll.TotalVotes;
        foreach (var option in poll.Options)
        {
            var label = _text.Paragraph(option.Label);
            var count = Ui.Label(option.Votes.ToString(), 13, Ui.Brush("Muted"), FontWeight.SemiBold);
            stack.Children.Add(new Grid
            {
                MinWidth = 270,
                ColumnDefinitions = new("*,Auto"),
                ColumnSpacing = 12,
                Children = { label, count.At(1) }
            });
            stack.Children.Add(new ProgressBar
            {
                Minimum = 0,
                Maximum = Math.Max(1L, total),
                Value = option.Votes,
                Height = 6,
                Margin = new(0, 0, 0, 6),
                Background = Ui.Brush("Soft"),
                Foreground = Ui.Brush("Brand"),
                CornerRadius = new(3)
            });
        }
        stack.Children.Add(Ui.Label(Ui.Count((int)Math.Min(int.MaxValue, total), "голос", "голоса", "голосов"), 12, Ui.Brush("Muted")));
    }

    private Control AttachmentControl(Attachment item)
    {
        var file = _context.Session.Archive.Find(item);
        if (item.Kind == MediaKind.Photo && file != null)
        {
            var photo = Ui.ActionButton(new PhotoThumbnail(file), () => _context.Preview(item), $"Открыть фото «{file.Name}»");
            photo.Padding = new(0);
            return photo;
        }
        var (icon, label) = item.Kind switch
        {
            MediaKind.Photo => (Icon.ImageOff, "Изображение"),
            MediaKind.Video => (Icon.Video, "Видео"),
            MediaKind.Audio => (Icon.Headphones, "Аудио"),
            _ => (Icon.FileText, "Документ")
        };
        var detail = file == null ? item.Name == null ? "Не включено в экспорт" : "Файл не найден"
            : $"{label}  ·  {Ui.Size(file.Size)}";
        var title = Ui.Label(item.Name ?? label, 14, weight: FontWeight.Medium);
        title.TextTrimming = TextTrimming.CharacterEllipsis;
        var info = new StackPanel
        {
            Spacing = 3,
            VerticalAlignment = VerticalAlignment.Center,
            Children = { title, Ui.Label(detail, 12, Ui.Brush("Muted")) }
        };
        var grid = new Grid
        {
            ColumnDefinitions = new("Auto,*,Auto"),
            ColumnSpacing = 10,
            MaxWidth = 342,
            Children =
            {
                new Border
                {
                    Background = Ui.Brush(file == null ? "Line" : "Brand"), CornerRadius = new(18), Width = 36, Height = 36,
                    Child = Ui.Symbol(file != null && item.Kind is MediaKind.Audio or MediaKind.Video ? Icon.Play : icon,
                        17, file == null ? Ui.Brush("Muted") : Brushes.White)
                }, info.At(1)
            }
        };
        if (file == null)
            return new Border { Background = Ui.Brush("Soft"), CornerRadius = new(9), Padding = new(12, 9), Child = grid };
        grid.Children.Add(Ui.Symbol(Icon.ChevronRight, 16, Ui.Brush("Muted")).At(2));
        var button = Ui.ActionButton(grid, () => _context.Preview(item), $"Открыть «{item.Name}»");
        button.Background = Ui.Brush("Soft");
        button.Padding = new(10, 9);
        return button;
    }

    private void ShowMenu() => _bubble.ContextMenu!.Open(_bubble);

    private ContextMenu CreateMenu()
    {
        var menu = new ContextMenu();
        if (_filtered) menu.Items.Add(Ui.Item("Показать в переписке", Icon.MessageSquareShare, () => _context.ShowInChat(Message.Id)));
        string? selection = null;
        var copySelection = Ui.Item("Копировать выделение", Icon.Copy, () => _context.Copy(selection!), "Ctrl+C");
        copySelection.IsVisible = false;
        // Capture the selection before the popup takes keyboard focus.
        AddHandler(PointerPressedEvent, (_, _) =>
        {
            selection = _bubble.GetVisualDescendants().OfType<SelectableTextBlock>()
                .Select(block => block.SelectedText?.TrimEnd('\u00a0')).FirstOrDefault(s => !string.IsNullOrEmpty(s));
            copySelection.IsVisible = selection != null;
        }, RoutingStrategies.Tunnel);
        menu.Items.Add(copySelection);
        menu.Items.Add(Ui.Item("Копировать сообщение", Icon.Copy, () => _context.Copy(Message.OriginalText)));
        menu.Items.Add(_starAction);
        if (Message.Author != null)
            menu.Items.Add(Ui.Item("Сообщения автора", Icon.UserRound, () => _context.FilterAuthor(Message.Author)));
        foreach (var link in Message.Links)
            menu.Items.Add(Ui.Item("Перейти на " + new Uri(link).Host, Icon.ExternalLink, () => _context.OpenLink(link)));
        return menu;
    }

    private void ToggleBookmark() => _nav.ToggleStar(Message.Id);

    public void UpdateSelection()
    {
        bool selected = _nav.Current?.Id == Message.Id;
        bool starred = _nav.Starred.Contains(Message.Id);
        _starAction.Header = starred ? "Убрать закладку" : "Добавить закладку";
        _bookmark.IsVisible = starred;
        _tools.Opacity = IsPointerOver || IsKeyboardFocusWithin || starred || _filtered ? 1 : 0;
        _bubble.BorderBrush = selected && (_filtered || IsKeyboardFocusWithin || _nav.Current?.Id > 1)
            ? Ui.Brush("AccentInk") : Brushes.Transparent;
    }
}
