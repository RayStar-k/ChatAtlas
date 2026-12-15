using Avalonia;
using Avalonia.Automation;
using Avalonia.Controls;
using Avalonia.Layout;
using Avalonia.Media;
using Avalonia.Styling;
using Lucide.Avalonia;
using Icon = Lucide.Avalonia.LucideIconKind;

namespace ChatAtlas.Desktop.Controls;

internal static class Ui
{
    internal static bool Dark => Application.Current?.ActualThemeVariant == ThemeVariant.Dark;

    public static IBrush Brush(string key)
    {
        var app = Application.Current!;
        return app.TryGetResource(key, app.ActualThemeVariant, out var value) && value is IBrush brush
            ? brush : throw new InvalidOperationException($"Не найден цвет {key}.");
    }

    public static LucideIcon Symbol(Icon icon, double size = 19, IBrush? color = null)
    {
        var result = new LucideIcon
        {
            Kind = icon,
            Size = size,
            StrokeWidth = 1.8,
            HorizontalAlignment = HorizontalAlignment.Center,
            VerticalAlignment = VerticalAlignment.Center
        };
        if (color != null) result.Foreground = color;
        return result;
    }

    public static TextBlock Label(string text, double size = 14, IBrush? color = null, FontWeight? weight = null)
    {
        var result = new TextBlock { Text = text, FontSize = size, VerticalAlignment = VerticalAlignment.Center };
        if (color != null) result.Foreground = color;
        if (weight != null) result.FontWeight = weight.Value;
        return result;
    }

    public static T At<T>(this T control, int column, int row = 0) where T : Control
    {
        Grid.SetColumn(control, column);
        Grid.SetRow(control, row);
        return control;
    }

    public static StackPanel Row(double gap, params Control[] children)
    {
        var row = new StackPanel
        {
            Orientation = Orientation.Horizontal,
            Spacing = gap,
            VerticalAlignment = VerticalAlignment.Center
        };
        foreach (var child in children) row.Children.Add(child);
        return row;
    }

    public static Button ActionButton(object content, Action click, string? tooltip = null, string style = "")
    {
        var button = new Button { Content = content, Classes = { "flat" } };
        if (style.Length > 0) button.Classes.Add(style);
        if (tooltip is not null)
        {
            ToolTip.SetTip(button, tooltip);
            AutomationProperties.SetName(button, tooltip);
        }
        button.Click += (_, _) => click();
        return button;
    }

    public static Button IconButton(Icon icon, Action click, string hint, double size = 18) =>
        ActionButton(Symbol(icon, size), click, hint, "icon");

    public static MenuItem Item(string title, Icon icon, Action click, string? shortcut = null)
    {
        var item = new MenuItem { Header = title, Icon = Symbol(icon, 17) };
        if (shortcut is not null) item.InputGesture = Avalonia.Input.KeyGesture.Parse(shortcut);
        item.Click += (_, _) => click();
        return item;
    }

    public static string Count(int n, string one, string few, string many) => n + " " +
        (n % 100 is >= 11 and <= 14 ? many : (n % 10) switch { 1 => one, >= 2 and <= 4 => few, _ => many });

    public static string Size(long bytes) => bytes switch
    {
        < 1024 => $"{bytes} Б",
        < 1048576 => $"{bytes / 1024.0:0.#} КБ",
        _ => $"{bytes / 1048576.0:0.#} МБ"
    };

    // The same participant keeps their colour in the conversation, filters and participant list.
    private static readonly (string Fill, string Text, string Night)[] Swatches =
    [
        ("#DFE9FF", "#3354A0", "#AAC7FF"), ("#FAE3EE", "#A13168", "#FFB2D7"),
        ("#DDF4EE", "#006952", "#7DE1C6"), ("#FBE6CD", "#974913", "#FFC689"),
        ("#ECE4FF", "#6741A6", "#D1BAFF"), ("#D6F1F8", "#03687C", "#8ED8EB"),
        ("#FCE0DC", "#A63532", "#FFAEA5")
    ];

    public static IBrush AuthorColor(int index)
    {
        var colors = Swatches[index % Swatches.Length];
        return SolidColorBrush.Parse(Dark ? colors.Night : colors.Text);
    }

    public static Border Avatar(string name, int index, int size = 32)
    {
        var colors = Swatches[index % Swatches.Length];
        var words = name.Split(' ', StringSplitOptions.RemoveEmptyEntries);
        string initials;
        if (name.StartsWith('+') && name.Count(char.IsDigit) >= 2)
            initials = string.Concat(name.Where(char.IsDigit).TakeLast(2));
        else
            initials = string.Concat(words.Take(2).Select(w =>
                System.Globalization.StringInfo.GetNextTextElement(w))).ToUpperInvariant();
        var text = Label(initials, Math.Round(size * .38), SolidColorBrush.Parse(colors.Text), FontWeight.SemiBold);
        text.HorizontalAlignment = HorizontalAlignment.Center;
        return new Border
        {
            Width = size,
            Height = size,
            CornerRadius = new(size / 2.0),
            Background = SolidColorBrush.Parse(colors.Fill),
            Child = text,
            VerticalAlignment = VerticalAlignment.Center
        };
    }
}
