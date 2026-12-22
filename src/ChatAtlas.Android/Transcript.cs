using System.Globalization;
using Android.Text;
using Android.Text.Style;

namespace ChatAtlas.Mobile;

public partial class MainActivity
{
    private static readonly CultureInfo Russian = CultureInfo.GetCultureInfo("ru-RU");
    private static readonly Color[] AuthorColors =
        [Accent, Color.ParseColor("#936024"), Color.ParseColor("#31639D"), Color.ParseColor("#8B4675")];
    private readonly Dictionary<string, Bitmap> _thumbnails = [];

    private sealed class Transcript(MainActivity screen) : BaseAdapter<ChatMessage>
    {
        public override int Count => screen._session?.Navigator.Results.Count ?? 0;
        public override ChatMessage this[int position] => screen.Nav.Results[position];
        public override long GetItemId(int position) => this[position].Id;
        public override View GetView(int position, View? convertView, ViewGroup? parent)
        {
            var row = convertView as LinearLayout ?? screen.Stack();
            row.RemoveAllViews();
            screen.BindMessage(row, this[position], position == 0 || this[position - 1].Day != this[position].Day);
            return row;
        }
    }

    private void BindMessage(LinearLayout row, ChatMessage message, bool firstOfDay)
    {
        Pad(row, 2, 4);
        bool mine = !message.IsSystem && message.Author == _session!.Self;
        var align = message.IsSystem ? GravityFlags.CenterHorizontal : mine ? GravityFlags.Right : GravityFlags.Left;
        if (firstOfDay)
        {
            var day = Label(message.Day.ToString("d MMMM yyyy", Russian), 12, Muted, true);
            Pad(day, 9, 6);
            row.AddView(day, new Params(Wrap, Wrap) { Gravity = GravityFlags.CenterHorizontal, BottomMargin = Dp(5) });
        }

        bool marked = Nav.Starred.Contains(message.Id);
        var body = Stack();
        if (!message.IsSystem)
        {
            Pad(body, 13, 9);
            var fill = _context?.Id == message.Id ? Color.ParseColor("#FFEDBB") : mine ? Mint : Color.White;
            body.Background = Rounded(fill, 16);
            var meta = Row();
            var color = mine ? Accent : AuthorColors[(int)((uint)StringComparer.Ordinal.GetHashCode(message.Author!) % AuthorColors.Length)];
            var name = Line(message.Author!, 13, color, true);
            name.Click += (_, _) => Apply(Nav.Filter with { Author = message.Author });
            meta.AddView(name, new Params(0, Wrap, 1));
            meta.AddView(Label((marked ? "  ★   " : "    ") + message.SentAt.ToString("HH:mm"), 11, Muted));
            body.AddView(meta, new Params(Fill, Wrap) { BottomMargin = Dp(3) });
        }

        foreach (var a in message.Attachments)
            AddAttachment(body, a);

        if (message.Poll is { } poll)
        {
            body.AddView(Label(poll.Question, 16, Ink, true));
            foreach (var option in poll.Options)
            {
                var line = Row();
                Pad(line, 0, 5);
                line.AddView(Label(option.Label, 14, Ink), new Params(0, Wrap, 1));
                line.AddView(Label($"   {option.Votes}", 14, Accent, true));
                body.AddView(line);
                var bar = Row();
                bar.SetBackgroundColor(Color.ParseColor("#C4E0DB"));
                bar.WeightSum = Math.Max(1L, poll.TotalVotes);
                var value = new View(this);
                value.SetBackgroundColor(Accent);
                bar.AddView(value, new Params(0, Dp(4), option.Votes));
                body.AddView(bar);
            }
        }
        else if (message.Text.Length > 0)
        {
            var text = Label(message.Text, message.IsSystem ? 13 : 16, message.IsSystem || message.IsDeleted ? Muted : Ink);
            if (message.IsSystem)
            {
                text.Gravity = GravityFlags.Center;
                if (marked) text.Text = "★ " + text.Text;
            }
            if (message.Links.Count > 0) text.SetTextColor(Accent);
            if (message.Text.Contains("```", StringComparison.Ordinal)) text.Typeface = Typeface.Monospace;
            var query = Nav.Filter.Query;
            if (query.Length > 0)
            {
                var raw = text.Text!;
                var span = new SpannableString(raw);
                for (int i = 0, n = 0; n < 100; n++)
                {
                    i = raw.IndexOf(query, i, StringComparison.OrdinalIgnoreCase);
                    if (i < 0) break;
                    span.SetSpan(new BackgroundColorSpan(Color.ParseColor("#FFE2A3")), i, i + query.Length, SpanTypes.ExclusiveExclusive);
                    i += query.Length;
                }
                text.TextFormatted = span;
            }
            body.AddView(text);
        }
        row.AddView(body, new Params(Fill, Wrap)
        {
            Gravity = align, LeftMargin = Dp(mine ? 42 : message.IsSystem ? 12 : 0),
            RightMargin = Dp(!mine && !message.IsSystem ? 42 : message.IsSystem ? 12 : 0)
        });
    }

