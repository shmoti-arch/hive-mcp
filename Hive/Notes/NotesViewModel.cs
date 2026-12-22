using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.ComponentModel;
using System.IO;
using System.Linq;
using System.Runtime.CompilerServices;
using System.Threading.Tasks;
using Avalonia.Threading;

namespace Hive.Notes;

public sealed class NotesViewModel : INotifyPropertyChanged
{
    private readonly DispatcherTimer _saveTimer = new() { Interval = TimeSpan.FromMilliseconds(600) };
    private readonly DispatcherTimer _refreshTimer = new() { Interval = TimeSpan.FromMilliseconds(500) };
    private readonly DispatcherTimer _tokenTimer = new() { Interval = TimeSpan.FromMilliseconds(500) };
    private readonly HashSet<Note> _dirtyContents = [];
    private readonly HashSet<Note> _pendingTitles = [];
    private NotesStore? _store;
    private FileSystemWatcher? _watcher;
    private bool _refreshing;
    private int _refreshFailures;
    private int _tokenRevision;
    private Note? _selectedNote;
    private string _statusMessage = "";

    public ObservableCollection<Note> Notes { get; } = [];
    public HiveLocalization Strings => HiveLocalization.Instance;
    public bool HasWorkspace => _store is not null;
    public bool HasNoWorkspace => !HasWorkspace;
    public bool HasSelectedNote => SelectedNote is not null;
    public bool ShowEmptyWorkspace => HasWorkspace && !HasSelectedNote;

    public Note? SelectedNote
    {
        get => _selectedNote;
        set
        {
            if (_selectedNote == value) return;
            if (_selectedNote is not null) CommitTitle(_selectedNote);
            _selectedNote = value;
            OnPropertyChanged();
            OnPropertyChanged(nameof(HasSelectedNote));
            OnPropertyChanged(nameof(ShowEmptyWorkspace));
            QueueTokenCount();
        }
    }

    public string StatusMessage
    {
        get => _statusMessage;
        set
        {
            if (_statusMessage == value) return;
            _statusMessage = value;
            OnPropertyChanged();
            OnPropertyChanged(nameof(HasStatusMessage));
        }
    }

    public bool HasStatusMessage => !string.IsNullOrEmpty(StatusMessage);

    public NotesViewModel()
    {
        _saveTimer.Tick += (_, _) => Save();
        _refreshTimer.Tick += (_, _) =>
        {
            _refreshTimer.Stop();
            RefreshWorkspace();
        };
        _tokenTimer.Tick += (_, _) =>
        {
            _tokenTimer.Stop();
            _ = UpdateTokenCountAsync();
        };
    }

    public bool OpenWorkspace(string path)
    {
        if (!Save(commitTitles: true)) return false;

        try
        {
            var store = new NotesStore(path);
            var notes = store.Load();
            StopWatching();
            SelectedNote = null;
            foreach (var note in Notes) note.PropertyChanged -= OnNoteChanged;
            Notes.Clear();
            _store = store;
            foreach (var note in notes)
            {
                note.PropertyChanged += OnNoteChanged;
                Notes.Add(note);
            }
            SelectedNote = Notes.FirstOrDefault();
            OnPropertyChanged(nameof(HasWorkspace));
            OnPropertyChanged(nameof(HasNoWorkspace));
            OnPropertyChanged(nameof(ShowEmptyWorkspace));
            StatusMessage = "";
            WatchWorkspace(path);
            return true;
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException or ArgumentException)
        {
            HiveLog.Error("Opening workspace", exception);
            StatusMessage = HiveLocalization.Get("Could not open the workspace folder.");
            return false;
        }
    }

    public Note? AddNote()
    {
        if (_store is null) return null;
        try
        {
            var note = _store.Create(HiveLocalization.Get("Untitled note"));
            note.PropertyChanged += OnNoteChanged;
            Notes.Insert(0, note);
            SelectedNote = note;
            StatusMessage = "";
            return note;
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException)
        {
            HiveLog.Error("Creating note", exception);
            StatusMessage = HiveLocalization.Get("Could not create a note in this workspace.");
            return null;
        }
    }

