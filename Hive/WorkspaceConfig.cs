using System;
using System.IO;
using System.Text.Json;

namespace Hive;

public sealed class WorkspaceConfig
{
    public string? WorkspacePath { get; set; }
    public bool LegacyNotesImported { get; set; }
    public string Language { get; set; } = "en";
    public int McpRequestTimeoutSeconds { get; set; } = 30;
    public int McpMaximumResponseKiB { get; set; } = 50;

    public WorkspaceConfig Copy() => new()
    {
        WorkspacePath = WorkspacePath,
        LegacyNotesImported = LegacyNotesImported,
        Language = Language,
        McpRequestTimeoutSeconds = McpRequestTimeoutSeconds,
        McpMaximumResponseKiB = McpMaximumResponseKiB
    };
}

public sealed class WorkspaceConfigStore
{
    private readonly string _path;

    public string ConfigPath => _path;

    public WorkspaceConfigStore(string? path = null)
    {
        _path = Path.GetFullPath(path ?? Environment.GetEnvironmentVariable("HIVE_CONFIG_PATH")
            ?? Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "Hive", "config.json"));
    }

    public WorkspaceConfig Load() =>
        File.Exists(_path)
            ? JsonSerializer.Deserialize<WorkspaceConfig>(File.ReadAllText(_path)) ?? new()
            : new();

    public void Save(WorkspaceConfig config)
    {
        var path = Path.GetFullPath(_path);
        Directory.CreateDirectory(Path.GetDirectoryName(path)!);
        var temporaryPath = path + ".tmp";
        File.WriteAllText(temporaryPath, JsonSerializer.Serialize(config, new JsonSerializerOptions { WriteIndented = true }));
        File.Move(temporaryPath, path, overwrite: true);
    }
}
