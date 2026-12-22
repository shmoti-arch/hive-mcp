using System;
using System.ComponentModel;
using System.Globalization;
using System.Runtime.CompilerServices;
using System.Text.Json.Serialization;

namespace Hive.Notes;

public enum NoteAuthor
{
    Unknown,
    User,
    AiAgent
}

public sealed class Note : INotifyPropertyChanged
{
    private string _title = "";
    private string _content = "";
    private DateTimeOffset _createdAtUtc = DateTimeOffset.UtcNow;
    private DateTimeOffset _editedAtUtc = DateTimeOffset.UtcNow;
    private int? _tokenCount;

    public Guid Id { get; init; } = Guid.NewGuid();

    [JsonIgnore]
    public string FilePath { get; internal set; } = "";

    [JsonIgnore]
    public NoteAuthor Author { get; internal set; } = NoteAuthor.Unknown;

    [JsonIgnore]
    public int? TokenCount => _tokenCount;

    [JsonIgnore]
    public string ActionsLabel => HiveLocalization.Get("Note actions");

    [JsonIgnore]
    public string AuthorLabel => $"{HiveLocalization.Get("Created by")} {HiveLocalization.Get(Author switch
    {
        NoteAuthor.User => "User",
        NoteAuthor.AiAgent => "AI agent",
        _ => "Unknown"
    })}";

    [JsonIgnore]
    public string TokenLabel => $"{HiveLocalization.Get("Tokens")} ≈ {_tokenCount?.ToString("N0", HiveLocalization.Instance.Culture) ?? "…"} (cl100k)";

    internal void SetTokenCount(int? count)
    {
        if (_tokenCount == count) return;
        _tokenCount = count;
        OnPropertyChanged(nameof(TokenCount));
        OnPropertyChanged(nameof(TokenLabel));
        OnPropertyChanged(nameof(ActionsLabel));
    }

    internal void UpdateAuthor(NoteAuthor author)
    {
        if (Author == author) return;
        Author = author;
        OnPropertyChanged(nameof(Author));
        OnPropertyChanged(nameof(AuthorLabel));
    }

    internal void RefreshLocalization()
    {
        OnPropertyChanged(nameof(DisplayTitle));
        OnPropertyChanged(nameof(CreatedDateLabel));
        OnPropertyChanged(nameof(EditedDateLabel));
        OnPropertyChanged(nameof(DateSummary));
        OnPropertyChanged(nameof(AuthorLabel));
        OnPropertyChanged(nameof(TokenLabel));
    }

    [JsonIgnore]
    public DateTimeOffset CreatedAtUtc => _createdAtUtc;

    [JsonIgnore]
    public DateTimeOffset EditedAtUtc => _editedAtUtc;

    [JsonIgnore]
    public string CreatedDateLabel => $"{HiveLocalization.Get("Created")} {FormatDate(_createdAtUtc)}";

    [JsonIgnore]
    public string EditedDateLabel => $"{HiveLocalization.Get("Edited")} {FormatDate(_editedAtUtc)}";

    [JsonIgnore]
    public string DateSummary => $"{CreatedDateLabel}  ·  {EditedDateLabel}";

    internal void SetTimestamps(DateTimeOffset createdAt, DateTimeOffset editedAt)
    {
        var changed = false;
        if (_createdAtUtc != createdAt)
        {
            changed = true;
            _createdAtUtc = createdAt;
            OnPropertyChanged(nameof(CreatedAtUtc));
            OnPropertyChanged(nameof(CreatedDateLabel));
        }
        if (_editedAtUtc != editedAt)
        {
            changed = true;
            _editedAtUtc = editedAt;
            OnPropertyChanged(nameof(EditedAtUtc));
            OnPropertyChanged(nameof(EditedDateLabel));
        }
        if (changed) OnPropertyChanged(nameof(DateSummary));
    }

    private static string FormatDate(DateTimeOffset date) =>
        date.ToLocalTime().ToString("g", HiveLocalization.Instance.Culture);

    public string Title
    {
        get => _title;
        set
        {
            if (_title == value) return;
            _title = value;
            OnPropertyChanged();
            OnPropertyChanged(nameof(DisplayTitle));
        }
    }

    [JsonIgnore]
    public string DisplayTitle => string.IsNullOrWhiteSpace(Title) ? HiveLocalization.Get("Untitled note") : Title;

    public string Content
    {
        get => _content;
        set
        {
            if (_content == value) return;
            _content = value;
            OnPropertyChanged();
        }
    }

    public event PropertyChangedEventHandler? PropertyChanged;

    private void OnPropertyChanged([CallerMemberName] string? name = null) =>
        PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(name));
}
