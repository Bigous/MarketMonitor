using Avalonia.Controls;

namespace MarketMonitorUI.Components.DockableTools;

internal static class ToolCatalog
{
    private static readonly Dictionary<string, (string Title, Func<Control> Create)> Tools = new()
    {
        ["References"] = ("Referências", () => new ReferencesTool()),
        ["AuctionUp"] = ("Leilão · Valorização", () => new AuctionGainersTool()),
        ["AuctionDown"] = ("Leilão · Desvalorização", () => new AuctionLosersTool()),
        ["MarketUp"] = ("Mercado · Valorização", () => new MarketGainersTool()),
        ["MarketDown"] = ("Mercado · Desvalorização", () => new MarketLosersTool()),
        ["Portfolio"] = ("Carteira IBOV", () => new PortfolioTool()),
    };

    public static bool Contains(string? id) => id != null && Tools.ContainsKey(KindOf(id));

    public static (string Title, Control Content) Create(string id)
    {
        var (title, create) = Tools[KindOf(id)];
        return (title, create());
    }

    private static string KindOf(string id)
    {
        int separator = id.IndexOf(':');
        return separator < 0 ? id : id[..separator];
    }
}
