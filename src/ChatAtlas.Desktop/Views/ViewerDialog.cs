using Avalonia;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Layout;
using Avalonia.Media;
using ChatAtlas.Desktop.Controls;
using Glyph = Lucide.Avalonia.LucideIconKind;

namespace ChatAtlas.Desktop.Views;

internal class ViewerDialog : Window
{
    public StackPanel Body { get; } = new() { Spacing = 14, Focusable = true };
    public StackPanel Actions { get; } = new()
    {
        Orientation = Orientation.Horizontal,
        HorizontalAlignment = HorizontalAlignment.Right,
        Spacing = 9,
        Margin = new(0, 20, 0, 0)
    };

    public ViewerDialog(string title, Glyph glyph, double width = 460)
    {
        Title = $"{title} — ChatAtlas";
        Width = width;
        SizeToContent = SizeToContent.Height;
        WindowStartupLocation = WindowStartupLocation.CenterOwner;
        CanResize = false;
        ShowInTaskbar = false;

        var header = Ui.Row(12, Ui.Symbol(glyph, 24, Ui.Brush("AccentInk")),
            Ui.Label(title, 20, weight: FontWeight.SemiBold));
        header.Margin = new(0, 0, 0, 20);
        Content = new StackPanel
        {
            Margin = new(25, 24),
            Children = { header, new ScrollViewer { Content = Body, MaxHeight = 450 }, Actions }
        };
        Opened += (_, _) => Body.Focus();
        Loaded += (_, _) => Activate();
        KeyDown += (_, e) => { if (e.Key == Key.Escape) Close(); };
    }

    protected override void OnOpened(EventArgs e)
    {
        base.OnOpened(e);
        if (Owner is Window owner && Content is StackPanel container && container.Children[1] is ScrollViewer body)
            body.MaxHeight = Math.Clamp(owner.Bounds.Height - 188, 235, 450);
    }

    public void AddField(string title, Control control)
    {
        Body.Children.Add(new StackPanel
        {
            Spacing = 7,
            Children = { Ui.Label(title, weight: FontWeight.Medium), control }
        });
    }

    public void Accept(string label, Action accept, bool cancel = true)
    {
        if (cancel) Actions.Children.Add(Ui.ActionButton("Отмена", Close));
        var button = Ui.ActionButton(label, accept, style: "primary");
        button.IsDefault = true;
        Actions.Children.Add(button);
    }
}
