import json
import math
import re
import sys
import time
from datetime import datetime, timedelta, timezone
from functools import lru_cache

import MetaTrader5 as mt5


def positive(value):
    return value if math.isfinite(value) and value > 0 else None


previous_closes = {}
books = set()

@lru_cache(maxsize=1)
def front_contract(day):
    contracts = []
    for item in mt5.symbols_get(group="WIN*") or ():
        if not item.expiration_time or not re.fullmatch(r"WIN[ GJMQVZ]\d{2}", item.name):
            continue
        expiry = datetime.fromtimestamp(item.expiration_time, timezone.utc).date()
        if expiry >= day:
            contracts.append((expiry, item.name))
    return min(contracts, default=(None, None))


def auction_price(symbol, reference):
    if symbol not in books:
        if not mt5.market_book_add(symbol):
            return None
        books.add(symbol)
    levels = mt5.market_book_get(symbol) or ()
    bids = [(b.price, b.volume_dbl) for b in levels if b.type == mt5.BOOK_TYPE_BUY and b.price > 0]
    asks = [(b.price, b.volume_dbl) for b in levels if b.type == mt5.BOOK_TYPE_SELL and b.price > 0]
    buy_market = sum(b.volume_dbl for b in levels if b.type == mt5.BOOK_TYPE_BUY_MARKET)
    sell_market = sum(b.volume_dbl for b in levels if b.type == mt5.BOOK_TYPE_SELL_MARKET)
    if not bids or not asks or not reference:
        return None
    prices = {price for price, volume in bids + asks}
    if min(prices) <= reference <= max(prices):
        prices.add(reference)
    candidates = []
    for price in prices:
        demand = buy_market + sum(volume for limit, volume in bids if limit >= price)
        supply = sell_market + sum(volume for limit, volume in asks if limit <= price)
        if min(demand, supply) > 0:
            candidates.append((-min(demand, supply), abs(demand - supply), abs(price - reference), price))
    return min(candidates)[-1] if candidates else None


def snapshot(codes, futures_symbol, include_history, opening):
    terminal = mt5.terminal_info()
    if terminal is None or not terminal.connected:
        raise RuntimeError("O terminal MetaTrader 5 está desconectado.")

    values = {}
    pending_closes = []
    for code in codes:
        symbol = futures_symbol if code == "WINFUT" else code
        if not mt5.symbol_select(symbol, True):
            continue

        tick = mt5.symbol_info_tick(symbol)
        fresh = tick is not None and tick.time > 0 and time.time() - tick.time <= 7 * 86400
        last = positive(tick.last) if fresh else None
        close = None
        if code != "WINFUT":
            day = tick.time // 86400 if fresh else int(time.time()) // 86400
            cached_day, close, retry_after, close_day = previous_closes.get(symbol, (None, None, 0, None))
            if cached_day != day:
                close = None
                retry_after = 0
            if include_history and close is None and time.monotonic() >= retry_after:
                pending_closes.append((code, symbol, day))

        theoretical = auction_price(symbol, last or close) if opening and code not in ("WINFUT", "IBOV") else None
        # The MT5 feed exposes limited depth. Reject a book estimate that the quoted spread cannot corroborate.
        rejected = theoretical is not None and (not fresh or not 0 < tick.bid <= theoretical <= tick.ask)
        if rejected:
            theoretical = None
        if last is not None or close is not None or theoretical is not None:
            values[code] = {"last": last, "close": close, "theoretical": theoretical,
                            "bookRejected": rejected, "tickTime": tick.time if fresh else None}
            if code == "IBOV":
                today = datetime.now(timezone(timedelta(hours=-3))).date()
                tick_day = datetime.fromtimestamp(tick.time, timezone.utc).date() if fresh else None
                reference_day = tick_day if tick_day is not None and tick_day < today else (
                    close_day if cached_day == day else None)
                if reference_day is not None:
                    values[code]["referenceSession"] = reference_day.isoformat()

    # Spread the initial history requests across snapshots so they do not delay all quotes.
    for code, symbol, day in pending_closes[:8]:
        close = None
        close_day = None
        bars = mt5.copy_rates_from_pos(symbol, mt5.TIMEFRAME_D1, 0, 2)
        if bars is not None:
            for bar in reversed(bars):
                age = day - int(bar["time"]) // 86400
                if 0 < age <= 7:
                    close = positive(float(bar["close"]))
                    close_day = datetime.fromtimestamp(int(bar["time"]), timezone.utc).date()
                    break
        previous_closes[symbol] = (day, close, time.monotonic() + 60, close_day)
        if close is not None:
            values.setdefault(code, {"last": None, "theoretical": None})["close"] = close

    if "WINFUT" in values:
        day = datetime.now(timezone(timedelta(hours=-3))).date()
        expiry, contract = front_contract(day)
        info = mt5.symbol_info(futures_symbol)
        underlying = re.search(r"\bWIN[GJMQVZ]\d{2}\b", info.description) if info else None
        values["WINFUT"].update(contract=contract, expiry=expiry.isoformat() if expiry else None,
                                quoteContract=underlying.group() if underlying else futures_symbol)
    return values


if not mt5.initialize(sys.argv[1], timeout=6000):
    print(json.dumps({"error": f"Falha ao conectar ao MetaTrader 5 ({mt5.last_error()[0]})."}), flush=True)
    sys.exit(1)

try:
    include_history = False
    for line in sys.stdin:
        request = json.loads(line)
        try:
            if not request["opening"]:
                for symbol in books:
                    mt5.market_book_release(symbol)
                books.clear()
            quotes = snapshot(request["codes"], sys.argv[2], include_history, request["opening"])
            print(json.dumps({"quotes": quotes}, allow_nan=False), flush=True)
            include_history = True
        except RuntimeError as error:
            print(json.dumps({"error": str(error)}), flush=True)
finally:
    for symbol in books:
        mt5.market_book_release(symbol)
    mt5.shutdown()
