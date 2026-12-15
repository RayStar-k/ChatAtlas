using ChatAtlas.Core.Import;
using ChatAtlas.Core.Model;

namespace ChatAtlas.Tests;

public class ParserTests
{
    internal static Chat Demo()
    {
        using var file = File.OpenText(Path.Combine(AppContext.BaseDirectory, "samples", "demo_chat1.txt"));
        return new WhatsAppParser().Parse(file);
    }

    [Fact]
    public void OriginalDemoPreservesServiceEventsParticipantsAndMultilineMessages()
    {
        var chat = Demo();

        Assert.Equal("C# — студенческая практика", chat.Title);
        Assert.Equal(37, chat.Messages.Count);
        Assert.Equal(7, chat.Counts[Section.Events]);
        Assert.Equal(5, chat.Participants.Count);
        Assert.Equal(30, chat.Participants.Sum(p => p.MessageCount));
        Assert.Equal([new DateOnly(2026, 3, 3), new DateOnly(2026, 3, 4)], chat.Days);
        Assert.Equal("+7 000 000-00-01", chat.Messages[4].Author);
        Assert.Contains("numbers.Where", chat.Messages[7].Text);
        Assert.EndsWith("Ожидаю: 2, 4.", chat.Messages[7].Text);
        Assert.Contains("\n\n1. Task", chat.Messages[29].Text);
        Assert.Contains("List<int>, a < b && b > 0", chat.Messages[30].Text);
        Assert.Contains("18:00:00 не должно", chat.Messages[30].Text);
        Assert.True(chat.Messages[25].IsDeleted);
    }

    [Fact]
    public void OriginalDemoUsesLinkAndPollContentsAndMarksMissingMedia()
    {
        var chat = Demo();
        Assert.Equal(2, chat.Counts[Section.Links]);
        Assert.Equal(3, chat.Messages[9].Links.Count);
        Assert.Equal("https://example.org/search?q=C%23&sort=date#results", Assert.Single(chat.Messages[31].Links));

        var poll = Assert.Single(chat.Messages, m => m.Poll is not null).Poll!;
        Assert.Equal("Что разберём завтра?", poll.Question);
        Assert.Equal([1, 2, 0], poll.Options.Select(o => o.Votes));
        Assert.Equal(3, poll.TotalVotes);
        var media = chat.Messages.SelectMany(m => m.Attachments).ToArray();
        Assert.Equal([MediaKind.Photo, MediaKind.Audio, MediaKind.Video, MediaKind.File], media.Select(m => m.Kind));
        Assert.All(media, a => Assert.Null(a.Name));
    }

    [Theory]
    [InlineData("[02.08.2025, 22:34:58] Анна: <прикреплено:\n00000025-PHOTO-2025-08-02-22-34-58.jpg>\nУ воды")]
    [InlineData("02.08.25, 22:34:58 - Анна: 00000025-PHOTO-2025-08-02-22-34-58.jpg (файл прикреплён)\nУ воды")]
    [InlineData("8/2/25, 10:34:58\u202fPM - Анна: 00000025-PHOTO-2025-08-02-22-34-58.jpg (file attached)\nУ воды")]
    [InlineData("[2025-08-02, 22:34:58] Анна: &lt;attached: 00000025-PHOTO-2025-08-02-22-34-58.jpg&gt;\nУ воды")]
    public void CanReadExportedMediaWithCaption(string input)
    {
        var message = Assert.Single(new WhatsAppParser().Parse(new StringReader(input)).Messages);
        Assert.Equal("Анна", message.Author);
        Assert.Equal(new DateTime(2025, 8, 2, 22, 34, 58), message.SentAt);
        Assert.Equal("У воды", message.Text);
        Assert.Equal(new Attachment(MediaKind.Photo, "00000025-PHOTO-2025-08-02-22-34-58.jpg"),
            Assert.Single(message.Attachments));
    }

    [Fact]
    public void MissingPhotoCanStillHaveALinkAndCaption()
    {
        var chat = new WhatsAppParser().Parse(new StringReader(
            "[03.09.2025, 09:00:10] Света: <image omitted>\nПодпись с https://example.org/путь."));
        var message = Assert.Single(chat.Messages);
        Assert.Equal("Подпись с https://example.org/путь.", message.Text);
        Assert.Equal(new Attachment(MediaKind.Photo, null), Assert.Single(message.Attachments));
        Assert.Equal("https://example.org/путь", Assert.Single(message.Links));
        Assert.Equal(1, chat.Counts[Section.Links]);
        Assert.Equal(1, chat.Counts[Section.Photos]);
    }

    [Fact]
    public void OneMessageCanAppearInSeveralMediaSections()
    {
        var chat = new WhatsAppParser().Parse(new StringReader(
            "[02.08.2025, 22:30] Аня: <прикреплено: вид.jpg> <прикреплено: запись.opus>\nЛадога"));
        var message = Assert.Single(chat.Messages);
        Assert.Equal("Ладога", message.Text);
        Assert.Equal(["вид.jpg", "запись.opus"], message.Attachments.Select(a => a.Name));
        Assert.True(message.MatchesSection(Section.Photos));
        Assert.True(message.MatchesSection(Section.Audio));
    }

    [Fact]
    public void InfersDateOrderFromLaterRecordsAndUnderstandsMidnightAndNoon()
    {
        using var text = new StringReader("03/04/26, 12:00 AM - Jo: hi\n13/04/26, 12:00 pm - Joe: hello");
        var chat = new WhatsAppParser().Parse(text);
        Assert.Equal(new DateTime(2026, 4, 3), chat.Messages[0].SentAt);
        Assert.Equal(new DateTime(2026, 4, 13, 12, 0, 0), chat.Messages[1].SentAt);
    }

    [Fact]
    public void AmbiguousDateIsResolvedEvenAfterThousandsOfMessages()
    {
        string text = string.Concat(Enumerable.Repeat("3/4/26, 22:10 - Mira: hello\n", 2000))
            + "3/26/26, 18:00 - Timur: hi";
        var chat = new WhatsAppParser().Parse(new StringReader(text));
        Assert.Equal(new DateTime(2026, 3, 4, 22, 10, 0), chat.Messages[0].SentAt);
        Assert.Equal(new DateTime(2026, 3, 26, 18, 0, 0), chat.Messages[^1].SentAt);
    }

    [Fact]
    public void CanSearchForOmittedMediaInOriginalText()
    {
        var navigator = new Core.Navigation.ChatNavigator(Demo());
        navigator.Apply(new Core.Navigation.ChatFilter { Query = "отсутствует" });
        Assert.Equal([11, 21, 24, 28], navigator.Results.Select(m => m.Id));
    }

    [Theory]
    [InlineData("")]
    [InlineData("Не экспорт")]
    [InlineData("01.01.2020 18:30 Такое время в обычном тексте")]
    [InlineData("[31.02.2026, 20:30:12] Лена: X")]
    public void ReportsMalformedInput(string input)
    {
        Assert.Throws<InvalidDataException>(() => new WhatsAppParser().Parse(new StringReader(input)));
    }
}
