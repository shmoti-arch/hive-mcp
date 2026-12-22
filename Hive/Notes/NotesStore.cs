using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
using System.Text.Json;
using System.Threading;
using System.Threading.Tasks;

namespace Hive.Notes;

public sealed class NotesStore
{
    private readonly string _workspace;
    private static readonly StringComparer FileNameComparer =
        OperatingSystem.IsWindows() || OperatingSystem.IsMacOS()
            ? StringComparer.OrdinalIgnoreCase
            : StringComparer.Ordinal;

    public NotesStore(string workspace)
    {
        _workspace = Path.GetFullPath(workspace);
        if (!Directory.Exists(_workspace))
            throw new DirectoryNotFoundException("The workspace folder does not exist.");
    }

    public List<Note> Load() =>
        Directory.EnumerateFiles(_workspace)
            .Where(path => string.Equals(Path.GetExtension(path), ".md", StringComparison.OrdinalIgnoreCase))
            .OrderBy(path => path, FileNameComparer)
            .Select(ReadNote)
            .ToList();

    public List<Note> LoadHeaders(CancellationToken cancellationToken = default)
    {
        var notes = new List<Note>();
        foreach (var path in Directory.EnumerateFiles(_workspace))
        {
            cancellationToken.ThrowIfCancellationRequested();
            if (string.Equals(Path.GetExtension(path), ".md", StringComparison.OrdinalIgnoreCase))
                notes.Add(ReadHeader(path));
        }
        notes.Sort((left, right) => FileNameComparer.Compare(left.FilePath, right.FilePath));
        return notes;
    }

    public async Task<Note> CreateAsync(string title, string content, NoteAuthor author, CancellationToken cancellationToken)
    {
        var name = MakeFileName(title);
        for (var number = 1; ; number++)
        {
            cancellationToken.ThrowIfCancellationRequested();
            var path = CandidatePath(name, number);
            FileStream stream;
            try
            {
                stream = new FileStream(path, FileMode.CreateNew, FileAccess.Write, FileShare.None,
                    4096, FileOptions.Asynchronous);
            }
            catch (IOException) when (File.Exists(path) || Directory.Exists(path))
            {
                continue;
            }

            try
            {
                await using (stream)
                await using (var writer = new StreamWriter(stream, new UTF8Encoding(false)))
                {
                    await writer.WriteAsync(content.AsMemory(), cancellationToken);
                    await writer.FlushAsync(cancellationToken);
                }
                cancellationToken.ThrowIfCancellationRequested();
                WriteAuthor(path, author);
            }
            catch
            {
                try { File.Delete(path); }
                catch (Exception exception) when (exception is IOException or UnauthorizedAccessException)
                { HiveLog.Error("Removing incomplete note", exception); }
                throw;
            }
            var note = ReadHeader(path);
            note.Content = content;
            return note;
        }
    }

    public Note Create(string title, string content = "", bool reuseMatching = false, NoteAuthor author = NoteAuthor.User)
    {
        var name = MakeFileName(title);
        for (var number = 1; ; number++)
        {
            var path = CandidatePath(name, number);
            if (File.Exists(path))
            {
                if (reuseMatching && File.ReadAllText(path) == content)
                    return ReadNote(path);
                continue;
            }
            if (Directory.Exists(path)) continue;

            FileStream stream;
            try
            {
                stream = new FileStream(path, FileMode.CreateNew, FileAccess.Write);
            }
            catch (IOException) when (File.Exists(path) || Directory.Exists(path))
            {
                // Another file took this name. Try the next one.
                continue;
            }

            try
            {
                using (stream)
                using (var writer = new StreamWriter(stream, new UTF8Encoding(false)))
                    writer.Write(content);
            }
            catch
            {
                try { File.Delete(path); }
                catch (Exception exception) when (exception is IOException or UnauthorizedAccessException) { }
                throw;
            }

            try
            {
                WriteAuthor(path, author);
            }
            catch
            {
                try { File.Delete(path); }
                catch (Exception exception) when (exception is IOException or UnauthorizedAccessException) { HiveLog.Error("Removing incomplete note", exception); }
                throw;
            }
            return ReadNote(path);
        }
    }

