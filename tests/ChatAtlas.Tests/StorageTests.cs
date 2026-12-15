using System.IO.Compression;
using ChatAtlas.Core.Model;
using ChatAtlas.Core.Storage;

namespace ChatAtlas.Tests;

public sealed class StorageTests : IDisposable
{
    private readonly DirectoryInfo _temp = Directory.CreateTempSubdirectory("ChatAtlasTests-");
    private readonly ChatLoader _loader = new();
    private static string Sample(string folder) => Path.Combine(AppContext.BaseDirectory, "samples", folder);

    [Fact]
    public void SupportsFolderWithTextAttachmentAndMultilineMarker()
    {
        using var archive = _loader.Open(Sample("Karelia"));
        Assert.Equal("Выходные в Карелии", archive.Chat.Title);
        Assert.Equal(4, archive.Chat.Participants.Count);
        Assert.Equal(2, archive.Chat.Counts[Section.Photos]);
        var attachments = archive.Chat.Messages.SelectMany(m => m.Attachments).ToList();
        Assert.Equal(5, attachments.Count);
        Assert.All(attachments, a => Assert.True(archive.Find(a)?.Size > 0));
        Assert.Contains("Термосы", File.ReadAllText(archive.Find(attachments[2])!.GetPath()));
    }

    [Fact]
    public void FindsTranscriptByContentsAndUsesSubfolderForAttachment()
    {
        File.WriteAllText(Path.Combine(_temp.FullName, "notes.txt"), "Other text");
        File.WriteAllText(Path.Combine(_temp.FullName, "conversation.txt"),
            "[02.08.2025, 22:30:07] Jo: <attached: 1.jpg>");
        var folder = _temp.CreateSubdirectory("Media").CreateSubdirectory("Images");
        string file = Path.Combine(folder.FullName, "1.JPG");
        File.WriteAllText(file, "photo");
        using var archive = _loader.Open(_temp.FullName);
        var attachment = Assert.Single(archive.Chat.Messages[0].Attachments);
        Assert.Equal(file, archive.Find(attachment)?.GetPath());
    }

    [Fact]
    public void ZipPreviewRespectsFilenamesAndDeletesItsTemporaryCopy()
    {
        string path = Path.Combine(_temp.FullName, "демо.zip");
        ZipFile.CreateFromDirectory(Sample("Karelia"), path, CompressionLevel.Fastest, true);
        string preview;
        using (var archive = _loader.Open(path))
        {
            var photo = archive.Chat.Messages.SelectMany(m => m.Attachments).First();
            var file = archive.Find(photo)!;
            preview = file.GetPath();
            Assert.Equal(preview, file.GetPath());
            Assert.Equal(File.ReadAllBytes(Path.Combine(Sample("Karelia"), photo.Name!)), File.ReadAllBytes(preview));
        }
        Assert.False(File.Exists(preview));
    }

    [Fact]
    public void DoesNotFollowTraversalOrGuessBetweenSameBasenames()
    {
        string path = Path.Combine(_temp.FullName, "bad.zip");
        using (var zip = ZipFile.Open(path, ZipArchiveMode.Create))
        {
            zip.CreateEntry("../secret.jpg");
            zip.CreateEntry("docs/a.jpg");
            zip.CreateEntry("images/a.jpg");
            using var writer = new StreamWriter(zip.CreateEntry("_chat.txt").Open());
            writer.WriteLine("[02.08.2025, 22:30:07] Jo: <attached: ../secret.jpg>");
            writer.WriteLine("[02.08.2025, 22:30:08] Jo: <attached: a.jpg>");
            writer.WriteLine("[02.08.2025, 22:30:09] Jo: <attached: docs/a.jpg>");
        }
        using var archive = _loader.Open(path);
        var media = archive.Chat.Messages.SelectMany(m => m.Attachments).ToArray();
        Assert.Null(archive.Find(media[0]));
        Assert.Null(archive.Find(media[1]));
        Assert.NotNull(archive.Find(media[2]));
    }

    [Fact]
    public void AndroidChatHandlesMissingAndAvailableAttachments()
    {
        using var archive = _loader.Open(Sample("Studio"));
        Assert.Equal("Студия Маяк", archive.Chat.Title);
        var media = archive.Chat.Messages.SelectMany(m => m.Attachments).ToList();
        Assert.Equal(3, media.Count);
        Assert.Null(archive.Find(media[0]));
        Assert.Null(media[1].Name);
        Assert.NotNull(archive.Find(media[2]));
    }

    public void Dispose() => _temp.Delete(recursive: true);
}
