global using Android.App;
global using Android.Content;
global using Android.Graphics;
global using Android.Views;
global using Android.Widget;
global using ChatAtlas.Core.Model;
global using ChatAtlas.Core.Navigation;
global using ChatAtlas.Core.Storage;
global using Params = Android.Widget.LinearLayout.LayoutParams;
global using Path = System.IO.Path;
global using Uri = Android.Net.Uri;
using Android.Content.PM;
using Android.Graphics.Drawables;
using Android.OS;
using Android.Text;
using Android.Views.InputMethods;

namespace ChatAtlas.Mobile;

[Activity(MainLauncher = true, Exported = true, WindowSoftInputMode = SoftInput.AdjustResize | SoftInput.StateHidden,
    ConfigurationChanges = ConfigChanges.Orientation | ConfigChanges.ScreenSize | ConfigChanges.KeyboardHidden)]
public partial class MainActivity : Activity
{
    private const int Fill = ViewGroup.LayoutParams.MatchParent, Wrap = ViewGroup.LayoutParams.WrapContent;
    private static readonly Color Ink = Color.ParseColor("#19302E"), Muted = Color.ParseColor("#546E69"),
        Accent = Color.ParseColor("#087663"), Mint = Color.ParseColor("#D7F3E9"), Mist = Color.ParseColor("#EFF4F2");
    private static readonly string[] Sections =
        ["Все", "Закладки", "Фото", "Видео", "Аудио", "Файлы", "Ссылки", "Опросы", "События", "Удалённые"];
    private ChatSession? _session;
    private ChatNavigator Nav => _session!.Navigator;
    private TextView _title = null!, _detail = null!, _active = null!, _empty = null!;
    private LinearLayout _chips = null!, _filters = null!;
    private EditText _search = null!;
    private ListView _list = null!;
    private ProgressBar _loading = null!;
    private Transcript _adapter = null!;
    private (ChatFilter Filter, int Id)? _context;
    private bool _updating, _busy;
    private int _revision;

    protected override void OnCreate(Bundle? savedInstanceState)
    {
        base.OnCreate(savedInstanceState);
        var page = Stack();
        page.SetBackgroundColor(Color.White);
        page.SetFitsSystemWindows(true);

        var header = Row();
        Pad(header, 16, 11);
        var logo = new ImageView(this) { ContentDescription = "О ChatAtlas" };
        logo.SetImageResource(Resource.Drawable.chatatlas);
        logo.Click += (_, _) => Credits();
        header.AddView(logo, Dp(40), Dp(40));

        var identity = Stack();
        Pad(identity, 10, 0);
        identity.AddView(_title = Line("ChatAtlas", 17, Ink, true));
        identity.AddView(_detail = Line("Навигатор по чатам", 12, Muted));
        identity.Click += (_, _) => Authors();
        header.AddView(identity, new Params(0, Wrap, 1));
        header.AddView(ActionLabel("Открыть", OpenMenu, true));
        page.AddView(header);

        var tools = Row();
        Pad(tools, 14, 0);
        _search = new EditText(this)
        {
            Hint = "Поиск по переписке", TextSize = 15, Background = Rounded(Mist, 13),
            ImeOptions = ImeAction.Search, InputType = InputTypes.ClassText | InputTypes.TextFlagNoSuggestions
        };
        _search.SetSingleLine();
        _search.SetTextColor(Ink);
        _search.SetHintTextColor(Muted);
        Pad(_search, 14, 7);
        _search.TextChanged += async (_, _) =>
        {
            if (_updating || _session is null) return;
            var revision = ++_revision;
            await Task.Delay(170);
            if (revision == _revision && !IsDestroyed) Apply(Nav.Filter with { Query = _search.Text ?? "" }, typing: true);
        };
        _search.EditorAction += (_, e) => { HideKeyboard(); e.Handled = true; };
        tools.AddView(_search, new Params(0, Dp(43), 1));
        tools.AddView(ActionLabel("Автор", Authors), new Params(Wrap, Dp(43)) { LeftMargin = Dp(7) });
        tools.AddView(ActionLabel("Дата", Dates), new Params(Wrap, Dp(43)) { LeftMargin = Dp(7) });
        page.AddView(tools);

        var scroll = new HorizontalScrollView(this) { HorizontalScrollBarEnabled = false };
        _chips = Row();
        Pad(_chips, 14, 9);
        scroll.AddView(_chips);
        page.AddView(scroll);
        _filters = Row();
        Pad(_filters, 14, 5);
        _filters.SetBackgroundColor(Mint);
        _filters.Visibility = ViewStates.Gone;
        _filters.AddView(_active = Line("", 13, Ink, true), new Params(0, Wrap, 1));
        var clear = ActionLabel("Сбросить", () =>
        {
            if (_context is { } saved) Apply(saved.Filter, saved.Id);
            else Apply(ChatFilter.Empty);
        });
        _filters.AddView(clear);
        page.AddView(_filters);

        _loading = new ProgressBar(this, null, Android.Resource.Attribute.ProgressBarStyleHorizontal)
            { Indeterminate = true, Visibility = ViewStates.Gone };
        page.AddView(_loading, Fill, Dp(4));
        _list = new ListView(this) { Divider = null, DividerHeight = 0 };
        _list.SetBackgroundColor(Mist);
        Pad(_list, 10, 6);
        _list.SetClipToPadding(false);
        _list.Adapter = _adapter = new Transcript(this);
        _list.ItemClick += (_, e) => MessageMenu(Nav.Results[e.Position]);
        _list.Touch += (_, e) => { if (_search.HasFocus) HideKeyboard(); e.Handled = false; };
        _empty = Label("Открываем чат…", 16, Muted);
        _empty.SetBackgroundColor(Mist);
        _empty.Gravity = GravityFlags.Center;
        page.AddView(_list, new Params(Fill, 0, 1));
        page.AddView(_empty, new Params(Fill, 0, 1));
        _list.EmptyView = _empty;
        SetContentView(page);
        page.RequestFocus();
        LoadChat("Karelia");
    }

