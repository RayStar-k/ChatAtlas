using System.Diagnostics;
using Avalonia.Controls;
using Avalonia.Controls.Primitives;
using Avalonia.Input;
using Avalonia.Platform.Storage;
using ChatAtlas.Core.Model;
using ChatAtlas.Core.Navigation;
using ChatAtlas.Core.Storage;
using ChatAtlas.Desktop.Controls;
using Glyph = Lucide.Avalonia.LucideIconKind;

namespace ChatAtlas.Desktop.Views;

public partial class MainWindow
{
    private static readonly FilePickerFileType StateType = new("Сеанс ChatAtlas") { Patterns = ["*.json"] };
    private static readonly FilePickerFileType ExportType = new("Экспорт WhatsApp") { Patterns = ["*.txt", "*.zip"] };

    private void ConfigureMenus()
    {
        OpenButton.Flyout = new MenuFlyout
        {
            Placement = PlacementMode.BottomEdgeAlignedLeft,
            Items =
            {
                Ui.Item("Файл TXT или ZIP…", Glyph.FileText, async () => await OpenFileAsync(), "Ctrl+O"),
                Ui.Item("Папка экспорта…", Glyph.FolderOpen, async () => await OpenFolderAsync(), "Ctrl+Shift+O"),
                Ui.Item("Загрузить сеанс…", Glyph.FolderClock, async () => await OpenFileAsync(true), "Ctrl+L"),
                new Separator(),
                new MenuItem { Header = "Демонстрационные чаты", IsEnabled = false },
                Ui.Item("Выходные в Карелии", Glyph.Trees, async () => await OpenDemoAsync("karelia")),
                Ui.Item("C# — студенческая практика", Glyph.Code, async () => await OpenDemoAsync("csharp")),
                Ui.Item("Студия Маяк", Glyph.Palette, async () => await OpenDemoAsync("studio"))
            }
        };
        MenuButton.Flyout = new MenuFlyout
        {
            Placement = PlacementMode.BottomEdgeAlignedRight,
            Items =
            {
                Ui.Item("Сохранить сеанс…", Glyph.Save, async () => await SaveAsync(), "Ctrl+S"),
                Ui.Item("Загрузить сеанс…", Glyph.FolderClock, async () => await OpenFileAsync(true), "Ctrl+L"),
                new Separator(),
                Ui.Item("Участники", Glyph.UsersRound, async () => await ShowParticipantsAsync(), "Ctrl+P"),
                Ui.Item("События чата", Glyph.Info, () => ChooseSection(Section.Events)),
                Ui.Item("Удалённые сообщения", Glyph.Trash, () => ChooseSection(Section.Deleted)),
                new Separator(),
                Ui.Item("Настройки", Glyph.Settings, async () => await ShowSettingsAsync()),
                Ui.Item("Справка", Glyph.CircleQuestionMark, async () => await ShowHelpAsync(), "F1")
            }
        };
    }

    private async void HandleShortcuts(object? sender, KeyEventArgs e)
    {
        if (OwnedWindows.Count != 0) return;
        if (_loading != null)
        {
            if (e.Key == Key.Escape) { _loading.Cancel(); e.Handled = true; }
            return;
        }
        bool shift = e.KeyModifiers.HasFlag(KeyModifiers.Shift);
        bool ctrl = e.KeyModifiers.HasFlag(KeyModifiers.Control) || e.KeyModifiers.HasFlag(KeyModifiers.Meta);
        e.Handled = true;
        switch (e.Key)
        {
            case Key.F1: await ShowHelpAsync(); break;
            case Key.O when ctrl && shift: await OpenFolderAsync(); break;
            case Key.O when ctrl: await OpenFileAsync(); break;
            case Key.S when ctrl: await SaveAsync(); break;
            case Key.L when ctrl: await OpenFileAsync(true); break;
            case Key.F when ctrl: Search.Focus(); Search.SelectAll(); break;
            case Key.G when ctrl: await ShowDateAsync(); break;
            case Key.P when ctrl: await ShowParticipantsAsync(); break;
            case Key.OemComma when ctrl: await ShowSettingsAsync(); break;
            case Key.Home when ctrl: GoTo(0); break;
            case Key.End when ctrl && _session != null: GoTo(Nav.Results.Count - 1); break;
            case Key.D when ctrl && _session?.Navigator.Current is { } current:
                Nav.ToggleStar(current.Id);
                ToastMessage(Nav.Starred.Contains(current.Id) ? "Закладка добавлена" : "Закладка удалена");
                break;
            case Key.F3: Move(shift ? -1 : 1); break;
            case Key.Enter when Search.IsFocused:
                if (_searchTimer.IsEnabled) CommitSearch();
                else Move(shift ? -1 : 1);
                break;
            case Key.Enter when e.Source is not Button && Messages.IsKeyboardFocusWithin
                && _session?.Navigator.Current is { } message:
                if (Nav.Filter != ChatFilter.Empty) ShowInChat(message.Id);
                else if (message.Attachments.FirstOrDefault(a => _session.Archive.Find(a) != null) is { } item)
                    PreviewAttachment(item);
                else e.Handled = false;
                break;
            case Key.Escape when _session != null:
                if (_previousFilter != null || Nav.Filter != ChatFilter.Empty) ResetOrReturn();
                else { Search.Clear(); Messages.Focus(); }
                break;
            default: e.Handled = false; break;
        }
    }

