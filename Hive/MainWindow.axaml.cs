using System;
using System.ComponentModel;
using System.IO;
using System.Linq;
using System.Text.Json;
using System.Threading.Tasks;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Interactivity;
using Avalonia.Layout;
using Avalonia.Platform.Storage;
using Avalonia.Threading;
using Avalonia.VisualTree;
using Hive.Editor;
using Hive.Mcp;
using Hive.Notes;

namespace Hive;

public partial class MainWindow : Window
{
    private readonly NotesViewModel _notes = new();
    private readonly WorkspaceConfigStore _configStore = new();
    private readonly EditorHost _editorHost = new();
    private WorkspaceConfig _config = new();
    private bool _editorReady;
    private bool _closed;
    private bool _pickingWorkspace;
    private bool _closePromptOpen;
    private bool _allowClose;
    private bool _noteDialogOpen;
    private int _selectionRevision;

    public MainWindow()
    {
        InitializeComponent();
        DataContext = _notes;
        SettingsView.SettingsChanged += OnSettingsChanged;
        SettingsView.ChooseWorkspaceRequested += OnSettingsChooseWorkspace;
        SettingsView.ExportLogRequested += OnExportLog;
        _notes.PropertyChanged += OnNotesPropertyChanged;
        _notes.NoteReloaded += OnNoteReloaded;
        Opened += OnWindowOpened;
        Closing += OnWindowClosing;
        Closed += OnWindowClosed;
    }

    private async void OnWindowOpened(object? sender, EventArgs e)
    {
        await InitializeWorkspaceAsync();
        if (_closed) return;

        try
        {
            var editorUri = await _editorHost.StartAsync();
            if (_closed)
            {
                await _editorHost.DisposeAsync();
                return;
            }
            EditorView.Source = editorUri;
        }
        catch (Exception exception)
        {
            HiveLog.Error("Starting the editor", exception);
            _notes.StatusMessage = HiveLocalization.Get("The editor could not start.");
        }
    }

    private async Task InitializeWorkspaceAsync()
    {
        try
        {
            _config = _configStore.Load();
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException or JsonException)
        {
            HiveLog.Error("Loading workspace configuration", exception);
            _notes.StatusMessage = HiveLocalization.Get("The workspace configuration could not be read.");
        }

        HiveLocalization.Instance.SetLanguage(_config.Language);
        _notes.RefreshLanguage();
        SettingsView.LoadSettings(_config);

        if (_config.WorkspacePath is { } path && Directory.Exists(path) && OpenWorkspace(path))
            return;

        await ChooseWorkspaceAsync();
    }

    private async Task ChooseWorkspaceAsync()
    {
        if (_pickingWorkspace) return;
        if (!StorageProvider.CanPickFolder)
        {
            _notes.StatusMessage = HiveLocalization.Get("Folder selection is unavailable on this device.");
            return;
        }

        _pickingWorkspace = true;
        try
        {
            var folders = await StorageProvider.OpenFolderPickerAsync(new FolderPickerOpenOptions
            {
                Title = HiveLocalization.Get("Choose a Hive workspace"),
                AllowMultiple = false
            });
            if (folders.Count == 0) return;

            var path = folders[0].TryGetLocalPath();
            if (string.IsNullOrWhiteSpace(path))
            {
                _notes.StatusMessage = HiveLocalization.Get("Choose a folder on this device.");
                return;
            }
            OpenWorkspace(path);
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException or InvalidOperationException)
        {
            HiveLog.Error("Choosing a workspace", exception);
            _notes.StatusMessage = HiveLocalization.Get("Could not choose a workspace folder.");
        }
        finally
        {
            _pickingWorkspace = false;
        }
    }

    private bool OpenWorkspace(string path)
    {
        if (!_notes.Save(commitTitles: true)) return false;
        try
        {
            path = Path.GetFullPath(path);
            var importComplete = _config.LegacyNotesImported;
            if (!importComplete)
            {
                try
                {
                    new NotesStore(path).ImportLegacyNotes();
                    importComplete = true;
                }
                catch (Exception exception) when (exception is IOException or UnauthorizedAccessException or JsonException)
                {
                    HiveLog.Error("Importing previous notes", exception);
                }
            }

            if (!_notes.OpenWorkspace(path)) return false;

            if (_config.WorkspacePath != path || _config.LegacyNotesImported != importComplete)
            {
                var nextConfig = _config.Copy();
                nextConfig.WorkspacePath = path;
                nextConfig.LegacyNotesImported = importComplete;
                try
                {
                    _configStore.Save(nextConfig);
                    _config = nextConfig;
                    SettingsView.LoadSettings(_config);
                }
                catch (Exception exception) when (exception is IOException or UnauthorizedAccessException)
                {
                    HiveLog.Error("Saving workspace location", exception);
                    _notes.StatusMessage = HiveLocalization.Get("Workspace opened, but its location could not be saved.");
                }
            }

            if (!importComplete)
                _notes.StatusMessage = HiveLocalization.Get("Previous notes could not be imported. Their original file is unchanged.");
            return true;
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException or ArgumentException)
        {
            HiveLog.Error("Opening workspace", exception);
            _notes.StatusMessage = HiveLocalization.Get("Could not open the workspace folder.");
            return false;
        }
    }

