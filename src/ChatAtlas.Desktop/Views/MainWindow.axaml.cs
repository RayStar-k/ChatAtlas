using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.Templates;
using Avalonia.Input;
using Avalonia.Interactivity;
using Avalonia.Layout;
using Avalonia.Media;
using Avalonia.Styling;
using Avalonia.Threading;
using Avalonia.VisualTree;
using ChatAtlas.Core.Model;
using ChatAtlas.Core.Navigation;
using ChatAtlas.Core.Storage;
using ChatAtlas.Desktop.Controls;
using Glyph = Lucide.Avalonia.LucideIconKind;

namespace ChatAtlas.Desktop.Views;

public partial class MainWindow : Window
{
    private static readonly string SettingsPath = Path.Combine(
        Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "ChatAtlas", "settings.json");

    private static readonly (Section Section, Glyph Icon, string Label)[] Sections =
    [
        (Section.All, Glyph.MessagesSquare, "Все сообщения"),
        (Section.Starred, Glyph.Bookmark, "Закладки"),
        (Section.Photos, Glyph.Image, "Фотографии"),
        (Section.Videos, Glyph.Video, "Видео"),
        (Section.Audio, Glyph.Headphones, "Аудио"),
        (Section.Files, Glyph.FileText, "Файлы"),
        (Section.Links, Glyph.Link, "Ссылки"),
        (Section.Polls, Glyph.ChartNoAxesColumn, "Опросы"),
        (Section.Events, Glyph.Info, "События"),
        (Section.Deleted, Glyph.Trash, "Удалённые")
    ];

    private readonly Dictionary<Section, (Button Button, TextBlock Count)> _sectionButtons = [];
    private readonly Dictionary<string, Button> _authorButtons = new(StringComparer.OrdinalIgnoreCase);
    private readonly Dictionary<string, int> _colors = new(StringComparer.OrdinalIgnoreCase);
    private readonly DispatcherTimer _searchTimer = new() { Interval = TimeSpan.FromMilliseconds(160) };
    private readonly DispatcherTimer _toastTimer = new() { Interval = TimeSpan.FromSeconds(3) };
    private ChatSession? _session;
    private ChatNavigator Nav => _session!.Navigator;
    private Preferences _preferences = new();
    private (ChatFilter Filter, int Id)? _previousFilter;
    private bool _updating;
    private bool _closed;
    private CancellationTokenSource? _loading;

    public MainWindow() : this([]) { }

    public MainWindow(string[] args)
    {
        InitializeComponent();
        ConfigureActions();
        Opened += async (_, _) => await StartAsync(args);
        Closed += (_, _) =>
        {
            _closed = true;
            _searchTimer.Stop();
            _toastTimer.Stop();
            _loading?.Cancel();
            _session?.Dispose();
        };
        SizeChanged += (_, e) =>
        {
            Shell.ColumnDefinitions[0].Width = new GridLength(e.NewSize.Width < 980 ? 250 : 278);
            ChatAvatar.IsVisible = e.NewSize.Width >= 935;
            SearchHint.IsVisible = string.IsNullOrEmpty(Search.Text) && e.NewSize.Width >= 1020;
            Period.IsVisible = e.NewSize.Width >= 830;
        };
        ActualThemeVariantChanged += (_, _) =>
        {
            Pattern.InvalidateVisual();
            if (_session is not null && !_updating) RefreshPresentation();
        };
    }

