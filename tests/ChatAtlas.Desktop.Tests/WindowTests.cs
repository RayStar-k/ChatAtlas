using Avalonia;
using Avalonia.Automation;
using Avalonia.Controls;
using Avalonia.Headless;
using Avalonia.Headless.XUnit;
using Avalonia.Input;
using Avalonia.Threading;
using Avalonia.VisualTree;
using ChatAtlas.Core.Model;
using ChatAtlas.Core.Navigation;
using ChatAtlas.Core.Storage;
using ChatAtlas.Desktop.Controls;
using ChatAtlas.Desktop.Views;
using ChatAtlas.Desktop.Tests;

[assembly: AvaloniaTestApplication(typeof(TestApp))]

namespace ChatAtlas.Desktop.Tests;

public static class TestApp
{
    public static AppBuilder BuildAvaloniaApp() => AppBuilder.Configure<App>()
        .WithInterFont().UseSkia().UseHeadless(new AvaloniaHeadlessPlatformOptions { UseHeadlessDrawing = false });
}

public class WindowTests
{
    private static string Sample(string name) => Path.Combine(AppContext.BaseDirectory, "samples", name);

    [AvaloniaFact]
    public async Task StartsWithoutAChatAndOffersOnlyManualOpenActions()
    {
        var window = new MainWindow();
        try
        {
            window.Show();
            await WaitFor(() => !window.FindControl<Border>("Loading")!.IsVisible);
            Assert.Empty(window.OwnedWindows);
            Assert.Equal(0, window.FindControl<ListBox>("Messages")!.ItemCount);
            Assert.True(window.FindControl<StackPanel>("Welcome")!.IsVisible);
            Assert.False(window.FindControl<Border>("ChatHeader")!.IsVisible);
            var menu = Assert.IsType<MenuFlyout>(window.FindControl<Button>("OpenButton")!.Flyout);
            Assert.Equal(["Файл TXT или ZIP…", "Папка экспорта…", "Загрузить сеанс…"],
                menu.Items.OfType<MenuItem>().Select(item => item.Header as string));
            Key(window, PhysicalKey.F1);
            await WaitFor(() => window.OwnedWindows.Count == 1);
            Key(Assert.Single(window.OwnedWindows), PhysicalKey.Escape);
            await WaitFor(() => window.OwnedWindows.Count == 0);
        }
        finally { window.Close(); }
    }

    [AvaloniaFact]
    public async Task InvalidStartupPathLeavesTheViewerEmpty()
    {
        var window = new MainWindow([Sample("missing.txt")]);
        try
        {
            window.Show();
            await WaitFor(() => window.OwnedWindows.Count == 1);
            Key(Assert.Single(window.OwnedWindows), PhysicalKey.Escape);
            await WaitFor(() => !window.FindControl<Border>("Loading")!.IsVisible);
            Assert.True(window.FindControl<StackPanel>("Welcome")!.IsVisible);
            Assert.Equal(0, window.FindControl<ListBox>("Messages")!.ItemCount);
        }
        finally { window.Close(); }
    }

    [AvaloniaFact]
    public async Task SwitchesCategoriesAndRestoresFullConversationWithoutRecyclingErrors()
    {
        var window = new MainWindow([Sample("Karelia")]);
        try
        {
            window.Show();
            var messages = window.FindControl<ListBox>("Messages")!;
            await WaitFor(() => messages.ItemCount == 28);
            Assert.False(window.FindControl<StackPanel>("Welcome")!.IsVisible);
            Assert.True(window.FindControl<Border>("ChatHeader")!.IsVisible);
            var menu = window.FindControl<StackPanel>("MediaSections")!;
            var sections = menu.Children.OfType<Button>().ToArray();
            Assert.Equal(6, sections.Length);
            int[] counts = [2, 1, 1, 1, 2, 2];
            for (int i = 0; i < sections.Length; i++)
            {
                Click(window, sections[i]);
                await WaitFor(() => messages.ItemCount == counts[i]);
            }
            Assert.NotNull(Assert.IsType<ChatMessage>(messages.SelectedItem).Poll);
            Key(window, PhysicalKey.Escape);
            await WaitFor(() => messages.ItemCount == 28);
            Key(window, PhysicalKey.End, RawInputModifiers.Control);
            Assert.Equal(28, Assert.IsType<ChatMessage>(messages.SelectedItem).Id);
        }
        finally { window.Close(); }
    }

