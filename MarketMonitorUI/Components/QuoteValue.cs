using Avalonia;
using Avalonia.Animation;
using Avalonia.Controls;
using Avalonia.Media;
using Avalonia.Styling;
using Avalonia.VisualTree;

namespace MarketMonitorUI.Components;

public sealed class QuoteValue : TextBlock
{
    private static readonly IBrush Normal = new SolidColorBrush(Color.Parse("#EEF5FA"));
    private static readonly IBrush Highlight = new SolidColorBrush(Color.Parse("#FFD447"));
    private static readonly IBrush Positive = new SolidColorBrush(Color.Parse("#81D9A4"));
    private static readonly IBrush Negative = new SolidColorBrush(Color.Parse("#FF9B9B"));
    private static readonly IBrush LargeMove = new SolidColorBrush(Color.Parse("#53441F"));
    private static readonly Animation NeutralFade = CreateFade(Normal);
    private static readonly Animation PositiveFade = CreateFade(Positive);
    private static readonly Animation NegativeFade = CreateFade(Negative);

    public static readonly StyledProperty<double?> SignedValueProperty =
        AvaloniaProperty.Register<QuoteValue, double?>(nameof(SignedValue));

    public double? SignedValue
    {
        get => GetValue(SignedValueProperty);
        set => SetValue(SignedValueProperty, value);
    }

    public bool IsVariation { get; init; }

    private static Animation CreateFade(IBrush target) => new()
    {
        Duration = TimeSpan.FromMilliseconds(100),
        Children =
        {
            new KeyFrame { Cue = new Cue(0), Setters = { new Setter(ForegroundProperty, Highlight) } },
            new KeyFrame { Cue = new Cue(1), Setters = { new Setter(ForegroundProperty, target) } },
        },
    };

    private CancellationTokenSource? activeFade;
    private object? lastContext;
    private string? lastText;
    private Animation fade = NeutralFade;

    public QuoteValue() => Foreground = Normal;

    private void UpdateAccent()
    {
        var value = SignedValue;
        var color = value < 0 ? Negative : IsVariation && value > 0 ? Positive : Normal;
        Foreground = color;
        Background = IsVariation && (value is < -0.05 or > 0.05) ? LargeMove : null;
        var nextFade = color == Negative ? NegativeFade : color == Positive ? PositiveFade : NeutralFade;
        if (fade != nextFade)
        {
            fade = nextFade;
            if (activeFade != null)
                Animate();
        }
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
        using var animation = new CancellationTokenSource();
        activeFade = animation;
        try
        {
            await fade.RunAsync(this, animation.Token);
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