    private void ConfigureActions()
    {
        ConfigureMenus();
        ChooseFile.Click += async (_, _) => await OpenFileAsync();
        ChooseFolder.Click += async (_, _) => await OpenFolderAsync();
        RestoreSession.Click += async (_, _) => await OpenFileAsync(true);
        AddHandler(KeyDownEvent, HandleShortcuts, RoutingStrategies.Tunnel);
        AddHandler(DragDrop.DragOverEvent, OnDragOver);
        AddHandler(DragDrop.DropEvent, OnDrop);
        ParticipantsButton.Click += async (_, _) => await ShowParticipantsAsync();
        HeaderButton.Click += async (_, _) => await ShowParticipantsAsync();
        MorePeople.Click += async (_, _) => await ShowParticipantsAsync();
        SettingsButton.Click += async (_, _) => await ShowSettingsAsync();
        HelpButton.Click += async (_, _) => await ShowHelpAsync();
        DateButton.Click += async (_, _) => await ShowDateAsync();
        PeriodButton.Click += async (_, _) => await ShowDateAsync();
        FirstMessage.Click += (_, _) => GoTo(0);
        LastMessage.Click += (_, _) => { if (_session != null) GoTo(Nav.Results.Count - 1); };
        Previous.Click += (_, _) => Move(-1);
        Next.Click += (_, _) => Move(1);
        ResetFilter.Click += (_, _) => ResetOrReturn();
        EmptyReset.Click += (_, _) => Apply(ChatFilter.Empty);
        ClearSearch.Click += (_, _) =>
        {
            Search.Clear();
            Search.Focus();
            CommitSearch();
        };
        CancelLoad.Click += (_, _) => _loading?.Cancel();
        Search.TextChanged += (_, _) =>
        {
            bool hasText = !string.IsNullOrEmpty(Search.Text);
            ClearSearch.IsVisible = hasText;
            SearchHint.IsVisible = !hasText && Bounds.Width >= 1020;
            _searchTimer.Stop();
            if (!_updating && _session != null && Search.Text?.Trim() != Nav.Filter.Query)
                _searchTimer.Start();
        };
        _searchTimer.Tick += (_, _) => CommitSearch();
        _toastTimer.Tick += (_, _) => { _toastTimer.Stop(); Toast.IsVisible = false; };
        Messages.SelectionChanged += (_, _) =>
        {
            if (_updating || _session == null || Messages.SelectedIndex < 0) return;
            Nav.Select(Messages.SelectedIndex);
        };
        Messages.ItemTemplate = new FuncDataTemplate<ChatMessage>((message, _) =>
            message is null ? null : new MessageView(new MessageContext(_session!, name => _colors.GetValueOrDefault(name),
                ChooseAuthor, ShowInChat, PreviewAttachment, OpenLink, CopyText), message), supportsRecycling: false);
    }

    private async Task StartAsync(string[] args)
    {
        try { _preferences = SessionStore.LoadPreferences(SettingsPath); }
        catch (Exception ex) when (IsInputError(ex)) { ToastMessage("Настройки не прочитаны. Восстановлены стандартные значения."); }
        SetTheme(_preferences);
        bool showHelp = args.Any(a => a is "--help" or "-h");
        if (showHelp) args = args.Where(a => a is not "--help" and not "-h").ToArray();
        if (args.Length > 0)
        {
            SessionState? requested = null;
            await LoadAsync(() => requested = LaunchArguments.Parse(args, _preferences));
            if (_session != null && args.Contains("--go") && requested?.CurrentId != Nav.Current?.Id)
                ToastMessage($"Сообщения № {requested?.CurrentId} нет среди результатов.");
        }
        if (!_closed && showHelp) await ShowHelpAsync();
    }

    private void SetTheme(Preferences preferences)
    {
        Application.Current!.RequestedThemeVariant = preferences.Theme switch
        {
            ColorTheme.Dark => ThemeVariant.Dark,
            ColorTheme.Light => ThemeVariant.Light,
            _ => ThemeVariant.Default
        };
        Pattern.IsVisible = preferences.Wallpaper;
    }

