using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;

namespace ViloTweaks;

/// Lists fade out at the top and bottom edge instead of being cut off. Only where there is more to scroll to.
static class ScrollFade
{
    const double Length = 44;

    public static void Register() =>
        EventManager.RegisterClassHandler(typeof(ScrollViewer), ScrollViewer.ScrollChangedEvent, new ScrollChangedEventHandler((s, e) =>
        {
            if (s is ScrollViewer v && ReferenceEquals(e.OriginalSource, v)) Update(v);
        }));

    static void Update(ScrollViewer v)
    {
        if (FindPresenter(v) is not { } p) return;
        double h = p.ActualHeight, top = Math.Min(Length, v.VerticalOffset), bottom = Math.Min(Length, v.ScrollableHeight - v.VerticalOffset);
        if (h < Length * 2.5 || top < 0.5 && bottom < 0.5) { p.OpacityMask = null; return; }
        var b = new LinearGradientBrush { MappingMode = BrushMappingMode.Absolute, StartPoint = new Point(0, 0), EndPoint = new Point(0, h) };
        if (top >= 0.5) { b.GradientStops.Add(new GradientStop(Colors.Transparent, 0)); b.GradientStops.Add(new GradientStop(Colors.Black, top / h)); }
        else b.GradientStops.Add(new GradientStop(Colors.Black, 0));
        if (bottom >= 0.5) { b.GradientStops.Add(new GradientStop(Colors.Black, 1 - bottom / h)); b.GradientStops.Add(new GradientStop(Colors.Transparent, 1)); }
        b.Freeze();
        p.OpacityMask = b;   // on the content only, the scroll bar stays fully visible
    }

    static ScrollContentPresenter FindPresenter(DependencyObject o)
    {
        for (int i = 0; i < VisualTreeHelper.GetChildrenCount(o); i++)
        {
            var c = VisualTreeHelper.GetChild(o, i);
            if (c is ScrollContentPresenter p) return p;
            if (FindPresenter(c) is { } found) return found;
        }
        return null;
    }
}