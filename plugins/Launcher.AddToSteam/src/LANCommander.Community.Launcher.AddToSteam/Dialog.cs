using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.ApplicationLifetimes;
using Avalonia.Controls.Primitives;
using Avalonia.Input;
using Avalonia.Interactivity;
using Avalonia.Layout;
using Avalonia.Media;
using Avalonia.Threading;

namespace LANCommander.Community.Launcher.AddToSteam;

/// <summary>
/// Messages over the launcher's main window, styled by its theme. The launcher's own alert belongs to the
/// application project, which plugins aren't built against.
/// </summary>
internal static class Dialog
{
    /// <summary>Shows a message and waits until it is dismissed.</summary>
    public static Task ShowAsync(string title, string message) => OpenAsync(title, message, "OK", canCancel: false);

    /// <summary>Asks the user to confirm. False when they cancel, or when there is no window to ask in.</summary>
    public static Task<bool> ConfirmAsync(string title, string message, string confirmText) => OpenAsync(title, message, confirmText, canCancel: true);

    private static async Task<bool> OpenAsync(string title, string message, string confirmText, bool canCancel)
    {
        var result = await Dispatcher.UIThread.InvokeAsync(() =>
        {
            var window = (Application.Current?.ApplicationLifetime as IClassicDesktopStyleApplicationLifetime)?.MainWindow;

            return window == null ? Task.FromResult(false) : Open(window, title, message, confirmText, canCancel);
        });

        return result;
    }

    internal static Task<bool> Open(TopLevel window, string title, string message, string confirmText, bool canCancel)
    {
        if (OverlayLayer.GetOverlayLayer(window) is not { } layer)
            return Task.FromResult(false);

        var closed = new TaskCompletionSource<bool>();

        var confirm = new Button { Content = confirmText, Classes = { "Primary" } };
        var cancel = new Button { Content = "Cancel", Classes = { "Secondary" }, IsVisible = canCancel };

        var card = new Border
        {
            Classes = { "Dialog" },
            Width = 420,
            HorizontalAlignment = HorizontalAlignment.Center,
            VerticalAlignment = VerticalAlignment.Center,
            Child = new StackPanel
            {
                Children =
                {
                    new Border
                    {
                        Classes = { "DialogHeader" },
                        Child = new TextBlock { Text = title, FontWeight = FontWeight.SemiBold, TextTrimming = TextTrimming.CharacterEllipsis },
                    },
                    new Border
                    {
                        Padding = new Thickness(20, 18),
                        Child = new ScrollViewer
                        {
                            MaxHeight = 160,
                            HorizontalScrollBarVisibility = ScrollBarVisibility.Disabled,
                            Content = new TextBlock { Text = message, TextWrapping = TextWrapping.Wrap, Opacity = 0.85 },
                        },
                    },
                    new Border
                    {
                        Classes = { "DialogFooterBar" },
                        Child = new StackPanel
                        {
                            Classes = { "DialogFooter" },
                            Orientation = Orientation.Horizontal,
                            HorizontalAlignment = HorizontalAlignment.Right,
                            Spacing = 8,
                            Children = { cancel, confirm },
                        },
                    },
                },
            },
        };

        var overlay = new Panel { Children = { card } };

        // Dims the window, and keeps clicks from reaching it
        overlay.Bind(Panel.BackgroundProperty, overlay.GetResourceObservable("ScrimBrush", brush => brush as IBrush ?? Brushes.Transparent));
        overlay.Bind(Layoutable.WidthProperty, layer.GetObservable(Visual.BoundsProperty, bounds => bounds.Width));
        overlay.Bind(Layoutable.HeightProperty, layer.GetObservable(Visual.BoundsProperty, bounds => bounds.Height));

        void Close(bool confirmed)
        {
            window.RemoveHandler(InputElement.KeyDownEvent, OnKeyDown);
            layer.Children.Remove(overlay);
            closed.TrySetResult(confirmed);
        }

        // Caught on the way down, before the launcher's own Escape handler would navigate underneath. A
        // gamepad's B button arrives as Escape too
        void OnKeyDown(object? sender, KeyEventArgs e)
        {
            if (e.Key != Key.Escape || e.Handled || layer.Children.LastOrDefault() != overlay)
                return;

            e.Handled = true;
            Close(false);
        }

        confirm.Click += (_, _) => Close(true);
        cancel.Click += (_, _) => Close(false);
        window.AddHandler(InputElement.KeyDownEvent, OnKeyDown, RoutingStrategies.Tunnel);

        layer.Children.Add(overlay);
        Dispatcher.UIThread.Post(() => confirm.Focus(), DispatcherPriority.Loaded);

        return closed.Task;
    }
}
