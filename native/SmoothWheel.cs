using System;
using System.Diagnostics;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Animation;

internal sealed class SmoothWheel {
    const double DurationMs = 150;
    readonly ListBox list;
    readonly KeySpline ease = Motion.EaseOut();
    readonly Stopwatch clock = new Stopwatch();
    ScrollViewer viewer;
    double start, target, lastPosted;

    public SmoothWheel(ListBox list) {
        this.list = list;
        list.PreviewMouseWheel += OnWheel;
        list.PreviewMouseDown += delegate { Stop(); };
        list.PreviewKeyDown += delegate { Stop(); };
        list.IsVisibleChanged += delegate { if (!list.IsVisible) Stop(); };
        list.Unloaded += delegate { Stop(); };
    }

    void OnWheel(object sender, MouseWheelEventArgs e) {
        if (!Motion.Enabled || e.StylusDevice != null || Keyboard.Modifiers != ModifierKeys.None) return;
        var scroller = FindViewer(list);
        if (scroller == null || scroller.ScrollableHeight <= 0 || SystemParameters.WheelScrollLines == 0) return;
        double step = SystemParameters.WheelScrollLines < 0 ? scroller.ViewportHeight : 16 * SystemParameters.WheelScrollLines;
        double distance = -step * e.Delta / 120d;
        bool continuing = viewer == scroller && clock.IsRunning &&
            (target - scroller.VerticalOffset) * distance > 0;
        double next = Math.Max(0, Math.Min(scroller.ScrollableHeight, (continuing ? target : scroller.VerticalOffset) + distance));
        if (!continuing && Math.Abs(next - scroller.VerticalOffset) < .1) return;
        e.Handled = true;
        if (continuing && Math.Abs(next - target) < .1) return;
        if (!clock.IsRunning) CompositionTarget.Rendering += Render;
        viewer = scroller;
        start = scroller.VerticalOffset;
        lastPosted = start;
        target = next;
        clock.Restart();
    }

    void Render(object sender, EventArgs e) {
        if (viewer == null || !list.IsVisible) { Stop(); return; }
        double end = Math.Min(viewer.ScrollableHeight, target);
        double progress = Motion.Enabled ? Math.Min(1, clock.Elapsed.TotalMilliseconds / DurationMs) : 1;
        double offset = start + (end - start) * ease.GetSplineProgress(progress);
        if (progress == 1 || Math.Abs(offset - lastPosted) >= .35) {
            viewer.ScrollToVerticalOffset(offset);
            lastPosted = offset;
        }
        if (progress == 1) Stop();
    }

    public void Stop() {
        if (clock.IsRunning) CompositionTarget.Rendering -= Render;
        clock.Reset();
        viewer = null;
    }

    public static ScrollViewer FindViewer(DependencyObject root) {
        var viewer = root as ScrollViewer;
        if (viewer != null) return viewer;
        for (int i=0;i<VisualTreeHelper.GetChildrenCount(root);i++) {
            viewer = FindViewer(VisualTreeHelper.GetChild(root,i));
            if (viewer != null) return viewer;
        }
        return null;
    }
}
