# Repository Guidelines

## Project Structure

- `MarketMonitor.sln` contains the Avalonia desktop app in `MarketMonitorUI/` and its libraries. The app icon lives in `MarketMonitorUI/Assets/`. Shared icon artwork lives in `Resources/`.
- `BCJ.B3/` owns Ibovespa portfolio models and B3 gap reference import. `BCJ.Quotes/` owns quote contracts and provider selection. Keep Profit RTD/COM code in `BCJ.Profit/` and the MetaTrader 5 integration, including its embedded Python bridge, in `BCJ.MetaTrader5/`.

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

## Commits and Pull Requests

Follow recent history with short, action-oriented subjects such as “Separate quote provider contracts and implementations.” In pull requests, describe the behavior change, link related issues, list verification steps, and include screenshots for visible UI changes.
