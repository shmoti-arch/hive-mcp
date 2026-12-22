using System;
using Avalonia.Controls;
using Avalonia.Interactivity;

namespace Hive;

public partial class SettingsPanel : UserControl
{
    private bool _loading = true;
    public event Action<string, int, int>? SettingsChanged;
    public event Action? ChooseWorkspaceRequested;
    public event Action? ExportLogRequested;

    public SettingsPanel()
    {
        InitializeComponent();
        DataContext = HiveLocalization.Instance;
        LanguageBox.SelectionChanged += OnSettingChanged;
        TimeoutBox.ValueChanged += OnSettingChanged;
        SizeBox.ValueChanged += OnSettingChanged;
    }

    public void LoadSettings(WorkspaceConfig config)
    {
        _loading = true;
        try
        {
            LanguageBox.SelectedIndex = config.Language == "ru" ? 1 : 0;
            TimeoutBox.Value = Math.Clamp(config.McpRequestTimeoutSeconds, 1, 600);
            SizeBox.Value = Math.Clamp(config.McpMaximumResponseKiB, 1, 10240);
        }
        finally { _loading = false; }
    }

    public void ShowMessage(string message) => Message.Text = message;

    private void OnSettingChanged(object? sender, EventArgs e)
    {
        if (_loading || TimeoutBox?.Value is not { } timeout || SizeBox?.Value is not { } size) return;
        SettingsChanged?.Invoke(LanguageBox.SelectedIndex == 1 ? "ru" : "en", (int)timeout, (int)size);
    }

    private void OnChooseWorkspace(object? sender, RoutedEventArgs e) => ChooseWorkspaceRequested?.Invoke();
    private void OnExportLog(object? sender, RoutedEventArgs e) => ExportLogRequested?.Invoke();
}