    [AvaloniaFact]
    public async Task KeyboardSearchNextAndBookmarkWorkOnOriginalSample()
    {
        var window = new MainWindow([Sample("demo_chat1.txt")]);
        try
        {
            window.Show();
            var messages = window.FindControl<ListBox>("Messages")!;
            await WaitFor(() => messages.ItemCount == 37);
            Key(window, PhysicalKey.F, RawInputModifiers.Control);
            window.KeyTextInput("Where");
            await WaitFor(() => messages.ItemCount == 4);
            Key(window, PhysicalKey.F3);
            Key(window, PhysicalKey.F3);
            Assert.Equal(8, Assert.IsType<ChatMessage>(messages.SelectedItem).Id);
            Key(window, PhysicalKey.D, RawInputModifiers.Control);
            Key(window, PhysicalKey.Escape);
            var buttons = window.FindControl<StackPanel>("MainSections")!.Children;
            Click(window, buttons[1]);
            await WaitFor(() => messages.ItemCount == 1);
            Assert.Equal(8, Assert.IsType<ChatMessage>(messages.SelectedItem).Id);
            Key(window, PhysicalKey.D, RawInputModifiers.Control);
            await WaitFor(() => window.FindControl<Border>("Empty")!.IsVisible);
        }
        finally { window.Close(); }
    }

    [AvaloniaFact]
    public async Task ReopeningASessionRestoresPartialScrollAndBookmarkIndependentlyOfSelection()
    {
        var folder = Directory.CreateTempSubdirectory("ChatAtlasWindow-");
        var path = Path.Combine(folder.FullName, "session.json");
        using var session = ChatSession.Open(LaunchArguments.Parse([Sample("Karelia")]));
        session.Navigator.Select(4);
        session.Navigator.ToggleStar(4);
        SessionStore.Save(path, session.Snapshot(4, -68));
        var window = new MainWindow(["--state", path]);
        try
        {
            window.Show();
            var messages = window.FindControl<ListBox>("Messages")!;
            await WaitFor(() => messages.ContainerFromIndex(3)?.TranslatePoint(default, messages)?.Y is >= -69 and <= -67);
            Assert.Equal(5, Assert.IsType<ChatMessage>(messages.SelectedItem).Id);
            Click(window, window.FindControl<StackPanel>("MainSections")!.Children[1]);
            await WaitFor(() => messages.ItemCount == 1);
            Assert.Equal(4, Assert.IsType<ChatMessage>(messages.SelectedItem).Id);
        }
        finally
        {
            window.Close();
            folder.Delete(recursive: true);
        }
    }

    [AvaloniaFact]
    public async Task LinkOpensOnClickButNotOnSelectionOrClickOnOtherText()
    {
        using var session = ChatSession.Open(LaunchArguments.Parse([Sample("Karelia"), "--type", "links"]));
        var message = session.Navigator.Current!;
        List<string> opened = [];
        var context = new MessageContext(session, _ => 0, _ => { }, _ => { }, _ => { }, opened.Add, _ => { });
        var text = new MessageText(context, message).Paragraph(message.Text);
        var window = new Window { Width = 615, Height = 120, Content = text };
        try
        {
            window.Show();
            await WaitFor(() => text.Bounds.Width > 0);
            var above = text.TranslatePoint(new Point(18, 8), window)!.Value;
            var link = text.TranslatePoint(new Point(18, text.LineHeight + 8), window)!.Value;
            window.MouseDown(above, MouseButton.Left);
            window.MouseUp(above, MouseButton.Left);
            Assert.Empty(opened);
            window.MouseDown(link, MouseButton.Left);
            window.MouseUp(link, MouseButton.Left);
            Assert.Equal(Assert.Single(message.Links), Assert.Single(opened));
            var end = link + new Point(85, 0);
            window.MouseDown(link, MouseButton.Left);
            window.MouseMove(end);
            window.MouseUp(end, MouseButton.Left);
            Assert.Single(opened);
        }
        finally { window.Close(); }
    }

    [AvaloniaFact]
    public async Task PhotoPreviewHasAnImageAndEscapeClosesItWithoutAnotherClick()
    {
        var window = new MainWindow([Sample("Karelia"), "--type", "photos"]);
        try
        {
            window.Show();
            var messages = window.FindControl<ListBox>("Messages")!;
            await WaitFor(() => messages.ItemCount == 2 && messages.GetVisualDescendants().OfType<Image>().Any());
            var open = messages.GetVisualDescendants().OfType<Button>().First(b =>
                AutomationProperties.GetName(b)?.Contains("00000025-PHOTO") == true);
            Click(window, open);
            await WaitFor(() => window.OwnedWindows.Count == 1);
            var preview = Assert.Single(window.OwnedWindows);
            await WaitFor(() => preview.GetVisualDescendants().OfType<Image>().Any(i => i.Source != null));
            Assert.StartsWith("00000025-PHOTO", preview.Title);
            Key(preview, PhysicalKey.Escape);
            await WaitFor(() => window.OwnedWindows.Count == 0);
            Assert.Equal(2, messages.ItemCount);
        }
        finally { window.Close(); }
    }

