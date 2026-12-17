using Avalonia;
using Avalonia.Animation;
using Avalonia.Controls;
using Avalonia.Media;
using Avalonia.Styling;
using Avalonia.VisualTree;

namespace MarketMonitorUI;

public sealed class QuoteValue : TextBlock
{
    private static readonly IBrush Normal = new SolidColorBrush(Color.Parse("#EEF5FA"));
    private static readonly IBrush Highlight = new SolidColorBrush(Color.Parse("#FFD447"));
    private static readonly Animation Fade = new()
    {
        Duration = TimeSpan.FromMilliseconds(100),
        Children =
        {
            new KeyFrame { Cue = new Cue(0), Setters = { new Setter(ForegroundProperty, Highlight) } },
            new KeyFrame { Cue = new Cue(1), Setters = { new Setter(ForegroundProperty, Normal) } },
        },
    };

    private CancellationTokenSource? activeFade;
    private object? lastContext;
    private string? lastText;

    public QuoteValue() => Foreground = Normal;

    protected override void OnPropertyChanged(AvaloniaPropertyChangedEventArgs change)
    {
        base.OnPropertyChanged(change);
        if (change.Property == TextProperty)
        {
            string? previous = ReferenceEquals(lastContext, DataContext) ? lastText : null;
            lastContext = DataContext;
            lastText = Text;
            if (this.IsAttachedToVisualTree() && IsValue(previous) && IsValue(Text) && previous != Text)
                Animate();
        }
        else if (change.Property == DataContextProperty)
        {
            StopFade();
        }
    }

    protected override void OnDetachedFromVisualTree(VisualTreeAttachmentEventArgs e)
    {
        StopFade();
        lastContext = null;
        lastText = null;
        base.OnDetachedFromVisualTree(e);
    }

    private static bool IsValue(string? text) => !string.IsNullOrWhiteSpace(text) && text != "—";

    private async void Animate()
    {
        StopFade();
        using var animation = new CancellationTokenSource();
        activeFade = animation;
        try
        {
            await Fade.RunAsync(this, animation.Token);
        }
        catch (OperationCanceledException) when (animation.IsCancellationRequested) { }
        finally
        {
            if (ReferenceEquals(activeFade, animation))
                activeFade = null;
        }
    }

    private void StopFade()
    {
        var animation = activeFade;
        activeFade = null;
        animation?.Cancel();
    }
}