    private async Task LoadAsync(Func<SessionState> getState)
    {
        if (_loading != null) return;
        using var cts = new CancellationTokenSource();
        _loading = cts;
        Shell.IsEnabled = false;
        Loading.IsVisible = true;
        try
        {
            var loaded = await Task.Run(() => ChatSession.Open(getState(), cts.Token), cts.Token);
            if (_closed || cts.IsCancellationRequested)
            {
                loaded.Dispose();
                return;
            }

            _updating = true;
            Messages.ItemsSource = null;
            var old = _session;
            if (old != null) old.Navigator.Changed -= OnNavigationChanged;
            _session = loaded;
            old?.Dispose();
            _previousFilter = null;
            _preferences = loaded.Preferences;
            SetTheme(_preferences);
            Nav.Changed += OnNavigationChanged;
            Welcome.IsVisible = RestoreSession.IsVisible = false;
            ChatNavigation.IsVisible = ChatHeader.IsVisible = ChatFooter.IsVisible = Messages.IsVisible = true;
            BuildSidebar();
            UpdateResults((loaded.FirstVisibleId, loaded.FirstVisibleTop));
            _updating = false;
        }
        catch (OperationCanceledException) { ToastMessage("Открытие отменено"); }
        catch (Exception error) when (IsInputError(error))
        {
            if (!_closed) await ShowErrorAsync("Не удалось открыть чат", error.Message);
        }
        finally
        {
            _updating = false;
            Loading.IsVisible = false;
            Shell.IsEnabled = true;
            _loading = null;
        }
    }

    private void BuildSidebar()
    {
        var chat = Nav.Chat;
        Title = $"{chat.Title} — ChatAtlas";
        ChatTitle.Text = chat.Title;
        ChatMeta.Text = Ui.Count(chat.Participants.Count, "участник", "участника", "участников")
            + "  ·  " + Ui.Count(chat.Messages.Count, "сообщение", "сообщения", "сообщений");
        ToolTip.SetTip(HeaderButton, $"{chat.Title}\n{_session!.Archive.Source}\nПоказать участников");
        Period.Text = chat.Days.Count == 1 ? chat.Days[0].ToString("d MMMM yyyy")
            : $"{chat.Days[0]:d MMM yyyy}  —  {chat.Days[^1]:d MMM yyyy}";
        MainSections.Children.Clear();
        MediaSections.Children.Clear();
        _sectionButtons.Clear();
        foreach (var (section, icon, title) in Sections.Take(8))
        {
            var count = Ui.Label("", 13, Ui.Brush("Muted"));
            var label = section == Section.All && chat.Messages.Count > 999 ? "Сообщения" : title;
            var button = NavButton(Ui.Symbol(icon, 19), label, count, () => ChooseSection(section));
            _sectionButtons.Add(section, (button, count));
            (section is Section.All or Section.Starred ? MainSections : MediaSections).Children.Add(button);
        }

        PeopleCount.Text = $"УЧАСТНИКИ  ·  {chat.Participants.Count}";
        People.Children.Clear();
        _colors.Clear();
        _authorButtons.Clear();
        int i = 0;
        foreach (var person in chat.Participants)
        {
            int color = i++;
            _colors[person.Name] = color;
            if (i > 5) continue;
            var button = NavButton(Ui.Avatar(person.Name, color, 29), person.Name,
                Ui.Label(person.MessageCount.ToString(), 13, Ui.Brush("Muted")), () => ChooseAuthor(person.Name));
            button.Padding = new Thickness(9, 0, 13, 0);
            ToolTip.SetTip(button, person.Name);
            _authorButtons.Add(person.Name, button);
            People.Children.Add(button);
        }
        MorePeople.IsVisible = i > 5;
        MorePeople.Content = $"Все участники ({i})";
        ParticipantsButton.IsEnabled = HeaderButton.IsEnabled = i > 0;
    }

    private static Button NavButton(Control image, string caption, Control count, Action action)
    {
        var title = Ui.Label(caption);
        title.TextTrimming = TextTrimming.CharacterEllipsis;
        var grid = new Grid
        {
            ColumnDefinitions = new("Auto,*,Auto"),
            ColumnSpacing = 10,
            Children = { image, title.At(1), count.At(2) }
        };
        return Ui.ActionButton(grid, action, style: "nav");
    }

    private void OnNavigationChanged(object? sender, NavigationEventArgs e)
    {
        switch (e.Change)
        {
            case Change.Filter: UpdateResults(); break;
            case Change.Position: UpdatePosition(); break;
            case Change.Bookmarks:
                UpdateSidebar();
                foreach (var row in VisibleRows()) row.UpdateSelection();
                break;
        }
    }