    private void Apply(ChatFilter filter, int? id = null, bool typing = false, bool context = false)
    {
        if (_session is null) return;
        ++_revision;
        if (!context) _context = null;
        if (!typing)
        {
            HideKeyboard();
            _updating = true;
            _search.Text = filter.Query;
            _updating = false;
        }
        Nav.Apply(filter, id);
        BindFilters();
        _adapter.NotifyDataSetChanged();
        _list.SetSelection(Math.Max(0, Nav.Position));
    }

    private void BindFilters()
    {
        var f = Nav.Filter;
        _title.Text = Nav.Chat.Title;
        _detail.Text = $"Участники · {Nav.Chat.Participants.Count}     Сообщения · {Nav.Chat.Messages.Count}";
        _empty.Text = "Ничего не найдено\nПопробуйте изменить фильтры";
        _chips.RemoveAllViews();
        foreach (Section s in new[] { Section.All, Section.Photos, Section.Videos, Section.Audio, Section.Files,
                     Section.Links, Section.Polls, Section.Starred, Section.Events, Section.Deleted })
        {
            int count = s == Section.Starred ? Nav.Starred.Count : Nav.Chat.Counts[s];
            var chip = ActionLabel($"{Sections[(int)s]}  {count}", () => Apply(Nav.Filter with { Section = s }), f.Section == s);
            chip.TextSize = 13;
            _chips.AddView(chip, new Params(Wrap, Dp(35)) { RightMargin = Dp(6) });
        }
        _filters.Visibility = f == ChatFilter.Empty && _context is null ? ViewStates.Gone : ViewStates.Visible;
        _active.Text = _context is not null ? "Сообщение в переписке" :
            string.Join("  ·  ", new[] { $"Найдено {Nav.Results.Count}", f.Author,
                f.From?.ToString(f.From == f.To ? "dd.MM.yyyy" : "MM.yyyy") }.Where(s => s != null));
        ((TextView)_filters.GetChildAt(1)!).Text = _context is null ? "Сбросить" : "К результатам";
    }

    private void Authors()
    {
        if (_session is null) return;
        var people = Nav.Chat.Participants;
        Pick("Участники", ["Все авторы", .. people.Select(p => $"{p.Name}   ·   {p.MessageCount}")],
            i => Apply(Nav.Filter with { Author = i == 0 ? null : people[i - 1].Name }));
    }

    private void Dates()
    {
        if (_session is null) return;
        var months = Nav.Chat.Days.GroupBy(d => (d.Year, d.Month)).ToList();
        Pick("Когда написано", ["Все даты", .. months.Select(g => g.First().ToString("MMMM yyyy", Russian))], i =>
        {
            if (i == 0) { Apply(Nav.Filter with { From = null, To = null }); return; }
            var days = months[i - 1].ToList();
            Pick("Дни с сообщениями", ["Весь месяц", .. days.Select(d => d.ToString("d MMMM, dddd", Russian))],
                j => Apply(j == 0 ? Nav.Filter.Month(days[0]) : Nav.Filter.Day(days[j - 1])));
        });
    }

    private void HideKeyboard()
    {
        _search.ClearFocus();
        (GetSystemService(InputMethodService) as InputMethodManager)?.HideSoftInputFromWindow(_search.WindowToken, 0);
    }

    private void Pick(string title, string[] items, Action<int> action) =>
        new AlertDialog.Builder(this).SetTitle(title)!.SetItems(items, (_, e) => action(e.Which))!
            .SetNegativeButton("Отмена", (_, _) => { })!.Show();

    private void Info(string title, string message) =>
        new AlertDialog.Builder(this).SetTitle(title)!.SetMessage(message)!.SetPositiveButton("Закрыть", (_, _) => { })!.Show();

    private void Hint(string text) => Toast.MakeText(this, text, ToastLength.Short)!.Show();
    private int Dp(int value) => (int)Math.Round(value * Resources!.DisplayMetrics!.Density);
    private void Pad(View view, int x, int y) => view.SetPadding(Dp(x), Dp(y), Dp(x), Dp(y));
    private LinearLayout Stack() => new(this) { Orientation = Orientation.Vertical };
    private LinearLayout Row()
    {
        var row = new LinearLayout(this) { Orientation = Orientation.Horizontal };
        row.SetGravity(GravityFlags.CenterVertical);
        return row;
    }

    private GradientDrawable Rounded(Color fill, int radius)
    {
        var shape = new GradientDrawable();
        shape.SetColor(fill);
        shape.SetCornerRadius(Dp(radius));
        return shape;
    }

    private TextView Label(string text, int size, Color color, bool bold = false)
    {
        var label = new TextView(this) { Text = text, TextSize = size };
        label.SetTextColor(color);
        if (bold) label.SetTypeface(Typeface.Default, TypefaceStyle.Bold);
        return label;
    }

    private TextView Line(string text, int size, Color color, bool bold = false)
    {
        var label = Label(text, size, color, bold);
        label.SetSingleLine();
        label.Ellipsize = TextUtils.TruncateAt.End;
        return label;
    }

    private TextView ActionLabel(string text, Action action, bool active = false)
    {
        var button = Line(text, 14, active ? Color.White : Accent, true);
        button.Background = Rounded(active ? Accent : Mist, 13);
        button.Gravity = GravityFlags.Center;
        Pad(button, 12, 8);
        button.Click += (_, _) => action();
        return button;
    }
}