    public void SaveContent(Note note)
    {
        if (!File.Exists(note.FilePath))
            throw new FileNotFoundException("The note file no longer exists.", note.FilePath);

        var temporaryPath = Path.Combine(_workspace, $".{Guid.NewGuid():N}.tmp");
        try
        {
            File.WriteAllText(temporaryPath, note.Content, new UTF8Encoding(false));
            if (OperatingSystem.IsWindows())
            {
                // Windows replacement preserves the original creation time.
                File.Replace(temporaryPath, note.FilePath, destinationBackupFileName: null);
            }
            else
            {
                try
                {
                    File.SetCreationTimeUtc(temporaryPath, note.CreatedAtUtc.UtcDateTime);
                    File.Move(temporaryPath, note.FilePath, overwrite: true);
                }
                catch (PlatformNotSupportedException)
                {
                    // Some file systems cannot set birth time. Writing in place preserves it.
                    File.WriteAllText(note.FilePath, note.Content, new UTF8Encoding(false));
                }
            }
            RefreshTimestamps(note);
        }
        finally
        {
            if (File.Exists(temporaryPath)) File.Delete(temporaryPath);
        }
    }

    public bool Rename(Note note, string? title = null)
    {
        var name = MakeFileName(title ?? note.Title);
        for (var number = 1; ; number++)
        {
            var destination = CandidatePath(name, number);
            if (FileNameComparer.Equals(destination, note.FilePath))
            {
                if (!string.Equals(destination, note.FilePath, StringComparison.Ordinal))
                {
                    File.Move(note.FilePath, destination, overwrite: true);
                    return FinishRename(note, destination);
                }
                note.FilePath = destination;
                note.Title = Path.GetFileNameWithoutExtension(destination);
                return true;
            }
            if (File.Exists(destination) || Directory.Exists(destination)) continue;

            try
            {
                File.Move(note.FilePath, destination);
            }
            catch (IOException) when (File.Exists(destination) || Directory.Exists(destination))
            {
                // Keep the existing file and try the next available name.
                continue;
            }
            return FinishRename(note, destination);
        }
    }

    public string MoveToTrash(Note note)
    {
        var trash = Path.Combine(_workspace, ".hive", "trash", Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(trash);
        var metadata = MetadataPath(note.FilePath);
        var trashMetadata = Path.Combine(trash, ".hive", "notes", Path.GetFileName(metadata));
        var movedMetadata = false;
        if (File.Exists(metadata))
        {
            Directory.CreateDirectory(Path.GetDirectoryName(trashMetadata)!);
            File.Move(metadata, trashMetadata);
            movedMetadata = true;
        }
        try
        {
            File.Move(note.FilePath, Path.Combine(trash, Path.GetFileName(note.FilePath)));
        }
        catch
        {
            if (movedMetadata)
            {
                try { File.Move(trashMetadata, metadata); }
                catch (Exception exception) when (exception is IOException or UnauthorizedAccessException)
                { HiveLog.Error("Restoring note attribution after a failed move", exception); }
            }
            throw;
        }
        return trash;
    }

    private static bool FinishRename(Note note, string destination)
    {
        var previous = note.FilePath;
        note.FilePath = destination;
        note.Title = Path.GetFileNameWithoutExtension(destination);
        var success = true;
        try
        {
            WriteAuthor(destination, note.Author);
            var oldMetadata = MetadataPath(previous);
            if (!FileNameComparer.Equals(oldMetadata, MetadataPath(destination)) && File.Exists(oldMetadata))
                File.Delete(oldMetadata);
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException)
        {
            HiveLog.Error("Updating note attribution", exception);
            success = false;
        }
        try
        {
            File.SetLastWriteTimeUtc(destination, DateTime.UtcNow);
            RefreshTimestamps(note);
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException)
        {
            HiveLog.Error("Updating note date", exception);
            success = false;
        }
        return success;
    }

    public void ImportLegacyNotes()
    {
        var path = Environment.GetEnvironmentVariable("HIVE_NOTES_PATH")
            ?? Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "Hive", "notes.json");
        if (!File.Exists(path)) return;

        var notes = JsonSerializer.Deserialize<List<Note>>(File.ReadAllText(path)) ?? [];
        foreach (var note in notes)
            Create(note.Title, note.Content, reuseMatching: true, author: NoteAuthor.Unknown);
    }

