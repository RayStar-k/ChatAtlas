using System.Globalization;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Layout;
using Avalonia.Media;
using ChatAtlas.Core.Navigation;
using ChatAtlas.Desktop.Controls;
using Glyph = Lucide.Avalonia.LucideIconKind;

namespace ChatAtlas.Desktop.Views;

internal sealed class DateDialog : ViewerDialog
{
    private readonly ChatNavigator _nav;
    private readonly DateOnly[] _months;
    private readonly Dictionary<DateOnly, int> _days;
    private readonly ComboBox _picker;
    private readonly Button _previous;
    private readonly Button _next;
    private readonly Grid _calendar = new()
    {
        ColumnDefinitions = new("*,*,*,*,*,*,*"),
        RowDefinitions = new("26,40,40,40,40,40,40"),
        ColumnSpacing = 3,
        RowSpacing = 3
    };

    public DateDialog(ChatNavigator nav, DateOnly? visible) : base("Перейти к дате", Glyph.CalendarDays, 415)
    {
        _nav = nav;
        _days = nav.Chat.Messages.GroupBy(m => m.Day).ToDictionary(g => g.Key, g => g.Count());
        _months = nav.Chat.Days.Select(d => new DateOnly(d.Year, d.Month, 1)).Distinct().ToArray();
        var current = nav.Filter.From ?? visible ?? nav.Chat.Days[0];
        var month = new DateOnly(current.Year, current.Month, 1);
        _picker = new ComboBox
        {
            ItemsSource = _months.Select(m => CultureInfo.CurrentCulture.TextInfo.ToTitleCase(m.ToString("MMMM yyyy"))).ToArray(),
            SelectedIndex = Math.Max(0, Array.IndexOf(_months, month)),
            HorizontalAlignment = HorizontalAlignment.Stretch
        };
        _previous = Ui.IconButton(Glyph.ChevronLeft, () => _picker.SelectedIndex--, "Предыдущий месяц с сообщениями");
        _next = Ui.IconButton(Glyph.ChevronRight, () => _picker.SelectedIndex++, "Следующий месяц с сообщениями");
        Body.Children.Add(new Grid
        {
            ColumnDefinitions = new("Auto,*,Auto"),
            ColumnSpacing = 9,
            Children = { _previous, _picker.At(1), _next.At(2) }
        });
        Body.Children.Add(_calendar);
        Body.Children.Add(Ui.Label("Выделены дни, в которые есть сообщения.", 13, Ui.Brush("Muted")));
        _picker.SelectionChanged += (_, _) => RenderDays();
        RenderDays();
        Actions.Children.Add(Ui.ActionButton("Все даты", () => Close(nav.Filter with { From = null, To = null })));
        Accept("Весь месяц", () => Close(nav.Filter.Month(_months[_picker.SelectedIndex])), cancel: false);
    }

    private void RenderDays()
    {
        int index = _picker.SelectedIndex;
        if (index < 0) return;
        _previous.IsEnabled = index > 0;
        _next.IsEnabled = index < _months.Length - 1;
        var start = _months[index];
        _calendar.Children.Clear();
        int column = 0;
        foreach (var day in new[] { "Пн", "Вт", "Ср", "Чт", "Пт", "Сб", "Вс" })
        {
            var label = Ui.Label(day, 12, Ui.Brush("Muted"), FontWeight.SemiBold);
            label.HorizontalAlignment = HorizontalAlignment.Center;
            _calendar.Children.Add(label.At(column++));
        }

        int offset = ((int)start.DayOfWeek + 6) % 7;
        for (int i = 0; i < DateTime.DaysInMonth(start.Year, start.Month); i++)
        {
            var date = start.AddDays(i);
            bool active = _days.TryGetValue(date, out int count);
            bool chosen = _nav.Filter.From == date && _nav.Filter.To == date;
            var button = Ui.ActionButton(date.Day.ToString(), () => Close(_nav.Filter.Day(date)),
                active ? Ui.Count(count, "сообщение", "сообщения", "сообщений") : null,
                active ? "active" : "");
            if (chosen) { button.Background = Ui.Brush("Brand"); button.Foreground = Brushes.White; }
            button.IsEnabled = active;
            button.Padding = new Thickness(0);
            button.HorizontalAlignment = HorizontalAlignment.Stretch;
            button.VerticalAlignment = VerticalAlignment.Stretch;
            _calendar.Children.Add(button.At((offset + i) % 7, 1 + (offset + i) / 7));
        }
    }
}
