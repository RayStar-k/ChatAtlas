using System.Text.Json;
using ChatAtlas.Core.Model;
using ChatAtlas.Core.Navigation;
using ChatAtlas.Core.Storage;

namespace ChatAtlas.Tests;

public sealed class NavigationTests : IDisposable
{
    private static string ChatPath => Path.Combine(AppContext.BaseDirectory, "samples", "Karelia");
    private readonly DirectoryInfo _temp = Directory.CreateTempSubdirectory("ChatAtlasNav-");

    [Fact]
    public void QueryCanCombineDayAuthorAndSectionAndWrapInBothDirections()
    {
        var nav = new ChatNavigator(ParserTests.Demo());
        List<Change> changes = [];
        nav.Changed += (_, e) => changes.Add(e.Change);
        nav.Apply(new ChatFilter { Query = "AWAIT", Author = "мира листова" }.Day(new(2026, 3, 3)));
        Assert.Equal([17, 22], nav.Results.Select(m => m.Id));
        nav.Move(-1);
        Assert.Equal(22, nav.Current?.Id);
        nav.Move(1);
        Assert.Equal(17, nav.Current?.Id);
        Assert.Equal([Change.Filter, Change.Position, Change.Position], changes);
        nav.Apply(nav.Filter with { Section = Section.Links });
        Assert.Empty(nav.Results);
        nav.Move(1);
        Assert.Null(nav.Current);
        Assert.Equal(-1, nav.Position);
    }

    [Fact]
    public void CanBookmarkWhileFilteredAndJumpBackToContextByStableId()
    {
        var nav = new ChatNavigator(ParserTests.Demo());
        nav.Apply(new ChatFilter { Section = Section.Polls });
        nav.ToggleStar(nav.Current!.Id);
        nav.Apply(ChatFilter.Empty, nav.Current.Id);
        Assert.Equal(15, nav.Position);
        nav.Apply(new ChatFilter { Section = Section.Starred });
        Assert.Equal(16, Assert.Single(nav.Results).Id);
        nav.ToggleStar(16);
        Assert.Empty(nav.Results);
        Assert.Empty(nav.Starred);
    }

    [Fact]
    public void RemovingADifferentBookmarkKeepsTheSelectedMessage()
    {
        var nav = new ChatNavigator(ParserTests.Demo(), [3, 5, 8, 9]);
        nav.Apply(new ChatFilter { Section = Section.Starred }, 5);
        nav.ToggleStar(3);
        Assert.Equal(5, nav.Current?.Id);
        nav.ToggleStar(5);
        Assert.Equal(8, nav.Current?.Id);
        nav.Select(1);
        nav.ToggleStar(9);
        Assert.Equal(8, nav.Current?.Id);
    }

    [Fact]
    public void StateCanBeReloadedFromDifferentDirectoryAndRestoresSelectionAndSettings()
    {
        var statePath = Path.Combine(_temp.FullName, "вложенная папка", "сеанс.json");
        var state = LaunchArguments.Parse(["--month", "2025-08", ChatPath, "--type", "photos", "--go", "21"]);
        using var session = ChatSession.Open(state);
        session.Navigator.ToggleStar(21);
        session.Self = "Лиза Ким";
        session.Preferences = new(ColorTheme.Dark, 18, false);
        SessionStore.Save(statePath, session.Snapshot(4, -38.5));
        var json = File.ReadAllText(statePath);
        Assert.DoesNotContain("Закат над островом", json);
        using var document = JsonDocument.Parse(json);
        Assert.False(Path.IsPathRooted(document.RootElement.GetProperty("source").GetString()));
        using var loaded = ChatSession.Open(LaunchArguments.Parse(["--state", statePath]));
        Assert.Equal(session.Navigator.Filter, loaded.Navigator.Filter);
        Assert.Equal(2, loaded.Navigator.Results.Count);
        Assert.Equal(21, loaded.Navigator.Current?.Id);
        Assert.Equal(4, loaded.FirstVisibleId);
        Assert.Equal(-38.5, loaded.FirstVisibleTop);
        Assert.Null(LaunchArguments.Parse(["--state", statePath, "--go", "21"]).FirstVisibleTop);
        Assert.Contains(21, loaded.Navigator.Starred);
        Assert.Equal("Лиза Ким", loaded.Self);
        Assert.Equal(session.Preferences, loaded.Preferences);
    }

    [Fact]
    public void SearchIncludesAttachmentNamesAndWorksWithAnotherMonth()
    {
        using var session = ChatSession.Open(LaunchArguments.Parse([ChatPath, "--query", "PHOTO-2025"]));
        Assert.Equal(2, session.Navigator.Results.Count);
        session.Navigator.Apply(ChatFilter.Empty.Month(new(2025, 9, 21)));
        Assert.Equal(4, session.Navigator.Results.Count);
        Assert.Equal(new DateOnly(2025, 9, 30), session.Navigator.Filter.To);
    }

    [Theory]
    [InlineData("{")]
    [InlineData("{}")]
    [InlineData("""{"version":99,"source":"t.txt"}""")]
    [InlineData("""{"source":"t.txt","preferences":null}""")]
    [InlineData("""{"source":"t.txt","starred":null}""")]
    [InlineData("""{"source":"t.txt","preferences":{"fontSize":200}}""")]
    public void CorruptJsonIsReported(string json)
    {
        var path = Path.Combine(_temp.FullName, "test.json");
        File.WriteAllText(path, json);
        Assert.Throws<InvalidDataException>(() => SessionStore.Load(path));
    }

    [Theory]
    [InlineData("chat.txt --from 2025-11-02 --to 2025-10-25")]
    [InlineData("chat.txt --month 2025-02 --date 2025-02-02")]
    [InlineData("chat.txt --date 2025-02-29")]
    [InlineData("--query")]
    [InlineData("--query текст")]
    [InlineData("--demo karelia")]
    [InlineData("chat.txt --go -1")]
    [InlineData("chat.txt --type games")]
    [InlineData("a.txt b.txt")]
    public void RejectsBadCommandLine(string input) =>
        Assert.Throws<ArgumentException>(() => LaunchArguments.Parse(input.Split(' ')));

    public void Dispose() => _temp.Delete(recursive: true);
}
