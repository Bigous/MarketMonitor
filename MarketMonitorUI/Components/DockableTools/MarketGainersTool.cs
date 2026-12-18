using BCJ.Quotes;

namespace MarketMonitorUI.Components.DockableTools;

internal sealed class MarketGainersTool() : RankingTool(nameof(RTDIBovItemModel.Variacao), descending: true);
