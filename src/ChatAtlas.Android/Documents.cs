using System.Reflection;
using System.Text;
using System.IO.Compression;

namespace ChatAtlas.Mobile;

public partial class MainActivity
{
    private const int Import = 101, Save = 102;
    private static readonly Assembly Assembly = typeof(MainActivity).Assembly;
    private readonly CancellationTokenSource _lifetime = new();
    private AttachmentFile? _pendingSave;
    private string? _workingDirectory;

    private void OpenMenu()
    {
        if (_busy) return;
        Pick("Открыть чат", ["Выбрать файл TXT или ZIP", "Выходные в Карелии", "C# — студенческая практика",
            "Студия Маяк", "О ChatAtlas"], i =>
        {
            switch (i)
            {
                case 0:
                    var intent = new Intent(Intent.ActionOpenDocument);
                    intent.AddCategory(Intent.CategoryOpenable);
                    intent.SetType("*/*");
                    intent.PutExtra(Intent.ExtraMimeTypes, new[] { "text/plain", "application/zip", "application/x-zip-compressed", "application/octet-stream" });
                    DocumentPicker(intent, Import);
                    break;
                case 1: LoadChat("Karelia"); break;
                case 2: LoadChat("Practice"); break;
                case 3: LoadChat("Studio"); break;
                case 4: Credits(); break;
            }
        });
    }

    private void Credits()
    {
        using var reader = new StreamReader(Assembly.GetManifestResourceStream("CREDITS.md")!);
        Info("ChatAtlas", "Выберите экспорт WhatsApp в TXT или ZIP. Для просмотра вложений откройте ZIP с файлами. " +
            "Нажмите на сообщение, чтобы добавить закладку, скопировать текст или открыть его в переписке. " +
            "Закладки действуют до смены чата.\n\n" + reader.ReadToEnd().Replace("# ", ""));
    }

    private void SaveAttachment(AttachmentFile file)
    {
        _pendingSave = file;
        var intent = new Intent(Intent.ActionCreateDocument);
        intent.AddCategory(Intent.CategoryOpenable);
        intent.SetType("application/octet-stream");
        intent.PutExtra(Intent.ExtraTitle, file.Name);
        DocumentPicker(intent, Save);
    }

    private void DocumentPicker(Intent intent, int request)
    {
        try { StartActivityForResult(intent, request); }
        catch (ActivityNotFoundException) { Hint("На устройстве нет приложения для выбора файлов."); }
    }

    protected override void OnActivityResult(int requestCode, Result resultCode, Intent? data)
    {
        base.OnActivityResult(requestCode, resultCode, data);
        var file = _pendingSave;
        _pendingSave = null;
        if (resultCode != Result.Ok || data?.Data is not { } uri || uri.Scheme != "content") return;
        if (requestCode == Import) LoadChat(null, uri);
        if (requestCode == Save && file != null) Export(file, uri);
    }

    private async void Export(AttachmentFile file, Uri uri)
    {
        SetBusy(true);
        try
        {
            await Task.Run(() =>
            {
                using var input = file.OpenRead();
                using var output = ContentResolver!.OpenOutputStream(uri, "wt") ?? throw new IOException("Нет доступа к файлу.");
                input.CopyTo(output);
            });
            if (!IsDestroyed) Hint("Вложение сохранено");
        }
        catch (Exception ex) { if (!IsDestroyed) Info("Не удалось сохранить", ex.Message); }
        finally { if (!IsDestroyed) SetBusy(false); }
    }

    private async void LoadChat(string? sample, Uri? uri = null)
    {
        if (_busy) return;
        SetBusy(true);
        string folder = Path.Combine(CacheDir!.AbsolutePath, "chat-" + Guid.NewGuid().ToString("N"));
        var cancel = _lifetime.Token;
        try
        {
            var next = await Task.Run(() =>
            {
                Directory.CreateDirectory(folder);
                var path = sample == null ? CopyDocument(uri!, folder, cancel) : CopySample(sample, folder);
                return ChatSession.Open(new SessionState { Source = path }, cancel);
            }, cancel);
            if (cancel.IsCancellationRequested)
            {
                next.Dispose();
                DeleteFolder(folder);
                return;
            }
            CloseChat();
            _session = next;
            _workingDirectory = folder;
            Apply(ChatFilter.Empty);
        }
        catch (Exception ex)
        {
            DeleteFolder(folder);
            if (cancel.IsCancellationRequested) return;
            _empty.Text = "Выберите чат через «Открыть»";
            Info("Не удалось открыть чат", ex.Message);
        }
        finally { if (!IsDestroyed) SetBusy(false); }
    }

    private static string CopySample(string sample, string folder)
    {
        foreach (var name in Assembly.GetManifestResourceNames().Where(n => n.StartsWith(sample + "/", StringComparison.Ordinal)))
        {
            using var input = Assembly.GetManifestResourceStream(name)!;
            using var output = File.Create(Path.Combine(folder, Path.GetFileName(name)));
            input.CopyTo(output);
        }
        return folder;
    }

    private string CopyDocument(Uri uri, string folder, CancellationToken token)
    {
        const string column = "_display_name";
        using var cursor = ContentResolver!.Query(uri, [column], null, null, null);
        string? filename = cursor?.MoveToFirst() == true && cursor.GetColumnIndex(column) is >= 0 and var idx
            ? cursor.GetString(idx) : null;
        bool zip = ".zip".Equals(Path.GetExtension(filename), StringComparison.OrdinalIgnoreCase)
            || ContentResolver.GetType(uri) is "application/zip" or "application/x-zip-compressed";
        // Never use a document provider's display name for a local path.
        var target = Path.Combine(folder, zip ? "Экспорт WhatsApp.zip" : "Чат WhatsApp.txt");
        using var input = ContentResolver.OpenInputStream(uri) ?? throw new IOException("Нет доступа к файлу.");
        using var output = File.Create(target);
        byte[] buffer = new byte[81920];
        while (input.Read(buffer) is > 0 and var length)
        {
            token.ThrowIfCancellationRequested();
            if (!zip && output.Length + length > 128L * 1024 * 1024)
                throw new InvalidDataException("Текст чата больше 128 МБ.");
            output.Write(buffer, 0, length);
        }
        return target;
    }

    private void SetBusy(bool busy)
    {
        _busy = busy;
        _loading.Visibility = busy ? ViewStates.Visible : ViewStates.Gone;
    }

    private void CloseChat()
    {
        _session?.Dispose();
        _session = null;
        if (_workingDirectory != null) DeleteFolder(_workingDirectory);
        _workingDirectory = null;
    }

    private static void DeleteFolder(string path)
    {
        try { Directory.Delete(path, true); }
        catch (IOException) { }
        catch (UnauthorizedAccessException) { }
    }

    protected override void OnDestroy()
    {
        ++_revision;
        _lifetime.Cancel();
        CloseChat();
        base.OnDestroy();
    }
}