    private void AddAttachment(LinearLayout body, Attachment attachment)
    {
        var file = _session!.Archive.Find(attachment);
        string label = attachment.Kind switch
        {
            MediaKind.Photo => "Фото", MediaKind.Audio => "▶  Аудио", MediaKind.Video => "▶  Видео", _ => "Файл"
        };
        if (file is null)
        {
            body.AddView(Label(label + " · нет в экспорте", 14, Muted));
            return;
        }
        View button;
        if (attachment.Kind == MediaKind.Photo && !_session.Archive.Source.EndsWith(".zip", StringComparison.OrdinalIgnoreCase))
        {
            if (!_thumbnails.TryGetValue(file.Name, out var bitmap) && BitmapFactory.DecodeFile(file.GetPath()) is { } photo)
                _thumbnails[file.Name] = bitmap = photo;
            var image = new ImageView(this) { ContentDescription = file.Name };
            image.SetImageBitmap(bitmap);
            image.SetScaleType(ImageView.ScaleType.CenterCrop);
            button = image;
        }
        else
        {
            button = Line($"{label}   ·   {file.Name}", 14, Accent, true);
            button.Background = Rounded(Color.ParseColor("#E2F2EC"), 10);
            Pad(button, 10, 10);
        }
        button.Click += (_, _) => Preview(attachment.Kind, file);
        button.LongClick += (_, _) => SaveAttachment(file);
        body.AddView(button, new Params(Fill, button is ImageView ? Dp(170) : Wrap) { TopMargin = Dp(3), BottomMargin = Dp(4) });
    }

    private void MessageMenu(ChatMessage message)
    {
        if (_busy) return;
        var choices = new List<(string Name, Action Run)>();
        if (Nav.Filter != ChatFilter.Empty)
            choices.Add(("Показать в переписке", () =>
            {
                _context = (Nav.Filter, message.Id);
                Apply(ChatFilter.Empty, message.Id, context: true);
            }));
        foreach (var url in message.Links)
            choices.Add(("Открыть " + url, () =>
            {
                try { StartActivity(new Intent(Intent.ActionView, Uri.Parse(url))); }
                catch (ActivityNotFoundException) { Hint("Не найден браузер"); }
            }));
        foreach (var item in message.Attachments)
            if (_session!.Archive.Find(item) is { } file)
            {
                choices.Add(("Открыть " + file.Name, () => Preview(item.Kind, file)));
                choices.Add(("Сохранить " + file.Name, () => SaveAttachment(file)));
            }
        choices.Add((Nav.Starred.Contains(message.Id) ? "Убрать закладку" : "Добавить закладку", () =>
        {
            Nav.ToggleStar(message.Id);
            BindFilters();
            _adapter.NotifyDataSetChanged();
        }));
        choices.Add(("Скопировать текст", () =>
        {
            var clipboard = (Android.Content.ClipboardManager)GetSystemService(ClipboardService)!;
            clipboard.PrimaryClip = ClipData.NewPlainText("ChatAtlas", message.OriginalText);
            if (!OperatingSystem.IsAndroidVersionAtLeast(33)) Hint("Скопировано");
        }));
        if (message.Author != null)
            choices.Add(("Сообщения автора", () => Apply(Nav.Filter with { Author = message.Author })));
        Pick($"{message.Author ?? "Событие"} · {message.SentAt:dd.MM.yyyy HH:mm}", choices.Select(o => o.Name).ToArray(),
            i => choices[i].Run());
    }
}