    public void UpdateContent(Guid id, string content)
    {
        var note = Notes.FirstOrDefault(item => item.Id == id);
        if (note is not null) note.Content = content;
    }

    public bool CommitTitle(Note? note)
    {
        if (note is null || _store is null || !_pendingTitles.Contains(note)) return true;
        try
        {
            var dateUpdated = _store.Rename(note);
            _pendingTitles.Remove(note);
            if (!dateUpdated) StatusMessage = HiveLocalization.Get("Note renamed, but its metadata could not be updated.");
            return true;
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException)
        {
            HiveLog.Error("Renaming note", exception);
            StatusMessage = HiveLocalization.Get("Could not rename the note. Its previous file is still available.");
            return false;
        }
    }

    public bool RenameNote(Note note, string title)
    {
        if (_store is null || !Notes.Contains(note) || string.IsNullOrWhiteSpace(title)) return false;
        if (!CommitTitle(note)) return false;
        try
        {
            var metadataUpdated = _store.Rename(note, title);
            _pendingTitles.Remove(note);
            StatusMessage = metadataUpdated ? "" : HiveLocalization.Get("Note renamed, but its metadata could not be updated.");
            return true;
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException or ArgumentException)
        {
            HiveLog.Error("Renaming note", exception);
            StatusMessage = HiveLocalization.Get("Could not rename the note. Its previous file is still available.");
            return false;
        }
    }

    public bool DeleteNote(Note note)
    {
        if (_store is null || !Notes.Contains(note) || !CommitTitle(note)) return false;
        try
        {
            if (_dirtyContents.Contains(note))
            {
                _store.SaveContent(note);
                _dirtyContents.Remove(note);
            }
            _store.MoveToTrash(note);
            _pendingTitles.Remove(note);
            note.PropertyChanged -= OnNoteChanged;
            var index = Notes.IndexOf(note);
            if (SelectedNote == note)
                SelectedNote = Notes.Count == 1 ? null : Notes[index == Notes.Count - 1 ? index - 1 : index + 1];
            Notes.Remove(note);
            StatusMessage = HiveLocalization.Get("Note moved to trash.");
            return true;
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException)
        {
            HiveLog.Error("Moving note to trash", exception);
            StatusMessage = HiveLocalization.Get("Could not move the note to trash.");
            return false;
        }
    }

    public bool Save(bool commitTitles = false)
    {
        _saveTimer.Stop();
        if (_store is null) return true;
        var success = true;
        if (commitTitles)
        {
            foreach (var note in _pendingTitles.ToArray())
                success &= CommitTitle(note);
        }

        foreach (var note in _dirtyContents.ToArray())
        {
            try
            {
                _store.SaveContent(note);
                _dirtyContents.Remove(note);
            }
            catch (Exception exception) when (exception is IOException or UnauthorizedAccessException)
            {
                HiveLog.Error("Saving note", exception);
                StatusMessage = HiveLocalization.Get("Could not save a note. Your changes are still open.");
                success = false;
            }
        }
        return success;
    }

    private void OnNoteChanged(object? sender, PropertyChangedEventArgs e)
    {
        if (_refreshing) return;
        if (sender is not Note note) return;
        if (e.PropertyName == nameof(Note.Title)) _pendingTitles.Add(note);
        if (e.PropertyName != nameof(Note.Content)) return;
        if (note == SelectedNote) QueueTokenCount();
        note.SetTimestamps(note.CreatedAtUtc, DateTimeOffset.UtcNow);
        _dirtyContents.Add(note);
        _saveTimer.Stop();
        _saveTimer.Start();
    }

    public void RefreshLanguage()
    {
        foreach (var note in Notes) note.RefreshLocalization();
    }

    private void QueueTokenCount()
    {
        _tokenRevision++;
        _tokenTimer.Stop();
        SelectedNote?.SetTokenCount(null);
        if (SelectedNote is not null) _tokenTimer.Start();
    }

