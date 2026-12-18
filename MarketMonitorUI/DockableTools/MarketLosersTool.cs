using BCJ.Quotes;

namespace MarketMonitorUI.DockableTools;

internal sealed class MarketLosersTool() : RankingTool(nameof(RTDIBovItemModel.Variacao), descending: false);