    private void RefreshPresentation()
    {
        var first = FirstVisible();
        BuildSidebar();
        Messages.ItemsSource = null;
        UpdateResults(first);
    }

    private IEnumerable<MessageView> VisibleRows() =>
        Messages.GetVisualDescendants().OfType<MessageView>();

    // Keep an offset within the row, so reopening a long message does not
    // send the reader back to its first line. List indices change on filtering.
    private (int? Id, double? Top) FirstVisible()
    {
        foreach (var row in VisibleRows().OrderBy(r => r.Message.Id))
        {
            if (row.FindAncestorOfType<ListBoxItem>() is { } item
                && item.TranslatePoint(default, Messages) is { } point
                && point.Y + item.Bounds.Height > 1 && point.Y < Messages.Bounds.Height)
                return (row.Message.Id, point.Y);
        }
        return default;
    }

    private void UpdateResults((int? Id, double? Top) first = default)
    {
        _updating = true;
        var nav = Nav;
        if (Search.Text?.Trim() != nav.Filter.Query) Search.Text = nav.Filter.Query;
        Messages.ItemsSource = nav.Results;
        bool filtered = nav.Filter != ChatFilter.Empty;
        FilterStrip.IsVisible = filtered || _previousFilter != null;
        ResetIcon.Kind = filtered ? Glyph.X : Glyph.ArrowLeft;
        ResetText.Text = filtered ? "Сбросить" : "К результатам";
        Previous.IsVisible = Next.IsVisible = ResultCount.IsVisible = filtered;
        Next.IsEnabled = Previous.IsEnabled = nav.Results.Count > 1;
        FirstMessage.IsEnabled = LastMessage.IsEnabled = nav.Results.Count > 0;
        Empty.IsVisible = nav.Results.Count == 0;
        EmptyTitle.Text = nav.Filter.Section == Section.Starred && nav.Starred.Count == 0
            ? "Здесь будут ваши закладки" : "Ничего не найдено";
        EmptyHint.Text = nav.Filter.Section == Section.Starred && nav.Starred.Count == 0
            ? "Выберите сообщение и нажмите Ctrl+D или добавьте его через меню сообщения."
            : "Измените запрос или сбросьте фильтры, чтобы увидеть всю переписку.";
        FilterLabel.Text = filtered ? Describe(nav.Filter) : $"В переписке  ·  Сообщение № {nav.Current?.Id}";
        ToolTip.SetTip(FilterLabel, FilterLabel.Text);
        UpdateSidebar();
        UpdatePosition();
        _updating = false;

        var index = first.Id is int id ? nav.IndexOf(id) : -1;
        var top = index >= 0 ? first.Top : null;
        if (index < 0) index = nav.Position;
        if (index >= 0)
        {
            Dispatcher.UIThread.Post(() =>
            {
                if (_session?.Navigator == nav && index < nav.Results.Count)
                    ScrollTo(index, alignTop: true, top);
            }, DispatcherPriority.Loaded);
        }
    }

    private void UpdatePosition()
    {
        var nav = Nav;
        ResultCount.Text = nav.Results.Count == 0 ? "0" : $"{nav.Position + 1} из {nav.Results.Count}";
        if (Messages.SelectedIndex != nav.Position) Messages.SelectedIndex = nav.Position;
        foreach (var row in VisibleRows()) row.UpdateSelection();
    }

    private void UpdateSidebar()
    {
        foreach (var (section, controls) in _sectionButtons)
        {
            bool active = section == Nav.Filter.Section;
            controls.Button.Classes.Set("active", active);
            controls.Count.Foreground = Ui.Brush(active ? "AccentInk" : "Muted");
            controls.Count.Text = (section == Section.Starred ? Nav.Starred.Count : Nav.Chat.Counts[section]).ToString();
        }
        foreach (var (name, button) in _authorButtons)
            button.Classes.Set("active", name.Equals(Nav.Filter.Author, StringComparison.OrdinalIgnoreCase));
        DateButton.Classes.Set("active", Nav.Filter.From != null || Nav.Filter.To != null);
    }

