using System.Runtime.InteropServices;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Layout;
using Avalonia.Media;
using Avalonia.Threading;
using LibVLCSharp.Avalonia;
using LibVLCSharp.Shared;
using Icon = Lucide.Avalonia.LucideIconKind;

namespace ChatAtlas.Desktop.Controls;

/// <summary>VLC is loaded only after an explicit click on audio or video.</summary>
internal sealed class MediaPlayerView : Grid, IDisposable
{
    private readonly VideoView? _video;
    private readonly Slider _seek = new() { Minimum = 0, Maximum = 1, VerticalAlignment = VerticalAlignment.Center };
    private readonly Button _play;
    private readonly TextBlock _time = Ui.Label("00:00 / 00:00", 13, Ui.Brush("Muted"));
    private readonly DispatcherTimer _timer = new() { Interval = TimeSpan.FromMilliseconds(250) };
    private LibVLC? _vlc;
    private MediaPlayer? _player;
    private Media? _media;
    private bool _refreshing;
    private bool _playing;
    private bool _disposed;

    static MediaPlayerView()
    {
        if (OperatingSystem.IsLinux())
        {
            // Several distributions ship the versioned runtime without a development symlink.
            NativeLibrary.SetDllImportResolver(typeof(LibVLC).Assembly, (name, _, _) =>
                name is "libvlc" or "libvlc.so" && NativeLibrary.TryLoad("libvlc.so.5", out var handle) ? handle : 0);
        }
    }

    public MediaPlayerView(bool video)
    {
        RowDefinitions = new("*,Auto");
        _play = Ui.IconButton(Icon.Play, PlayPause, "Воспроизвести или поставить на паузу (пробел)", 20);
        _play.Classes.Add("active");

        if (video)
        {
            _video = new VideoView { HorizontalAlignment = HorizontalAlignment.Stretch, VerticalAlignment = VerticalAlignment.Stretch };
            Children.Add(new Border { Background = Brushes.Black, Child = _video });
        }
        else
            Children.Add(Ui.Symbol(Icon.AudioLines, 85, Ui.Brush("AccentInk")));

        var controls = new Grid
        {
            Margin = new(18, 8),
            ColumnDefinitions = new("Auto,*,Auto"),
            ColumnSpacing = 16,
            Children = { _play, _seek.At(1), _time.At(2) }
        };
        Children.Add(controls.At(0, 1));
        _timer.Tick += (_, _) => Refresh();
        _seek.ValueChanged += (_, _) =>
        {
            if (!_refreshing && _player is { IsSeekable: true } && Math.Abs(_player.Time - _seek.Value) > 400)
                _player.Time = (long)_seek.Value;
        };
    }

    public void Start(string path)
    {
        if (_disposed) return;
        if (OperatingSystem.IsWindows())
        {
            string arch = RuntimeInformation.ProcessArchitecture.ToString().ToLowerInvariant();
            LibVLCSharp.Shared.Core.Initialize(Path.Combine(AppContext.BaseDirectory, "libvlc", $"win-{arch}"));
        }
        else
            LibVLCSharp.Shared.Core.Initialize();
        // X11 may expose VA-API even when its GPU surface cannot be displayed.
        _vlc = OperatingSystem.IsLinux()
            ? new LibVLC("--no-video-title-show", "--quiet", "--avcodec-hw=none", "--codec=vpx,any")
            : new LibVLC("--no-video-title-show", "--quiet");
        _player = new MediaPlayer(_vlc) { EnableHardwareDecoding = !OperatingSystem.IsLinux() };
        _media = new Media(_vlc, path, FromType.FromPath);
        if (OperatingSystem.IsLinux()) _media.AddOption(":avcodec-hw=none");
        if (_video != null) _video.MediaPlayer = _player;
        if (!_player.Play(_media)) throw new InvalidDataException("Плеер не смог открыть файл.");
        _timer.Start();
    }

    public void PlayPause()
    {
        if (_player == null) return;
        if (_player.IsPlaying) _player.Pause();
        else
        {
            if (_player.State == VLCState.Ended) _player.Stop();
            _player.Play();
        }
        Refresh();
    }

    private void Refresh()
    {
        if (_player == null) return;
        if (_playing != _player.IsPlaying)
        {
            _playing = _player.IsPlaying;
            _play.Content = Ui.Symbol(_playing ? Icon.Pause : Icon.Play, 20);
        }
        _refreshing = true;
        long duration = Math.Max(0, _player.Length);
        long position = _player.State == VLCState.Ended ? duration : Math.Max(0, _player.Time);
        _seek.Maximum = Math.Max(1L, duration);
        _seek.Value = Math.Min(duration, position);
        _seek.IsEnabled = _player.IsSeekable && duration > 0;
        _time.Text = _player.State == VLCState.Error ? "Не удалось воспроизвести" : $"{Clock(position)} / {Clock(duration)}";
        _refreshing = false;
    }

    private static string Clock(long milliseconds) => TimeSpan.FromMilliseconds(milliseconds)
        .ToString(milliseconds >= 3600000 ? @"h\:mm\:ss" : @"mm\:ss");

    public void Dispose()
    {
        if (_disposed) return;
        _disposed = true;
        _timer.Stop();
        _player?.Stop();
        if (_video != null) _video.MediaPlayer = null;
        _player?.Dispose();
        _media?.Dispose();
        _vlc?.Dispose();
        _player = null;
    }
}