    private async Task UpdateTokenCountAsync()
    {
        var note = SelectedNote;
        if (note is null) return;
        var revision = _tokenRevision;
        var content = note.Content;
        try
        {
            var count = await Task.Run(() => NoteTokens.Count(content));
            Dispatcher.UIThread.Post(() =>
            {
                if (revision == _tokenRevision && SelectedNote == note) note.SetTokenCount(count);
            });
        }
        catch (Exception exception)
        {
            HiveLog.Error("Counting note tokens", exception);
        }
    }

    private void WatchWorkspace(string path)
    {
        try
        {
            var watcher = new FileSystemWatcher(path, "*.md")
            {
                NotifyFilter = NotifyFilters.FileName | NotifyFilters.LastWrite | NotifyFilters.Size
            };
            watcher.Created += OnWorkspaceChanged;
            watcher.Changed += OnWorkspaceChanged;
            watcher.Deleted += OnWorkspaceChanged;
            watcher.Renamed += OnWorkspaceChanged;
            watcher.Error += OnWorkspaceError;
            _watcher = watcher;
            watcher.EnableRaisingEvents = true;
            _refreshTimer.Start();
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException or ArgumentException)
        {
            HiveLog.Error("Watching workspace", exception);
            StopWatching();
            StatusMessage = HiveLocalization.Get("Live workspace updates are unavailable for this folder.");
        }
    }

    private void OnWorkspaceChanged(object? sender, FileSystemEventArgs e) => ScheduleRefresh(sender);

    private void OnWorkspaceError(object? sender, ErrorEventArgs e) => ScheduleRefresh(sender);

    private void ScheduleRefresh(object? sender) => Dispatcher.UIThread.Post(() =>
    {
        if (!ReferenceEquals(sender, _watcher)) return;
        _refreshFailures = 0;
        _refreshTimer.Stop();
        _refreshTimer.Start();
    });

    public void StopWatching()
    {
        _refreshTimer.Stop();
        _watcher?.Dispose();
        _watcher = null;
    }

    public void Stop()
    {
        StopWatching();
        _saveTimer.Stop();
        _tokenTimer.Stop();
        _tokenRevision++;
    }

    private void RefreshWorkspace()
    {
        if (_store is null) return;
        try
        {
            var onDisk = _store.Load();
            var comparer = OperatingSystem.IsWindows() || OperatingSystem.IsMacOS()
                ? StringComparer.OrdinalIgnoreCase : StringComparer.Ordinal;
            var selected = SelectedNote;
            _refreshing = true;
            foreach (var note in Notes.ToArray())
            {
                if (_dirtyContents.Contains(note) || _pendingTitles.Contains(note)) continue;
                var disk = onDisk.FirstOrDefault(item => comparer.Equals(item.FilePath, note.FilePath));
                if (disk is null)
                {
                    note.PropertyChanged -= OnNoteChanged;
                    Notes.Remove(note);
                    continue;
                }
                if (note.Content != disk.Content)
                {
                    note.Content = disk.Content;
                    if (note == SelectedNote) QueueTokenCount();
                    NoteReloaded?.Invoke(note);
                }
                note.SetTimestamps(disk.CreatedAtUtc, disk.EditedAtUtc);
                note.UpdateAuthor(disk.Author);
            }
            foreach (var disk in onDisk)
            {
                if (Notes.Any(note => comparer.Equals(note.FilePath, disk.FilePath))) continue;
                disk.PropertyChanged += OnNoteChanged;
                Notes.Insert(0, disk);
            }
            if (selected is not null && Notes.Contains(selected)) SelectedNote = selected;
            else SelectedNote = Notes.FirstOrDefault();
            _refreshFailures = 0;
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException)
        {
            HiveLog.Error("Refreshing workspace", exception);
            if (++_refreshFailures < 3) _refreshTimer.Start();
            else StatusMessage = HiveLocalization.Get("Could not refresh the workspace folder.");
        }
        finally
        {
            _refreshing = false;
        }
    }

    public event Action<Note>? NoteReloaded;

    public event PropertyChangedEventHandler? PropertyChanged;

    private void OnPropertyChanged([CallerMemberName] string? name = null) =>
        PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(name));
}
