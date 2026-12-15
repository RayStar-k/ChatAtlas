using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.Templates;
using Avalonia.Input;
using Avalonia.Layout;
using Avalonia.Media;
using ChatAtlas.Core.Model;
using ChatAtlas.Core.Navigation;
using ChatAtlas.Core.Storage;
using ChatAtlas.Desktop.Controls;
using Glyph = Lucide.Avalonia.LucideIconKind;

namespace ChatAtlas.Desktop.Views;

public partial class MainWindow
{
    private Task ShowErrorAsync(string title, string reason)
    {
        var dialog = new ViewerDialog(title, Glyph.Info, 505);
        dialog.Body.Children.Add(new SelectableTextBlock { Text = reason, TextWrapping = TextWrapping.Wrap, LineHeight = 21 });
        dialog.Accept("Закрыть", dialog.Close, cancel: false);
        return dialog.ShowDialog(this);
    }

    private async Task ShowDateAsync()
    {
        if (_session == null) return;
        var visible = FirstVisible().Id is int id ? Nav.Chat.Messages[id - 1].Day : Nav.Current?.Day;
        var choice = await new DateDialog(Nav, visible).ShowDialog<ChatFilter?>(this);
        if (choice != null) Apply(choice);
    }

    private async Task ShowParticipantsAsync()
    {
        if (_session == null) return;
        var participants = Nav.Chat.Participants;
        var dialog = new ViewerDialog($"Участники ({participants.Count})", Glyph.UsersRound, 490);
        var search = new TextBox { Watermark = "Имя или номер телефона" };
        var list = new ListBox
        {
            Background = Brushes.Transparent,
            BorderThickness = new(0),
            ItemsSource = participants,
            MaxHeight = 295,
            ItemTemplate = new FuncDataTemplate<Participant>((person, _) =>
            {
                if (person is null) return null;
                var name = Ui.Label(person.Name, 14, weight: FontWeight.SemiBold);
                name.TextTrimming = TextTrimming.CharacterEllipsis;
                var profile = new StackPanel
                {
                    Spacing = 3,
                    Children =
                    {
                        name, Ui.Label($"{person.FirstSeen:dd.MM.yyyy}  –  {person.LastSeen:dd.MM.yyyy}", 12, Ui.Brush("Muted"))
                    }
                };
                var info = new Grid
                {
                    ColumnDefinitions = new("Auto,*,Auto"),
                    ColumnSpacing = 12,
                    Margin = new(0, 5),
                    Children =
                    {
                        Ui.Avatar(person.Name, _colors[person.Name], 36), profile.At(1),
                        Ui.Label(person.MessageCount.ToString(), 14, Ui.Brush("AccentInk")).At(2)
                    }
                };
                ToolTip.SetTip(info, person.Name);
                return info;
            })
        };
        var hint = Ui.Label("Выберите автора, чтобы увидеть его сообщения.", 13, Ui.Brush("Muted"));
        list.SelectionChanged += (_, _) =>
        {
            if (list.SelectedItem is Participant person) dialog.Close(person.Name);
        };
        search.TextChanged += (_, _) =>
        {
            list.ItemsSource = participants.Where(p => p.Name.Contains(search.Text?.Trim() ?? "",
                StringComparison.OrdinalIgnoreCase)).ToArray();
            hint.Text = list.ItemCount == 0 ? "Участник не найден." : "Выберите автора, чтобы увидеть его сообщения.";
        };
        dialog.Body.Children.Add(search);
        dialog.Body.Children.Add(hint);
        dialog.Body.Children.Add(list);
        dialog.Actions.Children.Add(Ui.ActionButton("Снять фильтр автора", () => dialog.Close(""), style: "active"));
        dialog.Actions.Children.Add(Ui.ActionButton("Закрыть", dialog.Close));
        dialog.Opened += (_, _) => search.Focus();
        var choice = await dialog.ShowDialog<string?>(this);
        if (choice != null) Apply(Nav.Filter with { Author = choice.Length > 0 ? choice : null });
    }

