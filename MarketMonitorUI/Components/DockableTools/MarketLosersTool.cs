using BCJ.Quotes;

namespace MarketMonitorUI.Components.DockableTools;

internal sealed class MarketLosersTool() : RankingTool(nameof(RTDIBovItemModel.Variacao), descending: false);
