using System.Text;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.Primitives;
using Avalonia.Input;
using Avalonia.Layout;
using Avalonia.Media;
using Avalonia.Media.Imaging;
using Avalonia.Platform.Storage;
using ChatAtlas.Core.Model;
using ChatAtlas.Core.Storage;
using ChatAtlas.Desktop.Controls;
using Glyph = Lucide.Avalonia.LucideIconKind;

namespace ChatAtlas.Desktop.Views;

internal sealed class PreviewWindow : Window
{
    private readonly AttachmentFile _file;
    private readonly MediaKind _kind;
    private readonly Border _content = new() { Background = Ui.Brush("Soft") };
    private readonly TextBlock _status = Ui.Label("", 13, Ui.Brush("Muted"));
    private readonly Button _external;
    private readonly Button _save;
    private MediaPlayerView? _player;
    private Bitmap? _photo;
    private bool _closed;
    private string? _path;

    public PreviewWindow(AttachmentFile file, MediaKind kind)
    {
        _file = file;
        _kind = kind;
        Title = file.Name;
        Width = kind == MediaKind.Audio ? 620 : 860;
        Height = kind == MediaKind.Audio ? 345 : 660;
        MinHeight = 280;
        MinWidth = 490;
        WindowStartupLocation = WindowStartupLocation.CenterOwner;
        ShowInTaskbar = false;

        var title = Ui.Label(file.Name, 16, weight: FontWeight.SemiBold);
        title.TextTrimming = TextTrimming.CharacterEllipsis;
        ToolTip.SetTip(title, file.Name);
        var header = new Grid
        {
            ColumnDefinitions = new("Auto,*,Auto"),
            ColumnSpacing = 12,
            Margin = new(21, 9, 14, 9),
            Children =
            {
                Ui.Symbol(Glyph.Paperclip, 19, Ui.Brush("Muted")), title.At(1),
                Ui.IconButton(Glyph.X, Close, "Закрыть (Esc)").At(2)
            }
        };
        _external = Ui.ActionButton("Открыть в приложении", OpenExternal, style: "detached");
        _external.IsVisible = kind != MediaKind.File || Path.GetExtension(file.Name).ToLowerInvariant() is
            ".txt" or ".pdf" or ".csv" or ".md" or ".rtf";
        _save = Ui.ActionButton(Ui.Row(8, Ui.Symbol(Glyph.Download, 16), Ui.Label("Сохранить копию")), SaveCopy, style: "primary");
        _external.IsEnabled = _save.IsEnabled = false;
        _status.Text = Ui.Size(file.Size);
        _status.TextTrimming = TextTrimming.CharacterEllipsis;

        var footer = new Grid
        {
            ColumnDefinitions = new("*,Auto,Auto"),
            ColumnSpacing = 10,
            Margin = new(21, 11),
            Children = { _status, _external.At(1), _save.At(2) }
        };
        _content.Child = new ProgressBar { IsIndeterminate = true, Width = 180, Height = 4 };
        Content = new Grid { RowDefinitions = new("Auto,*,Auto"), Children = { header, _content.At(0, 1), footer.At(0, 2) } };
        _content.Focusable = true;
        Loaded += (_, _) => Activate();
        Opened += async (_, _) =>
        {
            _content.Focus();
            await LoadAsync();
        };
        Closed += (_, _) => { _closed = true; _player?.Dispose(); _photo?.Dispose(); };
        KeyDown += (_, e) =>
        {
            if (e.Key == Key.Escape) Close();
            if (e.Key == Key.Space && !e.Handled) { _player?.PlayPause(); e.Handled = true; }
        };
    }

