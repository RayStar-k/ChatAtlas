namespace ChatAtlas.Core.Model;

public enum MediaKind { Photo, Video, Audio, File }
public enum Section { All, Starred, Photos, Videos, Audio, Files, Links, Polls, Events, Deleted }

/// <summary>A missing name means the export explicitly omitted the media.</summary>
public sealed record Attachment(MediaKind Kind, string? Name)
{
    public static Attachment FromName(string name) =>
        new(Path.GetExtension(name).ToLowerInvariant() switch
        {
            ".jpg" or ".jpeg" or ".png" or ".gif" or ".bmp" or ".webp" or ".heic" or ".heif"
                or ".avif" or ".tiff" or ".tif" => MediaKind.Photo,
            ".mov" or ".mp4" or ".m4v" or ".avi" or ".webm" or ".mkv" or ".3gp" => MediaKind.Video,
            ".mp3" or ".opus" or ".ogg" or ".wav" or ".aac" or ".m4a" or ".amr"
                or ".flac" or ".oga" or ".weba" => MediaKind.Audio,
            _ => MediaKind.File
        }, name);
}

public sealed record PollOption(string Label, int Votes);
public sealed record Poll(string Question, IReadOnlyList<PollOption> Options)
{
    public long TotalVotes => Options.Sum(o => (long)o.Votes);
}

public sealed record ChatMessage(
    int Id,
    DateTime SentAt,
    string? Author,
    string Text,
    IReadOnlyList<Attachment> Attachments,
    IReadOnlyList<string> Links,
    Poll? Poll,
    bool IsDeleted)
{
    public DateOnly Day => DateOnly.FromDateTime(SentAt);
    public bool IsSystem => Author is null;
    public string OriginalText { get; init; } = Text;

    // A photo with a URL in its caption belongs to both sections.
    public bool MatchesSection(Section section, IReadOnlySet<int>? starred = null) => section switch
    {
        Section.All => true,
        Section.Starred => starred?.Contains(Id) == true,
        Section.Photos => Attachments.Any(a => a.Kind == MediaKind.Photo),
        Section.Videos => Attachments.Any(a => a.Kind == MediaKind.Video),
        Section.Audio => Attachments.Any(a => a.Kind == MediaKind.Audio),
        Section.Files => Attachments.Any(a => a.Kind == MediaKind.File),
        Section.Links => Links.Count != 0,
        Section.Polls => Poll is not null,
        Section.Events => IsSystem,
        Section.Deleted => IsDeleted,
        _ => false
    };
}
