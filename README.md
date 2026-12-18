# Market Monitor Repository

This repository contains all the C# software made to monitor and predict stock and indexes prices in [B3](https://b3.com.br/)

## Build

On Windows, install the [.NET 10 SDK](https://dotnet.microsoft.com/download/dotnet/10.0) (10.0.302 or later).

```powershell
dotnet build MarketMonitor.sln
```

Run the Avalonia desktop interface with `dotnet run --project MarketMonitorUI`. The current executable targets Windows to reuse the local Profit RTD and MetaTrader 5 connections.

The default layout opens with **Gaps** and **Carteira IBOV**. Each selection in **Painéis** creates another instance of that tool in a floating window. To rename a tab, right-click it. A floating window also offers **Renomear** from its gear button and title-bar context menu.

All tabs and panels share the same layout. Drag a ranking out of **Gaps** to make it a main tab, or drag **Gaps** by its tab to move its entire group. Drag a floating window by its title bar to move all its tabs and splits together. A single-tab window shows the tab title in its title bar and reveals the tab strip when another tab joins it. Closing a floating window removes its panels from the layout.

Drag a panel by its tab. Drop it outside the workspace to open a floating window. Drop it on the center docking indicator to add a tab, or on a side indicator to split the destination. Drag the divider to resize a split. Use the title bar to maximize a floating window.

Use **Layout → Salvar layout** to save the arrangement that opens on the next launch. **Restaurar layout salvo** reloads that snapshot. **Exportar layout…** saves a copy to a JSON file you choose, and **Importar layout…** applies the selected file to the current session. Layouts include tool instances, custom names, column sizes and order, and floating windows.

**Voltar ao layout padrão** reloads the bundled `Layouts/default.json`. Use **Salvar layout** to make the current arrangement your startup layout.

**Vazio** clears the current workspace. Empty panes display the looping `NoDocument.gif` background and remain available as drop targets.

The main window and floating windows restore on their saved monitors, including their maximized state. The app fits each window inside the current work area if the display setup has changed.

The interface coalesces pending quote updates and changes ranking positions in place. The Avalonia app polls MT5 every 250 ms between requests. Actual quote arrival still depends on the feed.

Publish the Avalonia app for Windows x64.

```powershell
dotnet publish MarketMonitorUI/MarketMonitorUI.csproj -c Release -r win-x64
```

## Quotes

MarketMonitorUI combines the [B3](https://b3.com.br) portfolio with quotes from [Profit](https://nelogica.com.br) or MetaTrader 5. It uses the terminal that is already open. When both are open, it tries Profit RTD first and falls back to MetaTrader 5 if needed. When neither is open, it asks which terminal to start.

`BCJ.Quotes` owns the quote provider interface, fallback and tracker models. `BCJ.Profit` implements the RTD connection and `BCJ.MetaTrader5` implements the MT5 connection.

### Profit

Open Profit with an active license that provides market data and RTD export enabled. Profit supplies the auction data and previous settlement used by the theoretical index and gap calculations.

### MetaTrader 5

1. Install 64-bit Python on Windows and run `python -m pip install MetaTrader5` in the installation or virtual environment you want the tracker to use.
2. Open MetaTrader 5 and connect to a broker that supplies B3 symbols. Then open MarketMonitorUI. The status line identifies the source and shows how many portfolio components have quotes.

The tracker discovers the open `terminal64.exe` and uses `python.exe` on PATH, or the portable interpreter at `%LOCALAPPDATA%\MarketMonitor\MetaTrader5\python.exe` if present. To select a specific installation, set `MARKETMONITOR_MT5_PYTHON` or `MARKETMONITOR_MT5_TERMINAL` to the full executable path before opening the tracker. The mini-index defaults to `WIN$N` (the unadjusted continuous symbol on Clear MT5). Set `MARKETMONITOR_MT5_WIN` to your broker's equivalent when needed.

The MT5 integration reads the latest trades and available daily close data. The calculated index requires quotes for every component. During the regular 09:45–10:00 São Paulo opening window, the tracker estimates indicative auction prices from the levels and volumes available in the MT5 order book. It accepts an estimate only if the price falls within the bid/ask range returned for that symbol. The status line shows coverage and the number of estimates outside that range. The calculation uses the last trade or available closing price for components with no accepted estimate. The estimate can differ from the B3 fixing when the feed provides limited depth.

For an official gap reference in MT5 mode, download B3's derivative price report (BVBG.187.01) and index report (BVBG.087.01) for the latest completed session from [Pesquisa por pregão](https://www.b3.com.br/pt_br/market-data-e-indices/servicos-de-dados/market-data/historico/boletins-diarios/pesquisa-por-pregao/). Select both ZIP or XML files using **Importar ajuste da B3** in Avalonia. The app subtracts the IBOV close from the settlement for the quoted WIN expiry and reuses the saved reference only when the match to the contract and session still holds. The Gap field can override that reference manually. During regular trading, the tracker uses the published IBOV and the latest WIN quote.

In **Referências**, **Calcular gap** fills the reference field with an estimate from MetaTrader 5. It uses the quoted expiry (for example, WING27), the volume-weighted price of trades in the 15 minutes ending at the last available trade of the previous session, and the IBOV daily close from that session. The panel shows the window end so you can check the feed coverage. **Importar ajuste da B3** remains available for the published settlement.