    private async Task LoadAsync()
    {
        try
        {
            _path = await Task.Run(_file.GetPath);
            if (_closed) return;
            _external.IsEnabled = _save.IsEnabled = true;
            switch (_kind)
            {
                case MediaKind.Photo:
                    var (photo, original) = await Task.Run(() => PhotoDecoder.Read(_path, 4096));
                    if (_closed) { photo.Dispose(); return; }
                    _photo = photo;
                    ShowImage(photo, original);
                    break;
                case MediaKind.Video:
                case MediaKind.Audio:
                    _player = new MediaPlayerView(_kind == MediaKind.Video);
                    _content.Child = _player;
                    _player.Start(_path);
                    break;
                default:
                    if (Path.GetExtension(_file.Name).ToLowerInvariant() is ".txt" or ".csv" or ".md" or ".json" or ".log" or ".cs")
                    {
                        using var reader = new StreamReader(_path, Encoding.UTF8, true);
                        char[] buffer = new char[65537];
                        var count = await reader.ReadBlockAsync(buffer);
                        string text = new string(buffer, 0, Math.Min(count, 65536)) + (count <= 65536 ? "" : "\n\n… Показано начало файла.");
                        _content.Child = new ScrollViewer
                        {
                            Padding = new(24, 18),
                            Content = new SelectableTextBlock
                            {
                                Text = text,
                                FontFamily = MessageText.Mono,
                                FontSize = 15,
                                LineHeight = 24,
                                TextWrapping = TextWrapping.Wrap
                            }
                        };
                    }
                    else
                        Fallback("Для этого формата нет встроенного просмотра.");
                    break;
            }
        }
        catch (Exception error) when (error is not OutOfMemoryException)
        {
            _player?.Dispose();
            _player = null;
            Fallback(_kind is MediaKind.Audio or MediaKind.Video
                ? "Не удалось запустить плеер. Проверьте установку VLC 3 или откройте файл в другом приложении."
                : "Предпросмотр недоступен. Возможно, файл повреждён или его формат не поддерживается.");
            ToolTip.SetTip(_content, error.Message);
        }
    }

    private void ShowImage(Bitmap bitmap, PixelSize original)
    {
        var image = new Image { Source = bitmap, Stretch = Stretch.Uniform };
        var viewer = new ScrollViewer
        {
            Content = image,
            HorizontalScrollBarVisibility = ScrollBarVisibility.Auto,
            VerticalScrollBarVisibility = ScrollBarVisibility.Auto,
            HorizontalContentAlignment = HorizontalAlignment.Center,
            VerticalContentAlignment = VerticalAlignment.Center
        };
        double zoom = 1;
        var percentage = Ui.Label("100%", 13, Ui.Brush("Muted"));
        void Update(double factor)
        {
            zoom = Math.Clamp(zoom * factor, 1, 8);
            var extent = bitmap.PixelSize;
            double fit = Math.Min(Math.Max(1, viewer.Bounds.Width) / extent.Width, Math.Max(1, viewer.Bounds.Height) / extent.Height);
            image.Width = Math.Floor(extent.Width * fit * zoom);
            image.Height = Math.Floor(extent.Height * fit * zoom);
            percentage.Text = $"{zoom * 100:0}%";
        }
        viewer.SizeChanged += (_, _) => Update(1);
        var actions = Ui.Row(6, Ui.IconButton(Glyph.ZoomOut, () => Update(.8), "Уменьшить"), percentage,
            Ui.IconButton(Glyph.ZoomIn, () => Update(1.25), "Увеличить"),
            Ui.IconButton(Glyph.Maximize, () => Update(1 / zoom), "Вписать"));
        actions.HorizontalAlignment = HorizontalAlignment.Center;
        _content.Child = new Grid { RowDefinitions = new("*,Auto"), Children = { viewer, actions.At(0, 1) } };
        _status.Text += $"  ·  {original.Width} × {original.Height}";
    }

    private void Fallback(string message)
    {
        _content.Child = new StackPanel
        {
            Spacing = 16,
            VerticalAlignment = VerticalAlignment.Center,
            HorizontalAlignment = HorizontalAlignment.Center,
            Children =
            {
                Ui.Symbol(Glyph.File, 48, Ui.Brush("Muted")),
                new TextBlock { Text = message, TextWrapping = TextWrapping.Wrap, TextAlignment = TextAlignment.Center,
                    LineHeight = 22, MaxWidth = 400 }
            }
        };
    }

    private async void OpenExternal()
    {
        try
        {
            if (_path != null && await StorageProvider.TryGetFileFromPathAsync(_path) is { } file
                && await Launcher.LaunchFileAsync(file)) return;
            _status.Text = "Нет приложения для этого файла";
        }
        catch (Exception ex) { _status.Text = ex.Message; }
        ToolTip.SetTip(_status, _status.Text);
    }

    private async void SaveCopy()
    {
        if (_path == null) return;
        try
        {
            var target = await StorageProvider.SaveFilePickerAsync(new()
            {
                Title = "Сохранить копию вложения",
                SuggestedFileName = _file.Name,
                ShowOverwritePrompt = true
            });
            if (target?.TryGetLocalPath() is not { } path) return;
            if (string.Equals(path, _path, StringComparison.OrdinalIgnoreCase))
            {
                _status.Text = "Это исходный файл";
                return;
            }
            await Task.Run(() => File.Copy(_path, path, overwrite: true));
            _status.Text = "Копия сохранена";
        }
        catch (Exception error) { _status.Text = error.Message; }
        ToolTip.SetTip(_status, _status.Text);
    }
}
