using Barcraft.Core;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Controls.Primitives;
using Microsoft.UI.Xaml.Input;

namespace Barcraft.Bar;

/// <summary>What modules may use: the app's shared services and the bar's current scale.</summary>
public sealed class BarContext
{
    public required App App { get; init; }
    public required BarWindow Window { get; init; }
    public BarSettings Settings => App.Store.Current;
    public WindowTracker Windows => App.Windows;
    /// <summary>Physical pixels per layout pixel (1.0 at 100 % scaling).</summary>
    public double Scale { get; set; } = 1.0;
    /// <summary>An item is being dragged on the bar (keeps an auto-hiding bar visible).</summary>
    public bool Dragging { get; set; }

    public int Pixels(double dip) => Math.Max(1, (int)Math.Round(dip * Scale));
}

/// <summary>One block on the bar (Start, pinned apps, clock, …).</summary>
public abstract class BarModule : IDisposable
{
    protected BarModule(BarContext context) => Context = context;
    protected BarContext Context { get; }
    public abstract FrameworkElement View { get; }

    /// <summary>Settings or display scale changed.</summary>
    public virtual void Refresh() { }
    public virtual void Dispose() { }

    // ---------- small helpers for building the views ----------
    protected static Button BarButton(object content, string? tip = null)
    {
        var b = new Button
        {
            Content = content,
            Style = (Style)Application.Current.Resources["BarButtonStyle"],
        };
        if (tip != null) ToolTipService.SetToolTip(b, tip);
        return b;
    }

    protected static MenuFlyout Menu(params MenuFlyoutItemBase[] items)
    {
        var m = new MenuFlyout { ShouldConstrainToRootBounds = false };
        foreach (var i in items) m.Items.Add(i);
        return m;
    }

    protected static MenuFlyoutItem MenuItem(string text, string glyph, Action click)
    {
        var item = new MenuFlyoutItem { Text = text, Icon = new FontIcon { Glyph = glyph } };
        item.Click += (_, _) => click();
        return item;
    }

    /// <summary>Calls <paramref name="action"/> on a middle click.</summary>
    protected static void OnMiddleClick(UIElement element, Action action)
    {
        element.PointerPressed += (s, e) =>
        {
            if (e.GetCurrentPoint((UIElement)s).Properties.IsMiddleButtonPressed)
            {
                e.Handled = true;
                action();
            }
        };
    }
}
