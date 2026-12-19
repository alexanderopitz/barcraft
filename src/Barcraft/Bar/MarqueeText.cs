using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Media;
using Microsoft.UI.Xaml.Media.Animation;
using Windows.Foundation;

namespace Barcraft.Bar;

/// <summary>
/// One line of text with a maximum width. Text that does not fit ends with "…"; while
/// <see cref="Scrolling"/> is on (e.g. on hover) the full text scrolls slowly from left to right.
/// </summary>
public sealed class MarqueeText : Grid
{
    const double Speed = 35;          // pixels per second
    const double PauseAtStart = 0.8;  // seconds
    const double PauseAtEnd = 1.5;

    readonly double maxWidth;
    readonly Canvas canvas = new();   // does not limit the text's width, so it can be wider than us
    readonly TextBlock text;
    readonly TranslateTransform shift = new();
    readonly RectangleGeometry clip = new();
    Storyboard? story;
    double fullWidth;
    bool scrolling;

    public MarqueeText(Style style, double maxWidth, double fontSize = double.NaN)
    {
        this.maxWidth = maxWidth;
        text = new TextBlock { Style = style, RenderTransform = shift };
        if (!double.IsNaN(fontSize)) text.FontSize = fontSize;
        canvas.Children.Add(text);
        Children.Add(canvas);
        HorizontalAlignment = HorizontalAlignment.Left;
        Clip = clip;
        // a little room above and below, so accents and descenders are not cut off
        SizeChanged += (_, e) => clip.Rect = new Rect(0, -6, e.NewSize.Width, e.NewSize.Height + 12);
        Loaded += (_, _) => Relayout(); // fonts and scaling are final once we are on screen
    }

    public string Text
    {
        get => text.Text;
        set
        {
            if (text.Text == value) return;
            StopAnimation();
            text.Text = value;
            Relayout();
        }
    }

    /// <summary>Scroll the full text while this is on (only if it does not fit).</summary>
    public bool Scrolling
    {
        get => scrolling;
        set
        {
            if (scrolling == value) return;
            scrolling = value;
            if (value) StartAnimation();
            else StopAnimation();
        }
    }

    void Relayout()
    {
        text.Width = double.NaN;
        text.Measure(new Size(double.PositiveInfinity, double.PositiveInfinity));
        fullWidth = Math.Ceiling(text.DesiredSize.Width);
        Width = Math.Min(fullWidth, maxWidth);
        Height = text.DesiredSize.Height;
        text.Width = Width; // shortened with "…" while not scrolling
        if (scrolling) StartAnimation();
    }

    void StartAnimation()
    {
        double overflow = fullWidth - Width;
        if (overflow < 1 || story != null) return;
        text.Width = fullWidth + 1; // the whole text, no "…"

        double scroll = overflow / Speed;
        double end = PauseAtStart + scroll + PauseAtEnd;
        var anim = new DoubleAnimationUsingKeyFrames { RepeatBehavior = RepeatBehavior.Forever };
        anim.KeyFrames.Add(new DiscreteDoubleKeyFrame { KeyTime = At(0), Value = 0 });
        anim.KeyFrames.Add(new LinearDoubleKeyFrame { KeyTime = At(PauseAtStart), Value = 0 });
        anim.KeyFrames.Add(new LinearDoubleKeyFrame { KeyTime = At(PauseAtStart + scroll), Value = -overflow });
        anim.KeyFrames.Add(new LinearDoubleKeyFrame { KeyTime = At(end), Value = -overflow });
        anim.KeyFrames.Add(new DiscreteDoubleKeyFrame { KeyTime = At(end + 0.001), Value = 0 }); // back to the start
        Storyboard.SetTarget(anim, shift);
        Storyboard.SetTargetProperty(anim, "X");
        story = new Storyboard();
        story.Children.Add(anim);
        story.Begin();
    }

    static KeyTime At(double seconds) => KeyTime.FromTimeSpan(TimeSpan.FromSeconds(seconds));

    void StopAnimation()
    {
        story?.Stop();
        story = null;
        shift.X = 0;
        text.Width = Width;
    }
}