    private async void OnChooseWorkspaceClick(object? sender, RoutedEventArgs e) =>
        await ChooseWorkspaceAsync();

    private void OnHomeClick(object? sender, RoutedEventArgs e)
    {
        SettingsView.IsVisible = false;
        WorkspaceView.IsVisible = true;
        EditorView.IsVisible = true;
    }

    private void OnSettingsClick(object? sender, RoutedEventArgs e)
    {
        _notes.Save(commitTitles: true);
        SettingsView.LoadSettings(_config);
        SettingsView.ShowMessage("");
        EditorView.IsVisible = false;
        WorkspaceView.IsVisible = false;
        SettingsView.IsVisible = true;
    }

    private void OnSettingsChanged(string language, int timeout, int size)
    {
        var next = _config.Copy();
        next.Language = language;
        next.McpRequestTimeoutSeconds = Math.Clamp(timeout, 1, 600);
        next.McpMaximumResponseKiB = Math.Clamp(size, 1, 10240);
        try
        {
            _configStore.Save(next);
            _config = next;
            HiveLocalization.Instance.SetLanguage(language);
            _notes.RefreshLanguage();
            SettingsView.ShowMessage("");
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException)
        {
            HiveLog.Error("Saving settings", exception);
            SettingsView.LoadSettings(_config);
            SettingsView.ShowMessage(HiveLocalization.Get("Settings could not be saved."));
        }
    }

    private async void OnSettingsChooseWorkspace() => await ChooseWorkspaceAsync();

    private async void OnExportLog()
    {
        try
        {
            var log = HiveLog.LatestLog();
            if (log is null)
            {
                SettingsView.ShowMessage(HiveLocalization.Get("No log is available."));
                return;
            }
            var file = await StorageProvider.SaveFilePickerAsync(new FilePickerSaveOptions
            {
                Title = HiveLocalization.Get("Export latest log"),
                SuggestedFileName = Path.GetFileName(log),
                DefaultExtension = "log"
            });
            if (file is null) return;
            var destination = file.TryGetLocalPath();
            if (destination is not null && string.Equals(Path.GetFullPath(destination), Path.GetFullPath(log),
                    OperatingSystem.IsWindows() ? StringComparison.OrdinalIgnoreCase : StringComparison.Ordinal))
                throw new IOException("The export destination is the source log.");
            await using var source = new FileStream(log, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete);
            await using var target = await file.OpenWriteAsync();
            if (target.CanSeek) target.SetLength(0);
            await source.CopyToAsync(target);
            SettingsView.ShowMessage(HiveLocalization.Get("Log exported."));
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException or InvalidOperationException)
        {
            HiveLog.Error("Exporting latest log", exception);
            SettingsView.ShowMessage(HiveLocalization.Get("Could not export the log."));
        }
    }

    private async void OnMcpClick(object? sender, RoutedEventArgs e) =>
        await new McpConnectionWindow(_configStore.ConfigPath, _notes.HasWorkspace, _config.McpRequestTimeoutSeconds).ShowDialog(this);

    private void OnMinimizeClick(object? sender, RoutedEventArgs e) =>
        WindowState = Avalonia.Controls.WindowState.Minimized;

    private void OnCloseClick(object? sender, RoutedEventArgs e) => Close();

    private void OnAddNoteClick(object? sender, RoutedEventArgs e)
    {
        if (_notes.AddNote() is null) return;
        Dispatcher.UIThread.Post(() =>
        {
            TitleBox.Focus();
            TitleBox.SelectAll();
        });
    }

    private void OnNoteActionsClick(object? sender, RoutedEventArgs e)
    {
        if (sender is not Button { DataContext: Note note } button) return;
        var rename = new MenuItem { Header = HiveLocalization.Get("Rename") };
        var delete = new MenuItem { Header = HiveLocalization.Get("Delete") };
        rename.Click += async (_, _) => await ShowNoteDialogAsync(note, rename: true);
        delete.Click += async (_, _) => await ShowNoteDialogAsync(note, rename: false);
        var menu = new MenuFlyout { Items = { rename, delete } };
        menu.ShowAt(button);
        e.Handled = true;
    }

    private async void OnNotesKeyDown(object? sender, KeyEventArgs e)
    {
        if (_notes.SelectedNote is not { } note || e.Key is not (Key.F2 or Key.Delete)) return;
        e.Handled = true;
        await ShowNoteDialogAsync(note, rename: e.Key == Key.F2);
    }

