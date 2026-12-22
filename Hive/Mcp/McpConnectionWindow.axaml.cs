using System;
using Avalonia.Controls;
using Avalonia.Input.Platform;
using Avalonia.Interactivity;

namespace Hive.Mcp;

public partial class McpConnectionWindow : Window
{
    private readonly string _configPath;
    private readonly int _timeoutSeconds;

    public McpConnectionWindow() : this(new WorkspaceConfigStore().ConfigPath, false) { }

    public McpConnectionWindow(string configPath, bool hasWorkspace, int timeoutSeconds = 30)
    {
        InitializeComponent();
        DataContext = HiveLocalization.Instance;
        _configPath = configPath;
        _timeoutSeconds = timeoutSeconds;
        WorkspaceHint.Text = hasWorkspace
            ? HiveLocalization.Get("The agent uses the workspace currently selected in Hive.")
            : HiveLocalization.Get("Choose a workspace in Hive before using the tools.");
        FormatBox.SelectedIndex = 0;
        FormatBox.SelectionChanged += (_, _) => UpdateConfiguration();
        UpdateConfiguration();
    }

    private void UpdateConfiguration()
    {
        try
        {
            ConfigBox.Text = McpConnectionSettings.Create(_configPath, FormatBox.SelectedIndex, _timeoutSeconds);
            CopyStatus.Text = "";
        }
        catch (InvalidOperationException exception)
        {
            ConfigBox.Text = "";
            CopyStatus.Text = exception.Message;
        }
    }

    private async void OnCopyClick(object? sender, RoutedEventArgs e)
    {
        try
        {
            if (Clipboard is null || string.IsNullOrEmpty(ConfigBox.Text)) return;
            await Clipboard.SetTextAsync(ConfigBox.Text);
            CopyStatus.Text = HiveLocalization.Get("Copied.");
        }
        catch (Exception)
        {
            CopyStatus.Text = HiveLocalization.Get("Could not copy. Select the text to copy it manually.");
        }
    }

    private void OnDoneClick(object? sender, RoutedEventArgs e) => Close();
}