    private async Task OpenFileAsync(bool state = false)
    {
        try
        {
            var files = await StorageProvider.OpenFilePickerAsync(new()
            {
                Title = state ? "Загрузить сеанс" : "Открыть экспорт WhatsApp",
                FileTypeFilter = state ? [StateType] : [ExportType, StateType, FilePickerFileTypes.All],
                AllowMultiple = false
            });
            if (files.FirstOrDefault()?.TryGetLocalPath() is { } path) await OpenPathAsync(path);
        }
        catch (Exception error) { await ShowErrorAsync("Не удалось выбрать файл", error.Message); }
    }

    private async Task OpenFolderAsync()
    {
        try
        {
            var folders = await StorageProvider.OpenFolderPickerAsync(new() { Title = "Папка с экспортом WhatsApp" });
            if (folders.FirstOrDefault()?.TryGetLocalPath() is { } path) await OpenPathAsync(path);
        }
        catch (Exception error) { await ShowErrorAsync("Не удалось выбрать папку", error.Message); }
    }

    private async Task SaveAsync()
    {
        if (_session == null) return;
        CommitSearch();
        try
        {
            var file = await StorageProvider.SaveFilePickerAsync(new()
            {
                Title = "Сохранить состояние чата",
                SuggestedFileName = "session.chatatlas.json",
                DefaultExtension = "json",
                FileTypeChoices = [StateType],
                ShowOverwritePrompt = true
            });
            if (file?.TryGetLocalPath() is not { } target) return;
            var first = FirstVisible();
            SessionStore.Save(target, _session.Snapshot(first.Id, first.Top));
            ToastMessage($"Сеанс сохранён — {file.Name}");
        }
        catch (Exception error) { await ShowErrorAsync("Не удалось сохранить сеанс", error.Message); }
    }

    private Task OpenPathAsync(string path) => LoadAsync(() => LaunchArguments.Parse([path], _preferences));
    private Task OpenDemoAsync(string name) => OpenPathAsync(LaunchArguments.Sample(name));

    private static void OnDragOver(object? sender, DragEventArgs e)
    {
        e.DragEffects = e.DataTransfer.Contains(DataFormat.File) ? DragDropEffects.Copy : DragDropEffects.None;
        e.Handled = true;
    }

    private async void OnDrop(object? sender, DragEventArgs e)
    {
        e.Handled = true;
        var files = e.DataTransfer.TryGetFiles()?.ToList();
        if (files is { Count: 1 } && files[0].TryGetLocalPath() is { } path)
            await OpenPathAsync(path);
        else
            ToastMessage("Перетащите один файл или одну папку экспорта.");
    }

    private async void CopyText(string text)
    {
        try
        {
            if (Clipboard == null) throw new InvalidOperationException("Системный буфер обмена недоступен.");
            await Clipboard.SetTextAsync(text);
            ToastMessage("Скопировано в буфер обмена");
        }
        catch (Exception error) { await ShowErrorAsync("Не удалось скопировать", error.Message); }
    }

    private async void OpenLink(string link)
    {
        if (!Uri.TryCreate(link, UriKind.Absolute, out var url) || url.Scheme is not ("http" or "https")) return;
        try
        {
            if (OperatingSystem.IsLinux())
            {
                // Pass a single argument directly, preserving fragments and query strings.
                using var process = Process.Start(new ProcessStartInfo("xdg-open")
                {
                    ArgumentList = { url.AbsoluteUri },
                    UseShellExecute = false
                });
                if (process != null)
                {
                    await process.WaitForExitAsync();
                    if (process.ExitCode == 0 || _closed) return;
                }
                await ShowErrorAsync("Не удалось открыть ссылку", link);
                return;
            }
            if (!await Launcher.LaunchUriAsync(url))
                await ShowErrorAsync("Не удалось открыть ссылку", link);
        }
        catch (Exception error) { await ShowErrorAsync("Не удалось открыть ссылку", error.Message); }
    }

    private async void PreviewAttachment(Attachment item)
    {
        if (_session?.Archive.Find(item) is not { } file) return;
        try { await new PreviewWindow(file, item.Kind).ShowDialog(this); }
        catch (Exception error) { await ShowErrorAsync("Не удалось открыть вложение", error.Message); }
    }
}