    private async Task ShowNoteDialogAsync(Note note, bool rename)
    {
        if (_noteDialogOpen) return;
        _noteDialogOpen = true;
        try
        {
            if (rename)
            {
                var title = await NoteDialogs.PromptRenameAsync(this, note);
                if (title is not null) _notes.RenameNote(note, title);
            }
            else if (await NoteDialogs.ConfirmDeleteAsync(this, note))
            {
                _notes.DeleteNote(note);
            }
        }
        catch (Exception exception)
        {
            HiveLog.Error("Opening a note action", exception);
        }
        finally { _noteDialogOpen = false; }
    }

    private void OnTitleLostFocus(object? sender, RoutedEventArgs e) =>
        _notes.CommitTitle(_notes.SelectedNote);

    private void OnTitleKeyDown(object? sender, KeyEventArgs e)
    {
        if (e.Key != Key.Enter) return;
        _notes.CommitTitle(_notes.SelectedNote);
        e.Handled = true;
    }

    private void OnNotesPropertyChanged(object? sender, PropertyChangedEventArgs e)
    {
        if (e.PropertyName == nameof(NotesViewModel.SelectedNote))
            _ = ShowSelectedNoteAsync();
    }

    private async void OnNoteReloaded(Note note)
    {
        if (!_editorReady || _closed) return;
        try
        {
            var id = JsonSerializer.Serialize(note.Id.ToString());
            var content = JsonSerializer.Serialize(note.Content);
            await EditorView.InvokeScript($"globalThis.hiveEditor.updateNote({id}, {content});");
        }
        catch (Exception exception)
        {
            HiveLog.Error("Reloading the editor note", exception);
        }
    }

    private async Task ShowSelectedNoteAsync()
    {
        var note = _notes.SelectedNote;
        if (!_editorReady || _closed || note is null) return;

        var revision = ++_selectionRevision;
        var id = JsonSerializer.Serialize(note.Id.ToString());
        var content = JsonSerializer.Serialize(note.Content);
        try
        {
            await EditorView.InvokeScript($"globalThis.hiveEditor.setNote({revision}, {id}, {content});");
        }
        catch (Exception exception)
        {
            HiveLog.Error("Opening the editor note", exception);
            _notes.StatusMessage = HiveLocalization.Get("The selected note could not be opened in the editor.");
        }
    }

    private async void OnEditorMessage(object? sender, WebMessageReceivedEventArgs e)
    {
        if (string.IsNullOrEmpty(e.Body)) return;
        try
        {
            var message = JsonSerializer.Deserialize<EditorMessage>(e.Body,
                new JsonSerializerOptions { PropertyNameCaseInsensitive = true });
            if (message?.Type == "ready")
            {
                _editorReady = true;
                await ShowSelectedNoteAsync();
            }
            else if (message?.Type == "change" && Guid.TryParse(message.Id, out var id))
            {
                _notes.UpdateContent(id, message.Content ?? "");
            }
        }
        catch (JsonException exception)
        {
            HiveLog.Error("Reading an editor message", exception);
        }
    }

    private async void OnWindowClosing(object? sender, WindowClosingEventArgs e)
    {
        if (_allowClose || _notes.Save(commitTitles: true)) return;
        e.Cancel = true;
        if (_closePromptOpen) return;
        _closePromptOpen = true;
        try
        {
            var dialog = new Window
            {
                Title = HiveLocalization.Get("Unsaved notes"),
                Width = 380,
                SizeToContent = SizeToContent.Height,
                CanResize = false,
                WindowStartupLocation = WindowStartupLocation.CenterOwner
            };
            var cancel = new Button { Content = HiveLocalization.Get("Keep open") };
            var close = new Button { Content = HiveLocalization.Get("Close anyway") };
            cancel.Click += (_, _) => dialog.Close(false);
            close.Click += (_, _) => dialog.Close(true);
            dialog.Content = new StackPanel
            {
                Margin = new Thickness(20),
                Spacing = 16,
                Children =
                {
                    new TextBlock { Text = HiveLocalization.Get("Some notes could not be saved. Close anyway?"), TextWrapping = Avalonia.Media.TextWrapping.Wrap },
                    new StackPanel
                    {
                        Orientation = Orientation.Horizontal,
                        HorizontalAlignment = HorizontalAlignment.Right,
                        Spacing = 8,
                        Children = { cancel, close }
                    }
                }
            };
            if (await dialog.ShowDialog<bool>(this))
            {
                _allowClose = true;
                Close();
            }
        }
        finally
        {
            _closePromptOpen = false;
        }
    }

    private async void OnWindowClosed(object? sender, EventArgs e)
    {
        _closed = true;
        _notes.Stop();
        await _editorHost.DisposeAsync();
    }

    private void OnHeaderPointerPressed(object? sender, PointerPressedEventArgs e)
    {
        if (e.Source is Visual visual &&
            (visual is Button || visual.GetVisualAncestors().Any(ancestor => ancestor is Button)))
            return;
        if (e.GetCurrentPoint(this).Properties.IsLeftButtonPressed)
            BeginMoveDrag(e);
    }

    private sealed record EditorMessage(string? Type, string? Id, string? Content);
}
