namespace ChatAtlas.Mobile;

public partial class MainActivity
{
    private async void Preview(MediaKind kind, AttachmentFile file)
    {
        if (_busy) return;
        SetBusy(true);
        try
        {
            string path = await Task.Run(file.GetPath);
            if (IsDestroyed) return;
            var builder = new AlertDialog.Builder(this).SetTitle(file.Name)!
                .SetPositiveButton("Закрыть", (_, _) => { })!
                .SetNegativeButton("Сохранить", (_, _) => SaveAttachment(file))!;
            switch (kind)
            {
                case MediaKind.Photo:
                    var bitmap = await Task.Run(() => ReadPhoto(path));
                    if (IsDestroyed) return;
                    if (bitmap == null) { builder.SetMessage("Не удалось прочитать изображение.")!.Show(); break; }
                    var photo = new ImageView(this);
                    photo.SetAdjustViewBounds(true);
                    photo.SetImageBitmap(bitmap);
                    photo.SetScaleType(ImageView.ScaleType.FitCenter);
                    photo.Click += (_, _) => photo.SetScaleType(photo.GetScaleType() == ImageView.ScaleType.FitCenter
                        ? ImageView.ScaleType.CenterCrop : ImageView.ScaleType.FitCenter);
                    var viewer = builder.SetView(photo)!.Show()!;
                    viewer.DismissEvent += (_, _) => { photo.SetImageBitmap(null); bitmap.Dispose(); };
                    break;
                case MediaKind.Video:
                case MediaKind.Audio:
                    ShowPlayer(builder, path, kind == MediaKind.Video);
                    break;
                default:
                    var text = await Task.Run(() => ReadText(path));
                    if (IsDestroyed) return;
                    var content = Label(text, 15, Ink);
                    content.SetTextIsSelectable(true);
                    Pad(content, 22, 12);
                    var scroll = new ScrollView(this);
                    scroll.AddView(content);
                    builder.SetView(scroll)!.Show();
                    break;
            }
        }
        catch (Exception ex) { if (!IsDestroyed) Info("Не удалось открыть вложение", ex.Message); }
        finally { if (!IsDestroyed) SetBusy(false); }
    }

    private static Bitmap? ReadPhoto(string path)
    {
        using var options = new BitmapFactory.Options { InJustDecodeBounds = true };
        BitmapFactory.DecodeFile(path, options);
        int sample = 1;
        while (Math.Max(options.OutWidth, options.OutHeight) / sample > 2048) sample *= 2;
        options.InSampleSize = sample;
        options.InJustDecodeBounds = false;
        return BitmapFactory.DecodeFile(path, options);
    }

    private static string ReadText(string path)
    {
        if (Path.GetExtension(path).ToLowerInvariant() is not (".txt" or ".csv" or ".md" or ".log" or ".cs" or ".json" or ".xml"))
            return "Для этого формата нет предпросмотра. Сохраните файл, чтобы открыть его в другом приложении.";
        using var reader = File.OpenText(path);
        char[] chars = new char[65536];
        var length = reader.ReadBlock(chars);
        return new string(chars, 0, length) + (reader.Peek() == -1 ? "" : "\n…");
    }

    private void ShowPlayer(AlertDialog.Builder builder, string path, bool video)
    {
        var box = Stack();
        Pad(box, 18, 12);
        var player = new VideoView(this);
        box.AddView(player, Fill, Dp(video ? 220 : 1));
        var state = Label("Загрузка…", 14, Muted);
        Pad(state, 0, 8);
        box.AddView(state);
        var seek = new SeekBar(this);
        box.AddView(seek);
        var toggle = ActionLabel("Пауза", () => { if (player.IsPlaying) player.Pause(); else player.Start(); }, true);
        toggle.Enabled = false;
        box.AddView(toggle);
        var dialog = builder.SetView(box)!.Show()!;
        bool ready = false;
        seek.ProgressChanged += (_, e) => { if (e.FromUser && ready) player.SeekTo(e.Progress); };
        player.Error += (_, e) =>
        {
            e.Handled = true;
            ready = false;
            toggle.Enabled = false;
            state.Text = "Не удалось воспроизвести. Проверьте формат и кодек.";
        };
        player.Prepared += (_, _) =>
        {
            if (!dialog.IsShowing) return;
            ready = true;
            seek.Max = player.Duration;
            toggle.Enabled = true;
            player.Start();
            UpdatePlayer();
        };
        dialog.DismissEvent += (_, _) =>
        {
            ready = false;
            player.StopPlayback();
        };
        player.SetVideoPath(path);

        async void UpdatePlayer()
        {
            while (ready && !IsDestroyed && dialog.IsShowing)
            {
                seek.Progress = player.CurrentPosition;
                state.Text = $"{Clock(seek.Progress)}   /   {Clock(seek.Max)}";
                toggle.Text = player.IsPlaying ? "Пауза" : "Воспроизвести";
                await Task.Delay(250);
            }
        }

        static string Clock(int ms) => $"{ms / 60000}:{ms / 1000 % 60:00}";
    }
}