    private static Note ReadHeader(string path)
    {
        var note = new Note
        {
            FilePath = path,
            Title = Path.GetFileNameWithoutExtension(path),
            Author = ReadAuthor(path)
        };
        RefreshTimestamps(note);
        return note;
    }

    private static Note ReadNote(string path)
    {
        var note = ReadHeader(path);
        note.Content = File.ReadAllText(path);
        return note;
    }

    private sealed record NoteMetadata(string Author);

    private static string MetadataPath(string notePath) =>
        Path.Combine(Path.GetDirectoryName(notePath)!, ".hive", "notes", Path.GetFileName(notePath) + ".json");

    private static NoteAuthor ReadAuthor(string path)
    {
        var metadataPath = MetadataPath(path);
        if (!File.Exists(metadataPath)) return NoteAuthor.Unknown;
        try
        {
            var metadata = JsonSerializer.Deserialize<NoteMetadata>(File.ReadAllText(metadataPath));
            return Enum.TryParse<NoteAuthor>(metadata?.Author, out var author) && Enum.IsDefined(author)
                ? author : NoteAuthor.Unknown;
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException or JsonException)
        {
            HiveLog.Error("Reading note attribution", exception);
            return NoteAuthor.Unknown;
        }
    }

    private static void WriteAuthor(string path, NoteAuthor author)
    {
        var metadataPath = MetadataPath(path);
        Directory.CreateDirectory(Path.GetDirectoryName(metadataPath)!);
        var temporaryPath = metadataPath + "." + Guid.NewGuid().ToString("N") + ".tmp";
        try
        {
            File.WriteAllText(temporaryPath, JsonSerializer.Serialize(new NoteMetadata(author.ToString())));
            File.Move(temporaryPath, metadataPath, overwrite: true);
        }
        finally
        {
            if (File.Exists(temporaryPath)) File.Delete(temporaryPath);
        }
    }

    private static void RefreshTimestamps(Note note)
    {
        var path = note.FilePath;
        note.SetTimestamps(new DateTimeOffset(File.GetCreationTimeUtc(path)),
            new DateTimeOffset(File.GetLastWriteTimeUtc(path)));
    }

    private string CandidatePath(string name, int number) =>
        Path.Combine(_workspace, number == 1 ? $"{name}.md" : $"{name} ({number}).md");

    private static string MakeFileName(string title)
    {
        const string invalid = "<>:\"/\\|?*";
        var name = new string((title ?? "").Select(c =>
            char.IsControl(c) || invalid.Contains(c) || Path.GetInvalidFileNameChars().Contains(c) ? '_' : c).ToArray())
            .Trim().TrimEnd('.');
        if (name.Length > 120) name = name[..120].TrimEnd('.', ' ');
        if (name.Length > 0 && char.IsHighSurrogate(name[^1])) name = name[..^1];
        if (string.IsNullOrWhiteSpace(name)) name = HiveLocalization.Get("Untitled note");

        var stem = name.Split('.')[0].ToUpperInvariant();
        if (stem is "CON" or "PRN" or "AUX" or "NUL" ||
            (stem.Length == 4 && (stem.StartsWith("COM", StringComparison.Ordinal) ||
                                  stem.StartsWith("LPT", StringComparison.Ordinal)) &&
             stem[3] is >= '1' and <= '9'))
            name = "_" + name;
        return name;
    }
}
