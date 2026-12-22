using System;
using System.Globalization;
using System.Threading.Tasks;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Layout;
using Avalonia.Media;

namespace Hive.Notes;

public static class NoteDialogs
{
    public static async Task<string?> PromptRenameAsync(Window owner, Note note)
    {
        var dialog = CreateWindow("Rename note");
        var title = new TextBox { Text = note.Title, MinWidth = 280 };
        var save = new Button { Content = HiveLocalization.Get("Save"), IsDefault = true, IsEnabled = !string.IsNullOrWhiteSpace(title.Text) };
        var cancel = new Button { Content = HiveLocalization.Get("Cancel"), IsCancel = true };
        title.TextChanged += (_, _) => save.IsEnabled = !string.IsNullOrWhiteSpace(title.Text);
        save.Click += (_, _) => dialog.Close(title.Text?.Trim());
        cancel.Click += (_, _) => dialog.Close(null);
        dialog.Content = new StackPanel
        {
            Margin = new Thickness(20),
            Spacing = 12,
            Children =
            {
                new TextBlock { Text = HiveLocalization.Get("Note title") },
                title,
                Buttons(cancel, save)
            }
        };
        dialog.Opened += (_, _) => { title.Focus(); title.SelectAll(); };
        return await dialog.ShowDialog<string?>(owner);
    }

    public static async Task<bool> ConfirmDeleteAsync(Window owner, Note note)
    {
        var dialog = CreateWindow("Delete note");
        var cancel = new Button { Content = HiveLocalization.Get("Cancel"), IsCancel = true, IsDefault = true };
        var move = new Button { Content = HiveLocalization.Get("Move to trash") };
        cancel.Click += (_, _) => dialog.Close(false);
        move.Click += (_, _) => dialog.Close(true);
        dialog.Content = new StackPanel
        {
            Margin = new Thickness(20),
            Spacing = 12,
            Children =
            {
                new TextBlock
                {
                    Text = string.Format(CultureInfo.CurrentCulture, HiveLocalization.Get("Move “{0}” to the workspace trash?"), note.Title),
                    TextWrapping = TextWrapping.Wrap
                },
                new TextBlock { Text = HiveLocalization.Get("Files are kept in .hive/trash."), TextWrapping = TextWrapping.Wrap },
                Buttons(cancel, move)
            }
        };
        return await dialog.ShowDialog<bool>(owner);
    }

    private static Window CreateWindow(string title) => new()
    {
        Title = HiveLocalization.Get(title),
        Width = 420,
        SizeToContent = SizeToContent.Height,
        CanResize = false,
        WindowStartupLocation = WindowStartupLocation.CenterOwner
    };

    private static StackPanel Buttons(params Button[] buttons)
    {
        var panel = new StackPanel
        {
            Orientation = Orientation.Horizontal,
            HorizontalAlignment = HorizontalAlignment.Right,
            Spacing = 8
        };
        foreach (var button in buttons) panel.Children.Add(button);
        return panel;
    }
}