    private static string Describe(ChatFilter filter)
    {
        List<string> labels = [];
        if (filter.Section != Section.All) labels.Add(Sections.First(x => x.Section == filter.Section).Label);
        if (filter.Author != null) labels.Add(filter.Author);
        if (filter.From is { } from && filter.To is { } to)
        {
            if (from == to) labels.Add(from.ToString("d MMMM yyyy"));
            else if (filter.Month(from) == filter) labels.Add(from.ToString("MMMM yyyy"));
            else labels.Add($"{from:dd.MM.yyyy} – {to:dd.MM.yyyy}");
        }
        else if (filter.From is { } start) labels.Add($"С {start:dd.MM.yyyy}");
        else if (filter.To is { } end) labels.Add($"По {end:dd.MM.yyyy}");
        if (filter.Query.Length > 0) labels.Add($"«{filter.Query}»");
        return string.Join("  ·  ", labels);
    }

    private void Apply(ChatFilter filter, int? id = null)
    {
        if (_session == null) return;
        _previousFilter = null;
        Nav.Apply(filter, id);
    }

    private void ChooseSection(Section section)
    {
        if (_session == null) return;
        if (section != Section.All) CommitSearch();
        Apply(section == Section.All ? ChatFilter.Empty :
            Nav.Filter with { Section = Nav.Filter.Section == section ? Section.All : section });
    }

    private void ChooseAuthor(string name)
    {
        CommitSearch();
        Apply(Nav.Filter with { Author = string.Equals(Nav.Filter.Author, name, StringComparison.OrdinalIgnoreCase) ? null : name });
    }

    private void CommitSearch()
    {
        _searchTimer.Stop();
        if (_session == null) return;
        var value = Search.Text?.Trim() ?? "";
        if (Nav.Filter.Query != value) Apply(Nav.Filter with { Query = value });
    }

    private void ShowInChat(int id)
    {
        if (Nav.Filter == ChatFilter.Empty) return;
        _previousFilter = (Nav.Filter, id);
        Nav.Apply(ChatFilter.Empty, id);
    }

    private void ResetOrReturn()
    {
        if (_previousFilter is { } previous) Apply(previous.Filter, previous.Id);
        else Apply(ChatFilter.Empty);
    }

    private void Move(int delta)
    {
        if (_session == null) return;
        CommitSearch();
        Nav.Move(delta);
        ScrollTo(Nav.Position);
    }

    private void GoTo(int index)
    {
        if (_session == null || index < 0 || index >= Nav.Results.Count) return;
        Nav.Select(index);
        ScrollTo(index, alignTop: index == 0);
    }

    private void ScrollTo(int index, bool alignTop = false, double? top = null)
    {
        if (index < 0) return;
        Messages.ScrollIntoView(index);
        if (!alignTop) return;
        if (index == 0 && top == null && Messages.Scroll is { } scroll) scroll.Offset = default;
        else Dispatcher.UIThread.Post(() =>
        {
            if (Messages.ContainerFromIndex(index) is not { } target || Messages.Scroll is not { } viewer) return;
            if (target.TranslatePoint(default, Messages) is { } p)
            {
                var desired = Math.Clamp(top ?? 6, Math.Min(0, 1 - target.Bounds.Height), 12);
                viewer.Offset = new Vector(0, Math.Max(0, viewer.Offset.Y + p.Y - desired));
            }
        }, DispatcherPriority.Loaded);
    }

    private void ToastMessage(string message)
    {
        _toastTimer.Stop();
        ToastText.Text = message;
        Toast.IsVisible = true;
        _toastTimer.Start();
    }

    private static bool IsInputError(Exception error) => error is IOException or InvalidDataException
        or UnauthorizedAccessException or ArgumentException or NotSupportedException;
}
