using System.Text.RegularExpressions;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.Documents;
using Avalonia.Input;
using Avalonia.Interactivity;
using Avalonia.Layout;
using Avalonia.Media;
using ChatAtlas.Core.Model;
using Icon = Lucide.Avalonia.LucideIconKind;

namespace ChatAtlas.Desktop.Controls;

/// <summary>Render the exported text as runs, never as HTML or XAML.</summary>
internal sealed partial class MessageText(MessageContext context, ChatMessage message)
{
    internal static readonly FontFamily Mono = new("Cascadia Mono, Consolas, Noto Sans Mono, DejaVu Sans Mono, monospace");
    private static readonly Cursor Hand = new(StandardCursorType.Hand);
    private readonly string _query = context.Session.Navigator.Filter.Query;
    private readonly int _fontSize = context.Session.Preferences.FontSize;
    private const string Fence = "\u0060\u0060\u0060";
    private const string TimeSpace = "\u00a0\u00a0\u00a0\u00a0\u00a0\u00a0\u00a0\u00a0\u00a0\u00a0\u00a0\u00a0";

    [GeneratedRegex(@"(\x60[^\x60\n]+\x60)|(?<!\w)(\*[^*\n]+\*|_[^_\n]+_|~[^~\n]+~)(?!\w)")]
    private static partial Regex InlineStyle();

    [GeneratedRegex("""//[^\n]*|"(?:\\.|[^"\\])*"|\b(?:async|await|var|int|public|private|internal|bool|string|void|new|null|return|class|static|using|if|else|true|false|foreach|in|Task)\b|\b\d+\b""")]
    private static partial Regex Syntax();

    public void AddTo(StackPanel parent)
    {
        string text = message.Text;
        int offset = 0;
        while (offset < text.Length)
        {
            int open = text.IndexOf(Fence, offset, StringComparison.Ordinal);
            int close = open < 0 ? -1 : text.IndexOf(Fence, open + 3, StringComparison.Ordinal);
            if (close < 0)
            {
                parent.Children.Add(Paragraph(text[offset..].Trim('\n'), reserveTime: true));
                return;
            }

            var before = text[offset..open].Trim('\n');
            if (before.Length > 0) parent.Children.Add(Paragraph(before));
            var code = text[(open + 3)..close];
            int newline = code.IndexOf('\n');
            string language = "";
            if (newline is >= 0 and <= 16 && code[..newline].All(c => char.IsAsciiLetterOrDigit(c) || c is '#' or '+'))
            {
                language = code[..newline];
                code = code[(newline + 1)..];
            }
            parent.Children.Add(CodeBlock(code.TrimEnd('\n'), language));
            offset = close + 3;
        }
        parent.Children.Add(Ui.Label("", 13));
    }

    public SelectableTextBlock Paragraph(string text, bool reserveTime = false)
    {
        var control = new SelectableTextBlock
        {
            ContextMenu = null,
            ContextFlyout = null,
            TextWrapping = TextWrapping.Wrap,
            FontSize = _fontSize,
            LineHeight = Math.Ceiling(_fontSize * 1.4),
            Foreground = Ui.Brush(message.IsDeleted ? "Muted" : "Ink"),
            FontStyle = message.IsDeleted ? FontStyle.Italic : FontStyle.Normal
        };
        var inlines = control.Inlines!;
        List<(int Start, int End, string Url)> links = [];
        int position = 0;
        void AddText(string part)
        {
            int i = 0;
            foreach (Match m in InlineStyle().Matches(part))
            {
                position += AddRuns(inlines, part[i..m.Index]);
                position += AddRuns(inlines, m.Value[1..^1], m.Value[0]);
                i = m.Index + m.Length;
            }
            position += AddRuns(inlines, part[i..]);
        }

        int start = 0;
        foreach (var url in message.Links)
        {
            int index = text.IndexOf(url, start, StringComparison.Ordinal);
            if (index < 0) continue;
            AddText(text[start..index]);
            links.Add((position, position + url.Length, url));
            position += AddRuns(inlines, url, 'L');
            start = index + url.Length;
        }
        AddText(text[start..]);
        if (reserveTime) inlines.Add(new Run(TimeSpace) { FontSize = 13 });

        if (links.Count > 0)
        {
            string? LinkAt(Point point)
            {
                // A wrapped URL may occupy more than one line.
                foreach (var (from, to, url) in links)
                    if (control.TextLayout.HitTestTextRange(from, to - from).Any(rect => rect.Contains(point)))
                        return url;
                return null;
            }
            control.PointerMoved += (_, e) => control.Cursor = LinkAt(e.GetPosition(control)) is null
                ? Cursor.Default : Hand;
            // SelectableTextBlock consumes taps during text selection. Follow only
            // a primary-button click that starts and ends on the same link.
            Point? press = null;
            control.AddHandler(InputElement.PointerPressedEvent, (_, e) =>
            {
                press = e.GetCurrentPoint(control).Properties.IsLeftButtonPressed ? e.GetPosition(control) : null;
            }, RoutingStrategies.Tunnel);
            control.AddHandler(InputElement.PointerReleasedEvent, (_, e) =>
            {
                var startPoint = press;
                press = null;
                var point = e.GetPosition(control);
                if (e.InitialPressMouseButton == MouseButton.Left && startPoint is { } down
                    && double.Hypot(point.X - down.X, point.Y - down.Y) < 5 && string.IsNullOrEmpty(control.SelectedText)
                    && LinkAt(point) is { } url && LinkAt(down) == url)
                    context.OpenLink(url);
            }, RoutingStrategies.Bubble, handledEventsToo: true);
        }
        return control;
    }

