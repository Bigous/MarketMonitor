# Market Monitor Repository

This repository contains all the C# software made to monitor and predict stock and indexes prices in [B3](https://b3.com.br/)

## Build

On Windows, install the [.NET 10 SDK](https://dotnet.microsoft.com/download/dotnet/10.0) (10.0.302 or later). To open the solution in Visual Studio, use Visual Studio 2026 18.8 or later with the WinUI development tools.

```powershell
dotnet build MarketMonitor.sln
```

Publish the WinForms app or the unpackaged WinUI app with their folder profiles.

```powershell
dotnet publish IBOVTracker/IBOVTracker.csproj -p:PublishProfile=FolderProfile
dotnet publish IBovTrackerWinUI/IBovTrackerWinUI.csproj -p:Platform=x64 -p:PublishProfile=win10-x64
```

The WinForms publish requires the .NET 10 Desktop Runtime. To publish WinUI for another architecture, use the matching platform and profile (`x86` and `win10-x86`, or `arm64` and `win10-arm64`).

## IBOVTracker

IBOVTracker combines the [B3](https://b3.com.br) portfolio with quotes from [Profit](https://nelogica.com.br) or MetaTrader 5. Both apps use the terminal that is already open. When both are open, they try Profit RTD first and fall back to MetaTrader 5 if needed. When neither is open, the app asks which terminal to start.

`BCJ.Quotes` owns the quote provider interface, fallback and tracker models. `BCJ.Profit` implements the RTD connection and `BCJ.MetaTrader5` implements the MT5 connection. Both apps register the provider factories at startup.

### Profit

Open Profit with an active license that provides market data and RTD export enabled. Profit supplies the auction data and previous settlement used by the theoretical index and gap calculations.

### MetaTrader 5

1. Install 64-bit Python on Windows and run `python -m pip install MetaTrader5` in the installation or virtual environment you want the tracker to use.
2. Open MetaTrader 5 and connect to a broker that supplies B3 symbols. Then open IBOVTracker. The status line identifies the source and shows how many portfolio components have quotes.

The tracker discovers the open `terminal64.exe` and uses `python.exe` on PATH, or the portable interpreter at `%LOCALAPPDATA%\MarketMonitor\MetaTrader5\python.exe` if present. To select a specific installation, set `MARKETMONITOR_MT5_PYTHON` or `MARKETMONITOR_MT5_TERMINAL` to the full executable path before opening the tracker. The mini-index defaults to `WIN$N` (the unadjusted continuous symbol on Clear MT5). Set `MARKETMONITOR_MT5_WIN` to your broker's equivalent when needed.

The MT5 integration reads the latest trades and available daily close data. The calculated index requires quotes for every component. During the regular 09:45–10:00 São Paulo opening window, the tracker estimates indicative auction prices from the levels and volumes available in the MT5 order book. It accepts an estimate only if the price falls within the bid/ask range returned for that symbol. The status line shows coverage and the number of estimates outside that range. The calculation uses the last trade or available closing price for components with no accepted estimate. The estimate can differ from the B3 fixing when the feed provides limited depth.

For a settlement-based gap in MT5 mode, enter the previous settlement of the tracked WIN expiry minus the IBOV close from the same session in the Gap field. During regular trading, the tracker displays the current gap using the IBOV reported by the feed and the latest WIN quote after both have data for the session. Adding the auction estimate leaves the closing-price lookup unchanged.