    private async Task ShowSettingsAsync()
    {
        var dialog = new ViewerDialog("Настройки", Glyph.Settings, 455);
        var theme = new ComboBox
        {
            ItemsSource = new[] { "Светлая", "Тёмная", "Системная" },
            SelectedIndex = (int)_preferences.Theme,
            HorizontalAlignment = HorizontalAlignment.Stretch
        };
        dialog.AddField("Тема оформления", theme);
        var size = new Slider
        {
            Minimum = 12,
            Maximum = 22,
            TickFrequency = 1,
            IsSnapToTickEnabled = true,
            Value = _preferences.FontSize
        };
        var sample = Ui.Label("Текст сообщения", _preferences.FontSize);
        var value = Ui.Label(_preferences.FontSize.ToString(), 14, Ui.Brush("Muted"));
        size.ValueChanged += (_, _) =>
        {
            value.Text = ((int)size.Value).ToString();
            sample.FontSize = size.Value;
        };
        var sizeControl = new Grid
        {
            ColumnDefinitions = new("*,Auto"),
            ColumnSpacing = 15,
            Children = { size, value.At(1) }
        };
        dialog.AddField("Размер текста", sizeControl);
        dialog.Body.Children.Add(new Border
        {
            Padding = new(13, 9),
            Child = sample,
            Background = Ui.Brush("Sent"),
            CornerRadius = new(12),
            HorizontalAlignment = HorizontalAlignment.Left,
            Height = 50
        });
        var wallpaper = new CheckBox { Content = "Узор на фоне переписки", IsChecked = _preferences.Wallpaper };
        dialog.Body.Children.Add(wallpaper);
        var names = _session?.Navigator.Chat.Participants.Select(p => p.Name).ToList() ?? [];
        var self = new ComboBox
        {
            ItemsSource = names.Prepend("Никого").ToArray(),
            SelectedIndex = names.IndexOf(_session?.Self ?? "") + 1,
            HorizontalAlignment = HorizontalAlignment.Stretch
        };
        if (names.Count > 0) dialog.AddField("Чьи сообщения показывать справа", self);
        dialog.Accept("Применить", () => dialog.Close(true));
        if (!await dialog.ShowDialog<bool>(this)) return;

        _preferences = new((ColorTheme)theme.SelectedIndex, (int)size.Value, wallpaper.IsChecked == true);
        _updating = true;
        SetTheme(_preferences);
        if (_session != null)
        {
            _session.Preferences = _preferences;
            _session.Self = self.SelectedIndex <= 0 ? "" : names[self.SelectedIndex - 1];
            RefreshPresentation();
        }
        _updating = false;
        try { SessionStore.SavePreferences(SettingsPath, _preferences); }
        catch (Exception error) when (IsInputError(error))
        {
            await ShowErrorAsync("Настройки действуют до выхода", error.Message);
        }
    }

    private Task ShowHelpAsync()
    {
        var dialog = new ViewerDialog("Справка", Glyph.BookOpen, Math.Min(710, Bounds.Width - 35));
        var shortcuts = new StackPanel { Spacing = 9, Margin = new(0, 8, 15, 5) };
        (string Keys, string Action)[] keys =
        [
            ("Ctrl+O", "Открыть текстовый файл или архив ZIP"),
            ("Ctrl+Shift+O", "Выбрать папку с экспортом"),
            ("Ctrl+S  /  Ctrl+L", "Сохранить или загрузить сеанс JSON"),
            ("Ctrl+F", "Искать по тексту, автору и именам файлов"),
            ("F3  /  Shift+F3", "Следующее или предыдущее совпадение"),
            ("Ctrl+G  /  Ctrl+P", "Календарь или список участников"),
            ("Ctrl+Home  /  Ctrl+End", "В начало или конец списка"),
            ("Ctrl+D", "Добавить или убрать закладку"),
            ("Enter", "В списке результатов открыть сообщение в чате"),
            ("Esc", "Вернуться к результатам или сбросить фильтры"),
            ("Ctrl+,  /  F1", "Настройки или справка")
        ];
        foreach (var (key, action) in keys)
        {
            var description = Ui.Label(action);
            description.TextWrapping = TextWrapping.Wrap;
            shortcuts.Children.Add(new Grid
            {
                ColumnDefinitions = new("190,*"),
                ColumnSpacing = 12,
                Children = { Ui.Label(key, 13, Ui.Brush("AccentInk"), FontWeight.SemiBold), description.At(1) }
            });
        }
        var instructions = new SelectableTextBlock
        {
            Text = """
                Перетащите в окно TXT, папку экспорта, ZIP или сохранённый сеанс. В меню «Открыть чат» доступны три примера.

                Выберите раздел слева и при необходимости добавьте имя, дату или строку поиска. Нажмите значок сообщения у результата, чтобы увидеть его в контексте. В меню сообщения доступны закладки и копирование.

                Нажмите снимок или карточку файла для просмотра. Для видео и аудио используется VLC. Ссылки открываются в системном браузере только по вашему нажатию.

                Сеанс хранит путь к экспорту, выбор автора, позицию, фильтры, закладки и оформление. Для восстановления нужен исходный экспорт. Файлы переписки остаются на вашем устройстве.
                """,
            TextWrapping = TextWrapping.Wrap,
            Margin = new(0, 8, 12, 0),
            LineHeight = 22
        };
        var cli = new SelectableTextBlock
        {
            Text = "ChatAtlas.Desktop [путь] [параметры]\nChatAtlas.Cli [summary|messages|participants|attachments] [путь]\n\n"
                + LaunchArguments.Help + "\n\nВ консоли также доступны --json, --limit N и --save-state файл.json.\n\n"
                + "ChatAtlas.Desktop --demo karelia --type photos\nChatAtlas.Cli messages --demo csharp --query await",
            FontSize = 13,
            FontFamily = MessageText.Mono,
            TextWrapping = TextWrapping.Wrap,
            LineHeight = 20,
            Margin = new(0, 8, 12, 0)
        };
        var tabs = new TabControl
        {
            Items =
            {
                new TabItem { Header = "Клавиши", Content = shortcuts },
                new TabItem { Header = "Просмотр чата", Content = instructions },
                new TabItem { Header = "Командная строка", Content = cli }
            }
        };
        dialog.Body.Children.Add(tabs);
        dialog.Accept("Понятно", dialog.Close, cancel: false);
        return dialog.ShowDialog(this);
    }
}
