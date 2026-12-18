# Repository Guidelines

## Project Structure

- `MarketMonitor.sln` contains the Avalonia desktop app in `MarketMonitorUI/` and its libraries. The app icon lives in `MarketMonitorUI/Assets/`. Shared icon artwork lives in `Resources/`.
- `BCJ.B3/` owns Ibovespa portfolio models and B3 gap reference import. `BCJ.Quotes/` owns quote contracts and provider selection. Keep Profit RTD/COM code in `BCJ.Profit/` and the MetaTrader 5 integration, including its embedded Python bridge, in `BCJ.MetaTrader5/`.

## Avalonia and Docking

- Keep the shell and layout orchestration in `MainWindow`. Put tool views and tool-specific behavior in `DockableTools/`. References owns the B3 import UI and uses the shared parser. Tools share the window's quote feed.
- Build the Panels menu from `ToolCatalog`. Keep the initial arrangement in the bundled `Layouts/default.json`, using the same format as exported layouts.
- Use one docking tree for tools, tabs, and floating windows. Gaps is a named group in that tree. The Panels menu creates a distinct floating instance, and closing a floating window removes its tools. Left-click selects a tab and right-click opens its rename menu.
- Let the layout define which tools and groups exist. All tools and groups can close, and empty divisions collapse. An empty main window offers a temporary drop target.
- Define all application palette colors in `MarketMonitorUI/Themes/MonitorTheme.axaml`. Consume theme resources from AXAML and C# so light and dark variants stay consistent. Use the title gradient start (`#241`) for selection in the dark theme and its end (`#102005`) in the light theme.
- Keep quote presentation in `QuoteGrid` and `QuoteValue`. Preserve the 100 ms update flash, sign colors, and magnitude highlights. Apply feed updates on the UI thread and reorder ranking rows in place.
- Keep instance IDs stable during moves and renames. Persist names, groups, column layouts, and window geometry in the layout snapshot. Retain compatibility with older snapshots. Restore normal bounds on the destination monitor before maximizing, and fit windows inside the available work area when displays change.

## Build and Run

Use Windows and the .NET 10 SDK selected by `global.json`.

- `dotnet build MarketMonitor.sln -c Release -p:Platform=x64` builds the solution.
- `dotnet run --project MarketMonitorUI/MarketMonitorUI.csproj` starts the Avalonia app.
- `dotnet publish MarketMonitorUI/MarketMonitorUI.csproj -c Release -r win-x64` publishes the Avalonia app for Windows x64.

Live quotes require an available Profit RTD or MetaTrader 5 installation. The MT5 bridge needs Python with the `MetaTrader5` package. Set `MARKETMONITOR_MT5_PYTHON` or `MARKETMONITOR_MT5_TERMINAL` to select executables when needed.

## Coding Style

Use four-space indentation, PascalCase for types and members, and camelCase for locals and parameters. Follow the surrounding file’s namespace style and keep Portuguese wording consistent in user-facing UI and error messages.

## Testing

The solution has no automated test project or coverage threshold. Build in Release and smoke-test the affected desktop app. For quote changes, exercise provider startup and fallback with the relevant terminals and record which feeds were verified live. For B3 imports, check that the settlement and IBOV close match the contract and trading date, then confirm the displayed gap.

For docking changes, test tab and whole-window drags. Verify that the drop matches the highlighted target and that restoring a saved maximized window returns it to the expected monitor.

## Commits and Pull Requests

Follow recent history with short, action-oriented subjects such as “Separate quote provider contracts and implementations.” In pull requests, describe the behavior change, link related issues, list verification steps, and include screenshots for visible UI changes.