    [AvaloniaFact]
    public async Task ClickSelectsTextMessageForShortcutAndCanReturnFromItsContext()
    {
        var window = new MainWindow([Sample("Karelia"), "--date", "2025-08-02"]);
        try
        {
            window.Show();
            var messages = window.FindControl<ListBox>("Messages")!;
            await WaitFor(() => messages.ItemCount == 8);
            var third = messages.ContainerFromIndex(2)!;
            Click(window, third.GetVisualDescendants().OfType<SelectableTextBlock>().Single());
            Assert.Equal(3, Assert.IsType<ChatMessage>(messages.SelectedItem).Id);
            Key(window, PhysicalKey.D, RawInputModifiers.Control);
            Click(window, third.GetVisualDescendants().OfType<Button>().Single(b =>
                AutomationProperties.GetName(b) == "Показать в переписке"));
            await WaitFor(() => messages.ItemCount == 28);
            Assert.Equal(3, Assert.IsType<ChatMessage>(messages.SelectedItem).Id);
            Key(window, PhysicalKey.Escape);
            await WaitFor(() => messages.ItemCount == 8);
            Click(window, window.FindControl<StackPanel>("MainSections")!.Children[1]);
            await WaitFor(() => messages.ItemCount == 1);
            Assert.Equal(3, Assert.IsType<ChatMessage>(messages.SelectedItem).Id);
        }
        finally { window.Close(); }
    }

    [AvaloniaFact]
    public async Task CalendarSelectsSingleDayThenWholeMonth()
    {
        var window = new MainWindow([Sample("Karelia")]);
        try
        {
            window.Show();
            var messages = window.FindControl<ListBox>("Messages")!;
            await WaitFor(() => messages.ItemCount == 28);
            Key(window, PhysicalKey.G, RawInputModifiers.Control);
            await WaitFor(() => window.OwnedWindows.Count == 1);
            var calendar = Assert.Single(window.OwnedWindows);
            var buttons = calendar.GetVisualDescendants().OfType<Button>();
            Assert.False(buttons.Single(b => b.Content is "4").IsEnabled);
            Click(calendar, buttons.Single(b => b.Content is "3"));
            await WaitFor(() => messages.ItemCount == 5);
            Assert.All(messages.Items.OfType<ChatMessage>(), m => Assert.Equal(new DateOnly(2025, 8, 3), m.Day));
            Key(window, PhysicalKey.G, RawInputModifiers.Control);
            await WaitFor(() => window.OwnedWindows.Count == 1);
            calendar = Assert.Single(window.OwnedWindows);
            calendar.GetVisualDescendants().OfType<ComboBox>().Single().SelectedIndex = 1;
            Click(calendar, calendar.GetVisualDescendants().OfType<Button>().Single(b => b.Content is "Весь месяц"));
            await WaitFor(() => messages.ItemCount == 4);
            Assert.All(messages.Items.OfType<ChatMessage>(), m => Assert.Equal(9, m.Day.Month));
        }
        finally { window.Close(); }
    }

    [AvaloniaFact]
    public async Task F1OpensKeyboardAndCommandLineHelp()
    {
        var window = new MainWindow([Sample("Studio")]);
        try
        {
            window.Show();
            await WaitFor(() => window.FindControl<ListBox>("Messages")!.ItemCount > 0);
            Key(window, PhysicalKey.F1);
            await WaitFor(() => window.OwnedWindows.Count == 1);
            var help = Assert.Single(window.OwnedWindows);
            var tabs = Assert.Single(help.GetVisualDescendants().OfType<TabControl>());
            Assert.Equal(3, tabs.ItemCount);
            Assert.Equal("Командная строка", Assert.IsType<TabItem>(tabs.Items[2]).Header);
            Key(help, PhysicalKey.Escape);
            await WaitFor(() => window.OwnedWindows.Count == 0);
        }
        finally { window.Close(); }
    }

    private static void Click(Window window, Control control)
    {
        var point = control.TranslatePoint(new Point(control.Bounds.Width / 2, control.Bounds.Height / 2), window)!.Value;
        window.MouseDown(point, MouseButton.Left);
        window.MouseUp(point, MouseButton.Left);
    }

    private static void Key(Window window, PhysicalKey key, RawInputModifiers modifiers = RawInputModifiers.None)
    {
        window.KeyPressQwerty(key, modifiers);
        if (window.IsVisible) window.KeyReleaseQwerty(key, modifiers);
    }

    private static async Task WaitFor(Func<bool> condition)
    {
        for (int tick = 0; tick < 200; tick++)
        {
            await Task.Delay(15);
            Dispatcher.UIThread.RunJobs();
            if (condition()) return;
        }
        Assert.Fail("Окно не перешло в ожидаемое состояние.");
    }
}
