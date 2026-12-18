using Avalonia;
using Avalonia.Automation;
using Avalonia.Controls;
using Avalonia.Controls.Templates;
using Avalonia.Data;
using Avalonia.Data.Converters;
using Avalonia.Layout;
using Avalonia.Media;
using Avalonia.Styling;
using Avalonia.Threading;
using Dock.Avalonia.Controls;
using Dock.Model.Controls;
using Dock.Model.Core;
using Dock.Settings;
using static MarketMonitorUI.Components.DockTree;

namespace MarketMonitorUI.Components;

internal static class FloatingDockWindow
{
    public static IHostWindow Create(bool topmost)
    {
        var host = new HostWindow
        {
            Title = "MarketMonitor",
            Topmost = topmost,
            WindowDecorations = WindowDecorations.BorderOnly,
        };
        host.ContentTemplate = new FuncDataTemplate<IRootDock>((root, _) =>
        {
            if (root == null)
                return new Border();

            var title = new TextBlock { VerticalAlignment = VerticalAlignment.Center, TextTrimming = TextTrimming.CharacterEllipsis };
            title.Bind(TextBlock.TextProperty, new ReflectionBinding(nameof(Window.Title)) { Source = host });
            var caption = new Border
            {
                Name = "FloatingWindowCaption",
                Background = Brushes.Transparent,
                Padding = new Thickness(10, 0),
                Child = title,
            };
            caption.PointerPressed += (_, args) =>
            {
                if (!args.GetCurrentPoint(caption).Properties.IsLeftButtonPressed)
                    return;

                if (args.ClickCount == 2)
                {
                    ToggleMaximized();
                    args.Handled = true;
                }
                else
                {
                    args.Handled = host.TryBeginMoveDrag(args, WindowDragDockScope.FullWindow);
                }
            };
            var maximize = CaptionButton("□", "Maximizar", ToggleMaximized);
            var options = CaptionButton("⚙", "Opções da janela");
            options.Click += (_, _) => OpenOptions(options);
            caption.ContextRequested += (_, args) =>
            {
                args.Handled = true;
                OpenOptions(caption);
            };
            host.PropertyChanged += (_, change) =>
            {
                if (change.Property != Window.WindowStateProperty)
                    return;
                bool maximized = host.WindowState == WindowState.Maximized;
                maximize.Content = maximized ? "❐" : "□";
                AutomationProperties.SetName(maximize, maximized ? "Restaurar" : "Maximizar");
            };
            var buttons = new StackPanel { Orientation = Avalonia.Layout.Orientation.Horizontal, Children =
                { options, CaptionButton("−", "Minimizar", () => host.WindowState = WindowState.Minimized), maximize,
                    CaptionButton("×", "Fechar", host.Close) } };
            var header = new Grid { ColumnDefinitions = new ColumnDefinitions("*,Auto"), Children = { caption, buttons } };
            Grid.SetColumn(buttons, 1);

            var dock = new DockControl { Layout = root };
            DockRename.Attach(dock, UpdateTitle);
            var hideSingleTab = new MultiBinding
            {
                Bindings =
                {
                    new ReflectionBinding(nameof(ItemsControl.ItemCount)) { RelativeSource = new RelativeSource(RelativeSourceMode.Self) },
                    new ReflectionBinding("DataContext.Owner") { RelativeSource = new RelativeSource(RelativeSourceMode.Self) },
                },
                Converter = new FuncMultiValueConverter<object, bool>(values =>
                    values.ToArray() is not [1, var owner] || !ReferenceEquals(owner, root)),
            };
            var tabStyle = new Style(selector => selector.OfType<DocumentTabStrip>());
            tabStyle.Setters.Add(new Setter(Visual.IsVisibleProperty, hideSingleTab));
            dock.Styles.Add(tabStyle);

            void UpdateTitle()
            {
                var tabs = Tabs();
                var focused = root.FocusedDockable;
                while (focused != null && !tabs.Contains(focused))
                    focused = focused.Owner;
                host.Title = tabs.Length == 1 ? tabs[0].Title
                    : (root.Window as MonitorDockWindow)?.CustomTitle
                        ?? (host.Window as MonitorDockWindow)?.CustomTitle ?? focused?.Title ?? "MarketMonitor";
            }

            IDocument[] Tabs() => Descendants(root, includeGroupContent: false).OfType<IDocument>().ToArray();

            void OpenOptions(Control anchor) => DockRename.Open(anchor, host.Title, name =>
            {
                if (Tabs() is [var tab])
                    tab.Title = name;
                else if (host.Window is MonitorDockWindow model)
                {
                    model.CustomTitle = name;
                    model.Title = name;
                }
                UpdateTitle();
            });

            if (root.Factory is { } factory)
            {
                void RefreshTitle() => Dispatcher.UIThread.Post(UpdateTitle);
                factory.DockableAdded += OnAdded;
                factory.DockableRemoved += OnRemoved;
                factory.ActiveDockableChanged += OnActive;
                host.Closed += (_, _) =>
                {
                    factory.DockableAdded -= OnAdded;
                    factory.DockableRemoved -= OnRemoved;
                    factory.ActiveDockableChanged -= OnActive;
                };
                void OnAdded(object? sender, Dock.Model.Core.Events.DockableAddedEventArgs args) => RefreshTitle();
                void OnRemoved(object? sender, Dock.Model.Core.Events.DockableRemovedEventArgs args) => RefreshTitle();
                void OnActive(object? sender, Dock.Model.Core.Events.ActiveDockableChangedEventArgs args) => RefreshTitle();
            }
            UpdateTitle();
            Dispatcher.UIThread.Post(UpdateTitle);

            Grid.SetRow(dock, 1);
            var chrome = new Grid
            {
                RowDefinitions = new RowDefinitions("32,*"),
                Children = { header, dock },
            };
            chrome.Bind(Border.MarginProperty, new ReflectionBinding(nameof(HostWindow.WindowDecorationMargin)) { Source = host });
            var frame = new Border { Child = chrome };
            frame.Bind(Border.MarginProperty, new ReflectionBinding(nameof(HostWindow.OffScreenMargin)) { Source = host });
            return frame;

            void ToggleMaximized() => host.WindowState = host.WindowState == WindowState.Maximized
                ? WindowState.Normal : WindowState.Maximized;
        });
        return host;

        static Button CaptionButton(string glyph, string label, Action? action = null)
        {
            var button = new Button
            {
                Content = glyph,
                Width = 44,
                Height = 32,
                Padding = new Thickness(0),
                HorizontalContentAlignment = HorizontalAlignment.Center,
                VerticalContentAlignment = VerticalAlignment.Center,
                Background = Brushes.Transparent,
                BorderThickness = new Thickness(0),
                CornerRadius = new CornerRadius(0),
            };
            AutomationProperties.SetName(button, label);
            ToolTip.SetTip(button, label);
            if (action != null)
                button.Click += (_, _) => action();
            return button;
        }
    }
}
