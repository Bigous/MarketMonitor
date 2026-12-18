using Avalonia;
using Avalonia.Animation;
using Avalonia.Controls;
using Avalonia.Media;
using Avalonia.Styling;
using Avalonia.VisualTree;

namespace MarketMonitorUI.Components;

public sealed class QuoteValue : TextBlock
{
    public static readonly StyledProperty<double?> SignedValueProperty =
        AvaloniaProperty.Register<QuoteValue, double?>(nameof(SignedValue));

    public double? SignedValue
    {
        get => GetValue(SignedValueProperty);
        set => SetValue(SignedValueProperty, value);
    }

    public bool IsVariation { get; init; }

    private static Animation CreateFade(IBrush highlight, IBrush target) => new()
    {
        Duration = TimeSpan.FromMilliseconds(100),
        Children =
        {
            new KeyFrame { Cue = new Cue(0), Setters = { new Setter(ForegroundProperty, highlight) } },
            new KeyFrame { Cue = new Cue(1), Setters = { new Setter(ForegroundProperty, target) } },
        },
    };

    private CancellationTokenSource? activeFade;
    private object? lastContext;
    private string? lastText;
    public QuoteValue() => ActualThemeVariantChanged += (_, _) =>
    {
        StopFade();
        UpdateAccent();
    };

    private void UpdateAccent()
    {
        Foreground = GetThemeBrush(ForegroundKey);
        Background = IsVariation && (SignedValue is < -0.05 or > 0.05) ? GetThemeBrush("MonitorQuoteLarge") : null;
    }

    private string ForegroundKey => SignedValue < 0 ? "MonitorQuoteDown" :
        IsVariation && SignedValue > 0 ? "MonitorQuoteUp" : "MonitorText";

    private IBrush? GetThemeBrush(string key) =>
        this.TryFindResource(key, ActualThemeVariant, out var value) ? value as IBrush : null;

    protected override void OnAttachedToVisualTree(VisualTreeAttachmentEventArgs e)
    {
        base.OnAttachedToVisualTree(e);
        UpdateAccent();
    }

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
        else if (change.Property == SignedValueProperty)
        {
            StopFade();
            UpdateAccent();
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
        if (GetThemeBrush("MonitorQuoteFlash") is not { } highlight || GetThemeBrush(ForegroundKey) is not { } target)
            return;
        using var animation = new CancellationTokenSource();
        activeFade = animation;
        try
        {
            await CreateFade(highlight, target).RunAsync(this, animation.Token);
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
