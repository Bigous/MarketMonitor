using Avalonia.Controls;

namespace MarketMonitorUI.DockableTools;

internal static class ToolCatalog
{
    private static readonly Dictionary<string, (string Title, string Icon, Func<Control> Create)> Tools = new()
    {
        ["Portfolio"] = ("Carteira IBOV", "M 3,3 H 13 V 13 H 3 Z M 3,6 H 13 M 7,6 V 13 M 3,10 H 13", () => new PortfolioTool()),
        ["References"] = ("Referências", "M 4,2 H 10 L 12,4 V 14 H 4 Z M 6,7 H 10 M 6,10 H 10", () => new ReferencesTool()),
        ["AuctionUp"] = ("Leilão · Valorização", "M 3,12 H 13 M 8,10 V 3 M 5,6 L 8,3 L 11,6", () => new AuctionGainersTool()),
        ["AuctionDown"] = ("Leilão · Desvalorização", "M 3,4 H 13 M 8,6 V 13 M 5,10 L 8,13 L 11,10", () => new AuctionLosersTool()),
        ["MarketUp"] = ("Mercado · Valorização", "M 2,12 L 6,8 L 9,10 L 14,4 M 10,4 H 14 V 8", () => new MarketGainersTool()),
        ["MarketDown"] = ("Mercado · Desvalorização", "M 2,4 L 6,8 L 9,6 L 14,12 M 10,12 H 14 V 8", () => new MarketLosersTool()),
    };

    public static IEnumerable<(string Id, string Title, string Icon)> MenuEntries =>
        Tools.Select(tool => (tool.Key, tool.Value.Title, tool.Value.Icon));

    public static bool Contains(string? id) => id != null && Tools.ContainsKey(KindOf(id));

    public static (string Title, Control Content) Create(string id)
    {
        var (title, _, create) = Tools[KindOf(id)];
        return (title, create());
    }

    private static string KindOf(string id)
    {
        int separator = id.IndexOf(':');
        return separator < 0 ? id : id[..separator];
    }
}
