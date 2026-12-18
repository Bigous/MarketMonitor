using Avalonia;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Interactivity;
using Avalonia.Layout;
using Avalonia.Threading;
using Avalonia.VisualTree;
using Dock.Avalonia.Controls;
using Dock.Model.Core;

namespace MarketMonitorUI.Components;

internal static class DockRename
{
    public static void Attach(DockControl dock, Action? renamed = null)
    {
        DocumentTabStripItem? pressedTab = null;
        Point pressPosition = default;

        dock.AddHandler(InputElement.ContextRequestedEvent, (_, args) =>
        {
            if (FindTab(args.Source) is not { } tab)
                return;

            args.Handled = true;
            OpenTab(tab);
        }, RoutingStrategies.Tunnel, handledEventsToo: true);

        dock.AddHandler(InputElement.PointerPressedEvent, (_, args) =>
        {
            pressedTab = null;
            if (!args.GetCurrentPoint(dock).Properties.IsLeftButtonPressed ||
                FindTab(args.Source) is not { } tab)
                return;

            var header = tab.GetVisualDescendants().OfType<Control>().FirstOrDefault(control => control.Name == "PART_HeaderPresenter");
            if (header == null || !new Rect(header.Bounds.Size).Contains(args.GetPosition(header)))
                return;

            pressedTab = tab;
            pressPosition = args.GetPosition(dock);
        }, RoutingStrategies.Tunnel, handledEventsToo: true);

        dock.AddHandler(InputElement.PointerMovedEvent, (_, args) =>
        {
            if (pressedTab != null && Moved(args.GetPosition(dock)))
                pressedTab = null;
        }, RoutingStrategies.Tunnel, handledEventsToo: true);

        dock.AddHandler(InputElement.PointerReleasedEvent, (_, args) =>
        {
            var tab = pressedTab;
            pressedTab = null;
            if (tab != null && args.InitialPressMouseButton == MouseButton.Left &&
                !Moved(args.GetPosition(dock)) && ReferenceEquals(FindTab(args.Source), tab))
                Dispatcher.UIThread.Post(() => OpenTab(tab));
        }, RoutingStrategies.Tunnel, handledEventsToo: true);

        void OpenTab(DocumentTabStripItem tab)
        {
            if (tab.DataContext is IDockable item)
                Open(tab, item.Title, title =>
                {
                    item.Title = title;
                    renamed?.Invoke();
                });
        }

        static DocumentTabStripItem? FindTab(object? source) => source is Visual visual
            ? visual.GetSelfAndVisualAncestors().OfType<DocumentTabStripItem>().FirstOrDefault() : null;

        bool Moved(Point current) => Math.Abs(current.X - pressPosition.X) > 4 || Math.Abs(current.Y - pressPosition.Y) > 4;
    }

    public static void Open(Control anchor, string title, Action<string> rename)
    {
        if (TopLevel.GetTopLevel(anchor) is not Window owner)
            return;

        var item = new MenuItem { Header = "Renomear" };
        item.Click += async (_, _) =>
        {
            if (await PromptAsync(owner, title) is { } name)
                rename(name);
        };
        var menu = new ContextMenu { Items = { item } };
        anchor.ContextMenu = menu;
        menu.Closed += (_, _) =>
        {
            if (ReferenceEquals(anchor.ContextMenu, menu))
                anchor.ContextMenu = null;
        };
        menu.Open(anchor);
    }

    private static Task<string?> PromptAsync(Window owner, string currentTitle)
    {
        var dialog = new Window
        {
            Title = "Renomear",
            Width = 380,
            CanResize = false,
            SizeToContent = SizeToContent.Height,
            WindowStartupLocation = WindowStartupLocation.CenterOwner,
        };
        var name = new TextBox { Text = currentTitle, PlaceholderText = "Nome" };
        var save = new Button { Content = "Salvar", IsDefault = true };
        var cancel = new Button { Content = "Cancelar", IsCancel = true };
        name.TextChanged += (_, _) => save.IsEnabled = !string.IsNullOrWhiteSpace(name.Text);
        save.Click += (_, _) =>
        {
            if (name.Text?.Trim() is { Length: > 0 } title)
                dialog.Close(title);
        };
        cancel.Click += (_, _) => dialog.Close(null);
        dialog.Opened += (_, _) => { name.Focus(); name.SelectAll(); };
        dialog.Content = new StackPanel
        {
            Margin = new Thickness(16),
            Spacing = 12,
            Children =
            {
                name,
                new StackPanel { Orientation = Avalonia.Layout.Orientation.Horizontal, HorizontalAlignment = HorizontalAlignment.Right,
                    Spacing = 8, Children = { cancel, save } },
            },
        };
        return dialog.ShowDialog<string?>(owner);
    }
}
