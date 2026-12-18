using Avalonia.Animation;
using Avalonia.Controls;
using Avalonia.Labs.Gif;
using Avalonia.Media;

namespace MarketMonitorUI.Components;

public sealed class EmptyDockBackground : Border
{
    public EmptyDockBackground()
    {
        ClipToBounds = true;
        IsHitTestVisible = false;
        Child = new GifImage
        {
            Source = GifStreamSource.FromUriString("avares://MarketMonitorUI/Assets/NoDocument.gif"),
            Stretch = Stretch.UniformToFill,
            IterationCount = IterationCount.Infinite,
            Opacity = 0.5,
        };
    }
}
