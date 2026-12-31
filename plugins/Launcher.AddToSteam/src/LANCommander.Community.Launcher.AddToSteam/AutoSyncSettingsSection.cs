using Avalonia.Controls;
using Avalonia.Layout;
using Avalonia.Media;
using Avalonia.Threading;
using LANCommander.Launcher.Plugins.Extensions;

namespace LANCommander.Community.Launcher.AddToSteam;

public sealed class AutoSyncSettingsSection(AutoSync sync) : ISettingsPageExtension
{
    public string Title => "Steam";
    public int Order => 0;

    public Control BuildContent()
    {
        var enabled = new CheckBox
        {
            Content = "Add games to Steam when installed, and remove them when uninstalled",
            IsChecked = sync.Enabled,
        };

        var explanation = new TextBlock
        {
            Text = "Steam can only be updated while it's closed. If it's open, changes wait until you exit it.",
            TextWrapping = TextWrapping.Wrap,
            Opacity = 0.7,
        };

        var pending = new TextBlock { VerticalAlignment = VerticalAlignment.Center };
        var apply = new Button { Content = "Update Steam Now" };
        var row = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 12, Children = { pending, apply } };

        enabled.IsCheckedChanged += (_, _) => sync.Enabled = enabled.IsChecked == true;

        apply.Click += async (_, _) =>
        {
            apply.IsEnabled = false;

            try
            {
                await sync.ApplyNowAsync();
            }
            finally
            {
                apply.IsEnabled = true;
            }
        };

        void Refresh()
        {
            var count = sync.PendingCount;

            pending.Text = count == 1 ? "1 change is waiting for Steam to close." : $"{count} changes are waiting for Steam to close.";
            row.IsVisible = count > 0;
        }

        void OnChanged() => Dispatcher.UIThread.Post(Refresh);

        var panel = new StackPanel { Spacing = 8, Children = { enabled, explanation, row } };

        // The settings page is rebuilt each time it opens, while the sync lives as long as the launcher
        panel.AttachedToVisualTree += (_, _) => { sync.Changed += OnChanged; Refresh(); };
        panel.DetachedFromVisualTree += (_, _) => sync.Changed -= OnChanged;

        Refresh();

        return panel;
    }
}