    internal int AddRuns(InlineCollection target, string value, char style = ' ', IBrush? color = null)
    {
        int position = 0;
        while (position < value.Length)
        {
            int hit = _query.Length == 0 ? -1 : value.IndexOf(_query, position, StringComparison.OrdinalIgnoreCase);
            bool highlight = hit == position;
            int end = highlight ? hit + _query.Length : hit < 0 ? value.Length : hit;
            var run = new Run(value[position..end]);
            if (color != null) run.Foreground = color;
            switch (style)
            {
                case '*': run.FontWeight = FontWeight.Bold; break;
                case '_': run.FontStyle = FontStyle.Italic; break;
                case '~': run.TextDecorations = TextDecorations.Strikethrough; break;
                case '\u0060': run.FontFamily = Mono; run.Background = Ui.Brush("Code"); break;
                case 'L': run.Foreground = Ui.Brush("Link"); run.TextDecorations = TextDecorations.Underline; break;
            }
            if (highlight)
            {
                run.Background = Ui.Brush("Match");
                run.Foreground = Brushes.Black;
            }
            target.Add(run);
            position = end;
        }
        return value.Length;
    }

    private Border CodeBlock(string code, string language)
    {
        var source = new SelectableTextBlock
        {
            ContextMenu = null,
            ContextFlyout = null,
            FontFamily = Mono,
            FontSize = _fontSize - 1,
            TextWrapping = TextWrapping.Wrap,
            LineHeight = _fontSize + 6,
            Margin = new Thickness(0, 3, 0, 4)
        };
        int offset = 0;
        foreach (Match match in Syntax().Matches(code))
        {
            AddRuns(source.Inlines!, code[offset..match.Index]);
            var color = match.Value[0] switch
            {
                '/' => Ui.Brush("Muted"),
                '"' => Ui.AuthorColor(3),
                >= '0' and <= '9' => Ui.AuthorColor(4),
                _ => Ui.Brush("Link")
            };
            AddRuns(source.Inlines!, match.Value, color: color);
            offset = match.Index + match.Length;
        }
        AddRuns(source.Inlines!, code[offset..]);
        var copy = Ui.IconButton(Icon.Copy, () => context.Copy(code), "Копировать код", 15);
        copy.Height = copy.Width = 28;
        var title = Ui.Label(language switch { "" => "Код", "csharp" => "C#", _ => language },
            12, Ui.Brush("Muted"), FontWeight.SemiBold);
        var header = new Grid { ColumnDefinitions = new("*,Auto"), Children = { title, copy.At(1) } };
        return new Border
        {
            Background = Ui.Brush("Code"),
            Padding = new(11, 3, 8, 6),
            CornerRadius = new(8),
            Child = new StackPanel { Children = { header, source } }
        };
    }
}
