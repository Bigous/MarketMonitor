using BCJ.Quotes;

namespace MarketMonitorUI.DockableTools;

internal sealed class MarketGainersTool() : RankingTool(nameof(RTDIBovItemModel.Variacao), descending: true);
